#if PAW_CARD_LAB
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class DesktopCat
{
    CardTrailLayer trailLayer;
    void EndCardTrail(){
        if(trailLayer!=null){trailLayer.Dispose();trailLayer=null;}
    }
    void FollowCardTrail(Input input,float unit){
        if(test)return;
        int id=DesktopRole.Id;
        PetLook look=model.Preview??(Outfits.Fitting??Outfits.Saved)[id];
        int value=look.CardTrail;
        if(value<=0||value>CardTracks.Count||reducedMotion||DesktopRole.Fixed||
            paused||fullscreen||legacy||shuttingDown||PanelOpen){
            EndCardTrail();return;
        }
        if(trailLayer!=null&&trailLayer.Cold(input.time))EndCardTrail();
        if(!Visible||!ready||guide.Alpha!=255||input.reset||
            input.obscured||input.menu||input.noPointer||input.dragging||input.textPointer||
            input.precision&&cursorToy==CursorToys.Default){
            if(trailLayer!=null)trailLayer.Stop();
            return;
        }
        if(trailLayer==null){
            if(kitten.state!="walk"&&kitten.state!="run")return;
            trailLayer=new CardTrailLayer(this,trayMenu);
        }
        trailLayer.Follow(value,kitten.state,input.time,area.X+(float)kitten.x,area.Y+(float)kitten.y,
            unit,dpi,area,input.pointer,hideFromCapture,CardTracks.Wake(id,look.Buddy,look.Myth,kitten.pose));
    }

    // Limit drawing work independently of sample input and mark lifetimes.
    // A sustained 5 ms pass requests 25 Hz. A slow system can still keep
    // up with turns at 20 Hz. Isolated scheduling spikes do not cap the rate.
    internal struct CardTrailPace
    {
        double last,due,cost;
        internal bool Ready(double time){return time+.000001>=Math.Max(last+1.0/36,due);}
        internal void Record(double time,double elapsed){
            cost+=.14*(Math.Min(.018,elapsed)-cost);
            double interval=Math.Min(.05,cost*8);
            due=Math.Max(time,due+interval);
            last=time;
        }
    }

    // Keep footprints behind the pet without enlarging every animal frame.
    // No timer, input listener, or screen sample. The parent's regular Withdraw
    // path hides this surface synchronously even when subsequent ticks stop.
    internal sealed class CardTrailLayer : Form
    {
        const int Side=640;
        readonly Form host;
        readonly ContextMenuStrip tray;
        readonly CardTrailRun run=new CardTrailRun();
        readonly CardTrailInk ink=new CardTrailInk();
        IntPtr memoryDC,buffer,saved,pixels;
        Bitmap image;
        Graphics canvas;
        bool affinitySet,privateMode,excluded,failed;
        CardTrailPace pace;
        double lastActive;
        Rectangle lastScreen;
        float lastDpi,lastUnit;
        internal bool Cold(double time){return !Visible&&time-lastActive>8;}
        internal CardTrailLayer(Form anchor,ContextMenuStrip menu=null){
            tray=menu;
            if(tray!=null)tray.Opened+=TrayOpened;
            host=anchor;
            host.VisibleChanged+=HostChanged;
            host.Disposed+=HostDisposed;
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            TopMost=true;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            Bounds=new Rectangle(-20000,-20000,1,1);
            Text="PawCursor · 足迹";
        }
        void TrayOpened(object sender,EventArgs e){Stop();}
        void HostChanged(object sender,EventArgs e){
            if(!host.Visible){Stop();ReleaseSurface();}
        }
        void HostDisposed(object sender,EventArgs e){Dispose();}
        protected override CreateParams CreateParams{
            get{
                var p=base.CreateParams;
                p.ExStyle|=0x80000|0x20|0x80|0x08000000;
                return p;
            }
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override void WndProc(ref Message msg){
            if(msg.Msg==0x84){msg.Result=new IntPtr(-1);return;}
            base.WndProc(ref msg);
        }
        protected override void OnHandleCreated(EventArgs e){
            affinitySet=false;
            base.OnHandleCreated(e);
        }
        bool Surface(){
            if(canvas!=null)return true;
            memoryDC=CreateCompatibleDC(IntPtr.Zero);
            if(memoryDC==IntPtr.Zero)return false;
            var h=new Header{size=40,width=Side,height=-Side,planes=1,depth=32};
            buffer=CreateDIBSection(memoryDC,ref h,0,out pixels,IntPtr.Zero,0);
            if(buffer==IntPtr.Zero||pixels==IntPtr.Zero)return false;
            saved=SelectObject(memoryDC,buffer);
            if(saved==IntPtr.Zero)return false;
            image=new Bitmap(Side,Side,Side*4,PixelFormat.Format32bppPArgb,pixels);
            canvas=Graphics.FromImage(image);
            canvas.SmoothingMode=SmoothingMode.AntiAlias;
            canvas.PixelOffsetMode=PixelOffsetMode.HighQuality;
            return true;
        }
        // GDI+ has completed its writes before this DIB is reused. Clear
        // only the active rows, including the last pixel on odd widths.
        unsafe void Erase(Rectangle box){
            for(int y=0;y<box.Height;y++){
                long* row=(long*)((uint*)pixels+y*Side);
                int n=box.Width>>1;
                while(n>=4){row[0]=row[1]=row[2]=row[3]=0;row+=4;n-=4;}
                while(n-- > 0)*row++=0;
                if((box.Width&1)!=0)*(uint*)row=0;
            }
        }

        // A tall flame or a particle can drift into the tip even if its
        // origin is clear. Fade just this small disc out of the premultiplied
        // buffer. All four channels receive the same coverage.
        internal static unsafe void ClearTip(IntPtr data,int stride,Rectangle box,Point cursor,float dpi){
            int cx=cursor.X-box.Left,cy=cursor.Y-box.Top;
            int r=(int)Math.Ceiling(11*dpi);
            int left=Math.Max(0,cx-r),right=Math.Min(box.Width-1,cx+r);
            int top=Math.Max(0,cy-r),bottom=Math.Min(box.Height-1,cy+r);
            if(left>right||top>bottom)return;
            float inside=36*dpi*dpi,outer=121*dpi*dpi;
            for(int y=top;y<=bottom;y++){
                uint* row=(uint*)((byte*)data+y*stride);
                int dy=y-cy;
                for(int x=left;x<=right;x++){
                    uint c=row[x];
                    if(c==0)continue;
                    int dx=x-cx,q=dx*dx+dy*dy;
                    if(q>=outer)continue;
                    if(q<=inside){row[x]=0;continue;}
                    uint a=(uint)(256*(q-inside)/(outer-inside));
                    uint rb=((c&0x00ff00ff)*a>>8)&0x00ff00ff;
                    uint ag=(((c>>8)&0x00ff00ff)*a)&0xff00ff00;
                    row[x]=rb|ag;
                }
            }
        }
        internal void Stop(){
            run.Clear();pace=new CardTrailPace();
            if(Visible)Hide();
        }
        internal void Follow(int value,string state,double time,float x,float y,float unit,float dpi,
            Rectangle screen,Point cursor,bool hideFromCapture,CardWake wake=CardWake.Ground){
            if(failed||!host.Visible)return;
            if(state=="walk"||state=="run")lastActive=time;
            // Scale itself saturates on large monitors. A DPI or workspace
            // change must still hide the old surface before any frame skip.
            bool reset=screen!=lastScreen||lastDpi!=dpi||lastUnit!=unit;
            lastScreen=screen;lastDpi=dpi;lastUnit=unit;
            run.Advance(value,time,x,y,unit,dpi,state,reset,wake);
            if(run.Count==0){
                if(Visible)Hide();
                pace=new CardTrailPace();
                return;
            }
            if(!IsHandleCreated)CreateHandle();
            if(!affinitySet || privateMode!=hideFromCapture){
                privateMode=hideFromCapture;
                excluded=Pocket.Native.CaptureExclusion(Handle,privateMode);
                affinitySet=true;
            }
            // Never leave the trail visible to a recording if the user has
            // asked to hide overlays and the platform lacks that capability.
            if(privateMode&&!excluded){if(Visible)Hide();return;}
            if(Visible&&!pace.Ready(time))return;
            Rectangle box=run.Bounds(Side,screen);
            if(box.Width<=0||box.Height<=0){if(Visible)Hide();return;}
            if(!Surface()){failed=true;Stop();ReleaseSurface();return;}
            long start=Stopwatch.GetTimestamp();
            // A single fixed DIB holds every direction of travel. Clear and
            // present just the section used this frame, in premultiplied alpha.
            Erase(box);
            run.Paint(canvas,ink,box,time,cursor,dpi);
            canvas.Flush(FlushIntention.Sync);
            ClearTip(pixels,Side*4,box,cursor,dpi);
            Point origin=box.Location,src=Point.Empty;
            Size extent=box.Size;
            var pet=host as DesktopCat;
            var blend=new Blend{opacity=pet==null?(byte)198:pet.FadePet(198),alpha=1};
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref origin,ref extent,memoryDC,ref src,0,ref blend,2)){
                Stop();return;
            }
            pace.Record(time,(Stopwatch.GetTimestamp()-start)/(double)Stopwatch.Frequency);
            if(!Visible){
                Show();
                SetWindowPos(Handle,host.Handle,0,0,0,0,0x13);
            }
        }
        void ReleaseSurface(){
            if(canvas!=null){canvas.Dispose();canvas=null;}
            if(image!=null){image.Dispose();image=null;}
            if(saved!=IntPtr.Zero)SelectObject(memoryDC,saved);
            if(buffer!=IntPtr.Zero)DeleteObject(buffer);
            if(memoryDC!=IntPtr.Zero)DeleteDC(memoryDC);
            memoryDC=buffer=saved=pixels=IntPtr.Zero;
        }
        protected override void Dispose(bool disposing){
            if(disposing && !IsDisposed){
                if(tray!=null)tray.Opened-=TrayOpened;
                host.VisibleChanged-=HostChanged;
                host.Disposed-=HostDisposed;
                ink.Dispose();
                ReleaseSurface();
            }
            base.Dispose(disposing);
        }
    }
}
#endif
