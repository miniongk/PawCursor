using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Pocket;

// Mirror of native/StudioBridge.h. Do not marshal a managed object across
// AppKit/GTK. The host consumes each pixel / audio buffer before re-entering.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct StudioIO
{
    public int Size,Kind,Id,Flags,Volume,Source,Region,Idle;
    public int Width,Height,Scale,X,Y,Delta,Mods,Key,Action,Screen;
    public int PetX,PetY,PetWidth,PetHeight;
    public int Commands,Dirty,Cursor,DrawX,DrawY,PixelWidth,PixelHeight,Stride;
    public int EditX,EditY,EditWidth,EditHeight,EditMax,SelectAll;
    public int AudioLength,AudioFlags,NextMs,AcceptsInput;
    public double Alpha;
    public nint Pixels,Audio;
    public fixed byte Text[8192];

    internal readonly bool Has(int bit)=>(Flags&bit)!=0;
    internal readonly int Density=>Math.Clamp(Scale,1,2);
    internal string Read(){
        fixed(byte* p=Text){
            int n=0;while(n<8192&&p[n]!=0)n++;
            return n==8192?"":Encoding.UTF8.GetString(p,n);
        }
    }
    internal void Write(string s){
        fixed(byte* p=Text){
            if(Encoding.UTF8.GetByteCount(s)>=8192){*p=0;return;}
            p[Encoding.UTF8.GetBytes(s.AsSpan(),new Span<byte>(p,8191))]=0;
        }
    }
    internal void Image(Bitmap b){
        Pixels=b.Pixels;PixelWidth=b.Width;PixelHeight=b.Height;Stride=b.Native.RowBytes;
    }
}

internal sealed partial class CardRoom
{
    internal void PumpNative()=>timer.Pump();
    internal int NextFrame=>timer.Enabled?Math.Clamp(timer.Interval,12,250):250;
    internal void TakeAudio(int id,ref DisplayFrame frame)=>sounds.Take(id,ref frame);
    internal void SyncDesktop(Partner role){
        if(session!=null&&!session.Changed){
            session.Reset(role);
            ClearStudioThumbs();
            FillStrip(false);
            Invalidate();
        }
    }
    internal bool NativeShowingPack=>modal==1;
    internal void ParkNative(){
        Park();
        // Settings retains the edit session, opened cards and any photo proof.
        // Discard only derived artwork, rebuilt at the returning display's DPI.
        ReleaseStudioArt();
        ClearImages();ClearFlatJackets();ClearBacks();
        for(int i=0;i<jackets.Length;i++){jackets[i]?.Dispose();jackets[i]=null;}
        renderer?.ReleasePicture();
        CardWear.ReleasePreview();
    }
}

internal sealed unsafe partial class NativeStudio:IDisposable
{
    internal const int Paused=1,Muted=2,Reduced=4,HideEdge=8,Automatic=16,Blocked=32,
        Locked=64,Busy=128,Login=256,Hidden=512,NoFigures=1024,SaveFault=2048,FullScreen=4096,Mini=8192;
    internal static NativeStudio Instance;
    readonly string folder;
    readonly bool testing;
    readonly bool offline;
    readonly StudioWindow host=new();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Simulation scene;
    internal CompanionPacks Packs {get;private set;}
    internal CardRoom Page {get;private set;}
    Partner current,next;
    Bitmap sheet;
    Graphics canvas;
    PackDayClock day;
    bool waitingPhoto,openGift;
    long redrawAt;
    TextBox previousEdit;
    internal bool Browsing=>Page!=null;
    internal NativeStudio(NativeCompanions catalog,Simulation renderer,bool smoke){
        scene=renderer;testing=smoke;
        offline=!smoke&&(Environment.GetEnvironmentVariable("PAW_DISABLE_UPDATES")=="1"||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true");
        folder=Path.GetFullPath(Path.Combine(catalog.Library.Folder,"..","Studio"));
    }
    internal void Ready(int preference){
        if(Packs!=null)return;
        Directory.CreateDirectory(folder);
        Outfits.Load(folder);
        var wardrobe=new CardCloset(folder);
        var pace=new CompanionPacks(folder);
        if(File.Exists(Path.Combine(folder,"closet.v2"))){
            wardrobe.Reconcile(new CardBook(folder,new Random(),pace));
        }
        CardCloset.Live=wardrobe;
        day=new PackDayClock(clock,preference==UpdateFeed.Gitee);
        Packs=pace;
    }
    internal void CatalogChanged(){
        CardCloset.Live?.Refresh();
        scene?.CatalogChanged();
    }
    void Sync(ref StudioIO io){
        var prefs=host.UpdateOptions;
        bool dirty=prefs.Automatic!=io.Has(Automatic)||prefs.Source!=io.Source||
            prefs.Region!=io.Region||prefs.Saved==io.Has(SaveFault)||Cat.BodyOutline==io.Has(HideEdge);
        prefs.Automatic=io.Has(Automatic);prefs.Source=io.Source;prefs.Region=io.Region;
        prefs.Saved=!io.Has(SaveFault);
        Cat.BodyOutline=!io.Has(HideEdge);
        var choice=Partner.New(io.Kind,io.Id);
        current=choice.Valid?choice:Partner.New(0,0);
        Page?.HostOptions(io.Has(Paused),io.Has(Muted),io.Has(Reduced),!io.Has(NoFigures));
        Page?.SetHostVolume(Math.Clamp(io.Volume,0,100));
        if(dirty)Page?.Invalidate();
    }
    // Receive the user's existing native edits when the home page opens,
    // including other animals that have not walked on the desktop this run.
    // A negative ID starts the snapshot. Use the same 13 signed values as Tick.
    void Stock(ref StudioIO io){
        Ready(io.Source==0?io.Region:io.Source);
        if(io.Id<0){
            for(int n=0;n<Outfits.Saved.Length;n++)Outfits.Saved[n]=PetLook.Original(n);
            return;
        }
        if(io.Id>=Outfits.Saved.Length||io.Id>=Cat.CoatCount&&io.Id<Outfits.Figure)return;
        Tick q=new Tick{Flags=Tick.CustomLook};
        fixed(byte* p=io.Text){
            var record=new ReadOnlySpan<int>(p,NativeLook.Width);
            for(int i=0;i<record.Length;i++)q.Look[i]=record[i];
        }
        Outfits.Saved[io.Id]=NativeLook.Read(q,io.Id);
    }
    void Open(ref StudioIO io){
        HideDrop();
        Sync(ref io);
        Ready(host.UpdateOptions.Preferred);
        Pulse(ref io,clock.ElapsedMilliseconds);
        if(Page==null){
            var book=new CardBook(folder,new Random(),Packs);
            CardCloset.Live.Reconcile(book);
            var view=new CardRoom(book,io.Has(Reduced),io.Volume,current.Coat,CardCloset.Live);
            try{
                view.JoinHome(host,current,!io.Has(NoFigures),Apply);
                view.Show();Page=view;
            }catch{view.Dispose();throw;}
        }else Page.Unpark();
        Sync(ref io);
        if(openGift||io.Has(Mini)&&Packs.OfferPending){
            Page.ReceiveDesktopPack();openGift=false;
        }
        Page.StudioFocus(true);redrawAt=0;Page.Invalidate();
    }
    string Apply(StudioSession session)=>ApplyChoice(session,false);
    bool CanRotate(in StudioIO io)=>Packs!=null&&Packs.Rotation.Due&&Page==null&&!openGift&&drop==null&&gift==null&&
        (io.Has(Mini)||!Packs.OfferPending)&&!io.Has(Blocked|Busy|Paused|Hidden|Locked|FullScreen|SaveFault)&&
        io.Idle>=500&&io.Idle<CompanionPacks.IdleLimit&&io.Kind!=Partner.Pair&&Partner.New(io.Kind,io.Id).Valid;
    string ApplyChoice(StudioSession session,bool automatic){
        var f=session.Active;
        if(!session.CanUse(f))return "还有未收集的卡片，先换下试穿的单品吧";
        var card=f.Dressed();
        var pick=Partner.New(card.Family,card.Id);
        if(!pick.Valid)return "未找到这个伙伴的本地资源，卡片仍在";
        bool rename=!automatic&&f.Who.Number>0&&f.Alias!=f.Who.Nick;
        string old=f.Who.Nick;
        bool edited=false;
        try{
            if(rename){session.Album.Edit(f.Who,f.Who.Pinned,f.Alias);edited=true;}
            if(card.IsFigure){
                if(!automatic&&session.Prefs.Alias(card.Style)!=f.Alias)session.Prefs.Rename(card.Style,f.Alias);
                if(!current.Equals(pick))session.Closet.ForgetSwap();
            }else session.Closet.Wear(card,current.Kind==Partner.Cat&&current.Id==card.Id);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            if(edited)session.Album.Edit(f.Who,f.Who.Pinned,old);
            return "保存未完成，已保留预览，请稍后再试";
        }
        next=pick;session.Applied=f.Copy();session.Pair=false;
        host.Commands|=HostCommand.Apply;
        if(!automatic){
            Packs.Rotation.Manual();
            host.Commands|=HostCommand.Close;
        }
        return null;
    }
    static bool Buffer(ref Bitmap bitmap,int w,int h){
        if(w<=0||h<=0||w>4320||h>2880||(long)w*h>6800000)
            throw new ArgumentOutOfRangeException(nameof(w));
        if(bitmap!=null&&bitmap.Width==w&&bitmap.Height==h)return false;
        // The previous frame was consumed before this callback. Release it
        // first so a resize never needs two full-size presentation surfaces.
        bitmap?.Dispose();bitmap=null;
        bitmap=new Bitmap(w,h);return true;
    }
    void ReleaseSheet(){
        canvas?.Dispose();canvas=null;
        sheet?.Dispose();sheet=null;
        previousEdit=null;
        Shelf.Release();
    }
    void Frame(ref StudioIO io,long t){
        var page=Page;
        if(page==null||!page.Visible)return;
        int scale=io.Density;
        int w=checked(io.Width*scale),h=checked(io.Height*scale);
        if(sheet!=null&&(sheet.Width!=w||sheet.Height!=h)){
            canvas?.Dispose();canvas=null;
        }
        if(Buffer(ref sheet,w,h)){
            page.ClientSize=new Size(w,h);
            page.Invalidate();redrawAt=0;
        }
        if(t>=redrawAt||page.Dirty){
            page.PumpNative();
            redrawAt=t+page.NextFrame;
        }
        if(page.Dirty){
            canvas??=Graphics.FromImage(sheet);
            int state=canvas.Save();
            try{
                // Both views repaint their own opaque paper or wall.
                page.Draw(canvas);
            }catch{page.Invalidate();throw;}
            finally{canvas.Restore(state);}
            io.Dirty=1;
        }
        io.Image(sheet);
        io.Cursor=(int)page.Cursor;
        io.NextMs=page.NextFrame;
        var box=page.ActiveControl;
        if(box!=null){
            var b=box.Bounds;
            io.EditX=b.X/scale;io.EditY=b.Y/scale;
            io.EditWidth=b.Width/scale;io.EditHeight=b.Height/scale;
            io.EditMax=box.MaxLength;io.SelectAll=box.SelectRequested?1:0;
            if(previousEdit!=box||box.SelectRequested)io.Dirty=1;
            box.SelectRequested=false;
            io.Write(box.Text);
        }else if(previousEdit!=null)io.Dirty=1;
        previousEdit=box;
    }
    void Close(){
        Page?.Dispose();Page=null;
        ReleaseSheet();
        if(drop==null)Font.ReleaseFaces();
        waitingPhoto=false;
        Packs?.Flush();
    }
    public void Dispose(){
        Close();HideDrop();Packs?.Stop();
        CardCloset.Live=null;
    }

    [UnmanagedCallersOnly]
    internal static int Invoke(int op,StudioIO* data){
        if(data==null||data->Size!=sizeof(StudioIO)||Instance==null)return -2;
        try{return Instance.Run(op,ref *data);}
        catch(Exception ex){
            Console.Error.WriteLine("Studio {0}: {1}",op,ex);
            if(op==10)Instance.HideDrop();
            return -1;
        }
    }
    internal int Run(int op,ref StudioIO io){
        io.Dirty=io.Commands=io.EditMax=io.SelectAll=io.AcceptsInput=io.AudioLength=io.AudioFlags=0;
        io.Alpha=1;io.Pixels=io.Audio=0;
        io.NextMs=250;
        long t=clock.ElapsedMilliseconds;
        switch(op){
            case 1:Open(ref io);Frame(ref io,t);break;
            case 2:Frame(ref io,t);break;
            case 3:Page?.Pointer(io.Action,io.X*io.Density,io.Y*io.Density,io.Delta,io.Mods);break;
            case 4:io.AcceptsInput=Page?.Key((Keys)(io.Key|io.Mods),io.Action!=0)==true?1:0;break;
            case 5:if(Page?.ActiveControl is TextBox box)box.Text=io.Read();break;
            case 6:Page?.StudioFocus(io.Action!=0);break;
            case 7:Page?.RequestHomeClose();break;
            case 8:Close();break;
            case 9:waitingPhoto=false;Page?.SavePhotoAs(io.Read());break;
            case 10:
                Ready(io.Source==0?io.Region:io.Source);
                Pulse(ref io,t);
                // A compositor can allow a local companion window but no global
                // position. Offer the same unopened pack inside that window.
                if(io.Has(Mini)){
                    HideDrop();
                    if(Page==null&&!io.Has(Locked|Paused|FullScreen|Hidden)&&Packs.OfferPending)
                        host.Commands|=HostCommand.NewPack;
                }else Delivery(ref io,t);
                // Ask the host for a fresh outfit snapshot only when a
                // rotation is pending. This avoids work on the frame loop.
                if(CanRotate(io))host.Commands|=HostCommand.RotationReady;
                break;
            case 11:drop?.Pointer(io.Action,io.X,io.Y,0,0);break;
            case 12:if(drop!=null&&gift==null)Packs?.AcknowledgeOffer();break;
            case 13:HideDrop();Packs?.Stop();nextPulse=0;break;
            case 14:{
                var previous=current;
                Sync(ref io);
                if(!current.Equals(previous))Page?.SyncDesktop(current);
                break;
            }
            case 15:
                if(Page!=null){Page.ParkNative();ReleaseSheet();}
                break;
            case 16:Sync(ref io);Page?.SyncDesktop(current);Open(ref io);break;
            case 17:HideDrop();tryAfter=t+5000;break;
            case 18:
                DisplayFrame sound=default;Page?.TakeAudio(io.Action,ref sound);
                io.Audio=sound.Wav;io.AudioLength=sound.WavLength;io.AudioFlags=sound.Sounds;break;
            case 19:Stock(ref io);break;
            case 20:
                if(CanRotate(io)){
                    Sync(ref io);
                    Packs.Rotation.TrySwitch(Packs,CardCloset.Live,current,!io.Has(NoFigures),
                        s=>ApplyChoice(s,true)==null);
                    // A passive mini-window badge may stay up for days.
                    if(io.Has(Mini)&&Packs.OfferPending)host.Commands|=HostCommand.NewPack;
                }
                break;
            default:return -3;
        }
        if(Page!=null){
            if(Page.Closed)host.Commands|=HostCommand.Close;
            if(!waitingPhoto&&Page.PendingPhoto is string filename){
                waitingPhoto=true;host.Commands|=HostCommand.SavePhoto;io.Write(filename);
            }
        }
        if((host.Commands&HostCommand.Apply)!=0){io.Kind=next.Kind;io.Id=next.Id;}
        if((host.Commands&HostCommand.SaveUpdate)!=0){
            io.Source=host.UpdateOptions.Source;
            io.Flags=(io.Flags&~Automatic)|(host.UpdateOptions.Automatic?Automatic:0);
        }
        io.Commands=(int)host.Commands;host.Commands=0;
        return 0;
    }
}
