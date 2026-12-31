using System;
using System.Drawing;
using System.Diagnostics;
using System.Drawing.Drawing2D;

partial class DesktopCat
{
    NativeTrail trailLayer;
    void EndCardTrail(){trailLayer?.Dispose();trailLayer=null;}
    void FollowCardTrail(Input input,float unit){
        int id=DesktopRole.Id;
        PetLook look=model.Preview??(Outfits.Fitting??Outfits.Saved)[id];
        int value=look.CardTrail;
        if(value<=0||value>CardTracks.Count||reducedMotion||DesktopRole.Fixed){
            EndCardTrail();return;
        }
        if(trailLayer!=null && trailLayer.Cold(input.time))EndCardTrail();
        if(guide.Alpha!=255||input.reset||input.obscured||input.menu||input.noPointer||
            input.dragging||input.textPointer||input.precision&&input.toy==CursorToys.Default){
            trailLayer?.Stop();
            return;
        }
        if(trailLayer==null){
            if(kitten.state!="walk"&&kitten.state!="run")return;
            trailLayer=new NativeTrail();
        }
        trailLayer.Follow(value,kitten.state,input.time,area.X+(float)kitten.x,area.Y+(float)kitten.y,
            unit,dpi,area,input.pointer,CardTracks.Wake(id,look.Buddy,look.Myth,kitten.pose));
    }

    // CardTrailRun and CardTrailInk are the desktop implementations. Instead
    // of creating a layered window, expose the same 640px scratch plane.
    sealed class NativeTrail : IDisposable
    {
        const int Side=640;
        readonly CardTrailRun run=new CardTrailRun();
        readonly CardTrailInk ink=new CardTrailInk();
        readonly SceneCanvas image=new SceneCanvas();
        internal PawSurface Output;
        double last, due, cost, lastActive;
        Rectangle lastScreen;
        float lastDpi,lastUnit;
        internal bool Cold(double time)=>Output.Pixels==IntPtr.Zero&&time-lastActive>8;
        internal void Stop(){run.Clear();Output=default;last=due=cost=0;}
        internal void Follow(int value,string state,double time,float x,float y,float unit,float dpi,
            Rectangle screen,Point cursor,CardWake wake){
            if(state=="walk"||state=="run")lastActive=time;
            bool reset=screen!=lastScreen||lastDpi!=dpi||lastUnit!=unit;
            lastScreen=screen;lastDpi=dpi;lastUnit=unit;
            run.Advance(value,time,x,y,unit,dpi,state,reset,wake);
            if(run.Count==0){Output=default;last=due=cost=0;return;}
            if(Output.Pixels!=IntPtr.Zero && time+.000001<Math.Max(last+1.0/36,due))return;
            Rectangle box=run.Bounds(Side,screen);
            if(box.Width<=0||box.Height<=0){Output=default;return;}
            image.Ensure(Side,Side);
            var g=image.Canvas;
            g.InterpolationMode=InterpolationMode.Default;
            long start=Stopwatch.GetTimestamp();
            image.Clear(box.Width,box.Height);
            run.Paint(g,ink,box,time,cursor,dpi);
            Output=image.Result(box,198);
            ClearTip(Output.Pixels,Output.Stride,box,cursor,dpi);
            var elapsed=(Stopwatch.GetTimestamp()-start)/(double)Stopwatch.Frequency;
            cost+=.14*(Math.Min(.018,elapsed)-cost);
            due=Math.Max(time,due+Math.Min(.05,cost*8));
            last=time;
        }
        public void Dispose(){ink.Dispose();image.Dispose();}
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
    }
}
