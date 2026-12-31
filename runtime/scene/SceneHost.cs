using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Pocket;

partial class DesktopCat : IDisposable
{
    partial void SceneAudioFrame(int volume, Partner role, PetLook look, string state, double time,
        int hit, bool voice, string motionCue, bool shoreQuiet, bool audible);
    partial void SceneFigureAudio(int volume, Partner role, Cue cue, double time, bool audible);
    partial void SceneStopAudio();

    struct Input
    {
        public Point pointer;
        public int press, raw, scroll, volume, toy;
        public bool grab, busy, reset, toyReaction, dragging, precision, textPointer, menu, noPointer, leftHeld, obscured;
        public string demo;
        public double time, dt;
    }
    struct Pose
    {
        public Point origin;
        public string state;
        public int hit;
        public bool voice;
        public string motionCue;
        public PointF? ball;
    }
    readonly bool test=false;
    readonly int coat=0;
    bool PetHidden => guide.Alpha == 0;
    int count,side;
    IntPtr dibPixels,monitor;
    float scale,dpi;
    Graphics bmpGraphics;
    Partner DesktopRole;
    Rectangle area;
    RectangleF caret;
    bool reducedMotion, yarn;

    readonly string profile;
    readonly CompanionLibrary library;
    readonly Companions companions=new Companions();
    bool resetNext;
    Rectangle previousArea;
    Cue figureCue;
    SpaceMap edgeScores;
    int volume;
    double now;

    internal DesktopCat(string profile){
        this.profile=profile;
        library=new CompanionLibrary(Path.Combine(profile,"Companions"));
        companions.Sound+=FigureSound;
    }
    void FigureSound(Cue cue){
        figureCue=cue;
        if(!noAudio){
            try{SceneFigureAudio(volume,DesktopRole,cue,now,guide.Audible);}
            catch(Exception ex) when(SceneSeed.ReadFault(ex)){MuteUnavailableSource();}
        }
    }
    bool catalogReady,allPacks;
    void LoadCatalog(bool external,bool changed)
    {
        // The desktop can run a stock role without either instantiating the
        // 36 guest rigs or installing them into a fresh profile. A persistent
        // key (and any explicit external slot) always requires the full
        // signed inventory, with the original group and rollback checks.
        if(catalogReady && !changed && (!external||allPacks))return;
        PawCatalog.Snapshot next;
        bool full=external||allPacks;
        // Once an external role was selected, keep validating the same
        // inventory on changes. Do not throw away all verified models just
        // because a built-in role was on screen during the notification.
        // A locked external collection must not block ordinary stock roles.
        try {
            if(external)library.InstallStarters();
            next=library.Scan(!full);
        } catch(Exception ex) when(full && !external && SceneSeed.ReadFault(ex)) {
            next=library.Scan(true);full=false;
        }
        if(!PawCatalog.Current.Matches(next))PawCatalog.Publish(next);
        allPacks=full;catalogReady=true;
    }
    int wardrobeGeneration=-1;
    // Each slot records presence and a digest, so an empty file is not
    // confused with a missing one. Hold the share locks through parsing.
    readonly byte[] wardrobeStamp=new byte[3*33];
    static void Fingerprint(FileStream file,Span<byte> slot){
        slot=slot.Slice(0,33);
        if(file==null){slot.Clear();return;}
        slot[0]=1;
        System.Security.Cryptography.SHA256.HashData(file,slot.Slice(1));
    }
    void LoadWardrobe(){
        using var stock=Guard(Path.Combine(profile,"outfits-v1.txt"));
        using var packs=Guard(Path.Combine(profile,"outfits-packs.txt"));
        using var cards=Guard(Path.Combine(profile,"closet.v2"));
        Span<byte> stamp=stackalloc byte[3*33];
        Fingerprint(stock,stamp);
        Fingerprint(packs,stamp.Slice(33));
        Fingerprint(cards,stamp.Slice(66));
        // The same saved key may address a different slot after a pack
        // refresh. Reparse on each real content or catalogue change.
        if(wardrobeGeneration==PawCatalog.Generation && stamp.SequenceEqual(wardrobeStamp))return;
        var closet=cards==null?null:new CardCloset(profile);
        if(closet!=null&&closet.Damaged)throw new InvalidDataException("Unreadable companion wardrobe");
        Outfits.Load(profile);
        CardCloset.Live=closet;
        stamp.CopyTo(wardrobeStamp);
        wardrobeGeneration=PawCatalog.Generation;
    }
    static bool ReadPartner(string path,Roster roster){
        using var file=File.OpenHandle(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        long size=RandomAccess.GetLength(file);
        if(size<=0 || size>1024)return false;
        Span<byte> buffer=stackalloc byte[(int)size];
        for(int offset=0;offset<buffer.Length;){
            int n=RandomAccess.Read(file,buffer.Slice(offset),offset);
            if(n==0)return false;
            offset+=n;
        }
        // The current serializer writes UTF-8 without a BOM. Keep support
        // for the legacy reader's other encodings, including UTF-16/32.
        string value=buffer[0]==0 || buffer[0]>=128
            ? File.ReadAllText(path) : System.Text.Encoding.UTF8.GetString(buffer);
        return roster.Parse(value);
    }
    internal Partner Reload(bool packsChanged=false){
        var roster=new Roster();
        var file=new FileInfo(Path.Combine(profile,"partners.txt"));
        bool loaded=file.Exists;
        if(Directory.Exists(file.FullName) || loaded && !ReadPartner(file.FullName,roster))
            throw new InvalidDataException("Unreadable partner selection");
        string key=roster.Active==Partner.Cat?roster.SelectedPack:null;
        bool unresolved=key!=null && PawCatalog.IdFor(key)<0;
        LoadCatalog(key!=null,packsChanged||unresolved);
        if(loaded)roster.RefreshPacks();
        if(!loaded){
            // Before partners.txt, the first settings line carried the pet and size.
            var legacy=new FileInfo(Path.Combine(profile,"settings.txt"));
            if(!legacy.Exists && Path.GetFileName(profile)=="PawCursorFusion"){
                string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if(string.Equals(Path.GetFullPath(profile),Path.Combine(local,"PawCursorFusion"),StringComparison.OrdinalIgnoreCase)){
                    foreach(string name in new[]{"settings.txt","options-independent.txt","options.txt"}){
                        var previous=new FileInfo(Path.Combine(local,"PawCursor",name));
                        if(previous.Exists){legacy=previous;break;}
                    }
                }
            }
            if(legacy.Exists){
                if(legacy.Length>65536)throw new InvalidDataException("Oversized settings");
                using var reader=legacy.OpenText();
                var values=reader.ReadLine()?.Split(',');
                if(values==null || values.Length<4 || !int.TryParse(values[0],out int id) ||
                   !int.TryParse(values[1],out int size) || id<0 || id>=Cat.CoatCount || size<0 || size>2)
                    throw new InvalidDataException("Unreadable settings");
                roster.Import(id,size,2,null);
            }
        }
        var selected=roster.Current;
        // Warm only the selected body before retiring a known-good role.
        if(selected.Kind!=Partner.Cat)
            Wardrobe.Get(selected.Group?Wardrobe.FirstBall:selected.ArtId);
        LoadWardrobe();
        Configure(selected,null);
        return DesktopRole;
    }

    internal void Configure(Partner role,string serializedLook){
        if(role.Kind==Partner.Cat && role.Id>=PawCatalog.BuiltInCount && role.Id<Outfits.Figure && !allPacks){
            LoadCatalog(true,false);
            LoadWardrobe();
        }
        if(!role.Valid)throw new ArgumentException("Invalid companion or follow mode");
        PetLook[] fitting=null;
        if(!string.IsNullOrEmpty(serializedLook)){
            int id=role.Kind==Partner.Cat?role.Id:Outfits.Figure+role.ArtId;
            if(!PetLook.Read(id,serializedLook,out var look) || role.Kind==Partner.Cat&&!Rewards.ValidLook(id,look))throw new ArgumentException("Invalid outfit");
            fitting=(PetLook[])Outfits.Saved.Clone();fitting[id]=look;
        }
        SceneStopAudio();
        EndCardTrail();
        if(role.Kind==Partner.Cat){
            if(DesktopRole.Kind!=Partner.Cat)Art.Release();
            figureCanvas.Dispose();
        }else if(DesktopRole.Kind!=Partner.Cat)Wardrobe.Retain(role.ArtId);
        if(role.Figure){
            EndRenderer();catCanvas.Dispose();bmpGraphics=null;dibPixels=0;side=0;
        }
        Outfits.Fitting=fitting;
        DesktopRole=role;configured=true;
        ForgetCardMonitors();
        previousModel=0;hasTip=false;resetNext=true;
    }
    // A transient menu, an occlusion fade and a frame cap must not park.
    // The caller guarantees no surface is presented while buffers are freed.
    internal void Park(){
        resetNext=true;
        SceneStopAudio();EndRenderer();
        catCanvas.Dispose();figureCanvas.Dispose();
        bmpGraphics=null;dibPixels=0;side=0;
        Art.Release();Shelf.Release();
    }
    public void Dispose(){
        Park();
        companions.Sound-=FigureSound;
        Outfits.Fitting=null;CardCloset.Live=null;
        System.Windows.Forms.Screen.AllScreens=Array.Empty<System.Windows.Forms.Screen>();
    }
    static unsafe void Text(byte* address,string value){
        if(!string.IsNullOrEmpty(value))
            System.Text.Encoding.UTF8.TryGetBytes(value.AsSpan(),new Span<byte>(address,47),out _);
    }

    internal unsafe void Step(PawInput* f,PawOutput* o)
    {
        if(!double.IsFinite(f->Time)||!double.IsFinite(f->Dt)||!float.IsFinite(f->Dpi)||
            f->Dpi<.25f||f->Dpi>8 || f->Work.Value.Width<=0 || f->Work.Value.Height<=0)
            throw new ArgumentException("Invalid frame geometry or time");
        bool monitorChange=SetMonitors(f);
        area=f->Work.Value;
        bool reset=resetNext||f->Has(SceneFlags.Reset)||monitorChange||dpi!=f->Dpi||area!=previousArea;
        // A failed frame cannot be reused as the origin for the next step.
        resetNext=true;
        previousArea=area;dpi=f->Dpi;now=f->Time;volume=f->Volume;
        caret=f->Caret.Value;figureCue=Cue.None;
        bool paint=f->Has(SceneFlags.Paint);
        reducedMotion=f->Has(SceneFlags.Reduced);
        yarn=f->Has(SceneFlags.Yarn);
        guide.KeepClear=f->Has(SceneFlags.KeepClear);
        guide.Distance=Math.Clamp(f->Distance,0,2);guide.Policy=f->Policy;
        Cat.BodyOutline=f->Has(SceneFlags.Outline);
        if(f->Nearby!=null){
            var region=f->Nearby->Region.Value;
            if(region.Width<=0||region.Height<=0)throw new ArgumentException("Invalid space map");
            // A new sample supersedes the old one, including a pending
            // landing. Copy all scores before this frame enters the guide.
            var map=edgeScores??=new SpaceMap(region);
            map.Region=region;
            new ReadOnlySpan<byte>(f->Nearby->Edges,map.Edges.Length).CopyTo(map.Edges);
            guide.Nearby=map;
        }
        var input=new Input{
            pointer=new Point(f->X,f->Y),time=f->Time,dt=Math.Clamp(f->Dt,.001,.06),reset=reset,
            press=Math.Min(f->Press,3),raw=f->Press,scroll=f->Scroll,volume=f->VolumeKey,toy=f->Toy,
            grab=f->Has(SceneFlags.Grab),busy=f->Has(SceneFlags.Busy),toyReaction=f->Has(SceneFlags.ToyReaction),
            dragging=f->Has(SceneFlags.Drag),precision=f->Has(SceneFlags.Precision),textPointer=f->Has(SceneFlags.Text),
            menu=f->Has(SceneFlags.Menu),noPointer=f->Has(SceneFlags.NoPointer),leftHeld=f->Has(SceneFlags.LeftHeld),
            obscured=f->Has(SceneFlags.Obscured),demo=f->Demo==null?"":Marshal.PtrToStringUTF8((nint)f->Demo)
        };
        if(input.noPointer){
            input.press=input.raw=input.scroll=input.volume=0;
            input.leftHeld=input.dragging=input.grab=input.busy=input.precision=false;
        }
        var role=DesktopRole;
        string state;
        bool calm,sleep;
        if(role.Kind==Partner.Cat){
            if(reset)CreateSurface();
            Pose pose=Render(input,paint);
            state=pose.state;
            var look=CardCloset.Display(role.Id,(Outfits.Fitting??Outfits.Saved)[role.Id]);
            if(!noAudio){
                try{SceneAudioFrame(volume,role,look,state,now,pose.hit,pose.voice,pose.motionCue,kitten.ShoreQuiet,guide.Audible);}
                catch(Exception ex) when(SceneSeed.ReadFault(ex)){MuteUnavailableSource();}
            }
            calm=(state=="idle"||state=="sit")&&input.press==0&&input.scroll==0&&!input.grab;
            sleep=state=="sleep";
            o->IntervalMs=sleep?48:calm?22:10;
            if(role.Spot==Partner.Classic)
                o->IntervalMs=guide.Alpha==0?36:guide.Alpha<255?12:calm?18:o->IntervalMs;
            o->Hit=pose.hit;o->Voice=pose.voice?1:0;
            Text(o->MotionCue,pose.motionCue);
            if(paint&&!PetHidden){
                o->Cat=catCanvas.Result(new Rectangle(pose.origin,new Size(side,side)),guide.Alpha);
                if(pose.ball.HasValue){
                    o->Flags|=SceneResult.Ball;
                    o->BallX=pose.origin.X+pose.ball.Value.X;o->BallY=pose.origin.Y+pose.ball.Value.Y;
                }
                if(trailLayer!=null)o->Trail=trailLayer.Output;
            }
        }else{
            var sample=new FrameInput{
                x=input.pointer.X,y=input.pointer.Y,time=now,dt=input.dt,reset=reset,
                press=input.raw,scroll=input.scroll,dragging=input.dragging,precision=input.precision,
                textPointer=input.textPointer,menu=input.menu,leftHeld=input.leftHeld,busy=input.busy,
                noPointer=input.noPointer,reduced=reducedMotion,caret=caret,obscured=input.obscured
            };
            guide.Cast(companions,role,area,dpi,sample);
            if(reset && role.Duo)CreateSurface();
            if(!guide.Audible || volume<=0)SceneStopAudio();
            calm=companions.Calm;sleep=companions.Actors.Sleeping;
            state=sleep?"sleep":calm?"sit":"move";
            o->IntervalMs=calm?(sleep?64:32):10;
            o->FigureCue=(int)figureCue;
            if(paint&&!PetHidden){
                if(role.Duo){
                    Vec foot=companions.Duet.CatFoot;
                    var pos=PaintCat(foot.X,foot.Y,(float)companions.Unit,6,companions.Duet.Cat.pose,companions.Actors.Time);
                    o->Cat=catCanvas.Result(new Rectangle(pos,new Size(side,side)),guide.Alpha);
                }
                o->Figures=PaintFigures(companions.Actors);
            }
        }
        if(guide.Audible)o->Flags|=SceneResult.Audible;
        if(sleep)o->Flags|=SceneResult.Sleeping;
        if(calm)o->Flags|=SceneResult.Calm;
        if(Cat.PocketRasterEntry!=IntPtr.Zero)o->Flags|=SceneResult.Raster;
        if(paint&&!PetHidden)o->Flags|=SceneResult.Drawn;
        if(trailLayer==null||trailLayer.Output.Pixels==IntPtr.Zero)o->Flags|=SceneResult.TrailStop;
        o->Alpha=guide.Alpha;
        o->Footprint=new PawRect(guide.Footprint);
        Text(o->State,state);
        resetNext=false;count++;
    }
}
