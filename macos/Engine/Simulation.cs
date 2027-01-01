using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Pocket;

// AppKit uses points. Both the model and the placement rectangle below use
// top-left origins in the current display's local coordinates. Only the final
// pixel buffer is scaled for Retina, so crossing displays cannot change speed.
[StructLayout(LayoutKind.Sequential)]
internal struct Tick
{
    public double Width, Height, Scale, X, Y, Delta, PinX, PinY;
    public int Kind, Id, Size, Spot, Flags, Buttons, Scroll, Action, Toy, Volume;
    public int Display, Left, Top, Foreground;
    public LookBuffer Look;
    public const int Stage = 1, Reset = 2, Inside = 4, Grab = 8, ToyPlay = 16,
        Drag = 32, Reduce = 64, NoPointer = 128, Menu = 256, Held = 512,
        DistanceBit = 1024, Sample = 4096, Precision = 8192,
        HideOutline = 16384, CustomLook = 32768, TextPointer = 65536, PointerPolicy = 131072,
        // Bits 17 through 20 encode the four pointer policy switches.
        AllowOverlap = 1<<21, YarnEnabled = 1<<22, ShapeUnavailable = 1<<23, ReservedArea = 1<<24,
        LocalDesktop=1<<25;
    public readonly bool Has(int flag) => (Flags & flag) != 0;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ImagePlane
{
    public nint Pixels;
    public double Left, Top, Width, Height;
    public int PixelWidth, PixelHeight, Stride;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DisplayFrame
{
    public ImagePlane Front, Back;
    public double Alpha;
    public int Sounds, Rest, Holding;
    public int Samples, SampleTenths, SampleState;
    public nint Wav;
    public int WavLength;
}

// Each moving panel owns one recycled backing store, independent of the
// distance between the two partners. The studio uses a single composited view.
internal sealed class SceneBuffer : IDisposable
{
    Bitmap bitmap;
    Graphics graphics;
    public void Dispose()
    {
        graphics?.Dispose(); bitmap?.Dispose();
        graphics=null; bitmap=null;
    }
    public Graphics Begin(RectangleF box, double scale, out ImagePlane plane)
    {
        int w=(int)Math.Ceiling(box.Width*scale), h=(int)Math.Ceiling(box.Height*scale);
        if (w<=0 || h<=0 || w>4096 || h>4096 || (long)w*h>4000000)
            throw new InvalidOperationException("Render bounds out of range");
        if (bitmap==null || bitmap.Width!=w || bitmap.Height!=h)
        {
            Dispose();
            bitmap=new Bitmap(w,h);
            graphics=Graphics.FromImage(bitmap);
            PenKit.Quality(graphics);
        }
        else graphics.Clear(Color.Transparent);
        graphics.ResetTransform();
        graphics.ScaleTransform((float)scale,(float)scale);
        graphics.TranslateTransform(-box.X,-box.Y);
        plane=new ImagePlane {
            Pixels=bitmap.Pixels, Left=box.Left, Top=box.Top, Width=w/scale, Height=h/scale,
            PixelWidth=w, PixelHeight=h, Stride=bitmap.Native.RowBytes
        };
        return graphics;
    }
}

internal sealed partial class Simulation : IDisposable
{
    internal static readonly string[] Moves = {
        "wash", "knead", "pounce", "meow", "pawLeft", "pawRight", "pawBoth",
        "roll", "purr360", "spinFall", "sleep", "wake", "swats3"
    };
    readonly Effects audio = new(false);
    readonly PetLook[] figures = (PetLook[])Outfits.Saved.Clone();
    readonly Companions cast = new();
    readonly DesktopGuide guide = DesktopGuide.ForDesktop();
    readonly MousePlay stagePlay = new();
    readonly SpaceProbe probe = new(null,systemSnapshot:OperatingSystem.IsMacOS());
    bool sampling;
    int sourceDisplay,sourceX,sourceY;
    double sourceScale,menuUntil;
    Kitten kitten = new();
    Cat model;
    readonly SceneBuffer front = new(), back = new();
    Partner role;
    double time, sw, sh;
    int density;
    bool stage, started;
    Vec cursor;
    public string State => role.Kind == Partner.Cat ? kitten.state : cast.Actors.Actor(0).Playing.ToString();
    public bool Crossing => role.Duo && cast.Duet.Crossing;
    public Vec Foot => role.Kind == 0 ? new Vec(kitten.x, kitten.y) : cast.Actors.Actor(0).Foot;
    public Vec CatFoot => role.Duo?cast.Duet.CatFoot:stage?StageFoot():Foot;
    public string CatState => role.Duo?cast.Duet.Cat.state:kitten.state;
    internal double CatYaw => (role.Duo?cast.Duet.Cat:kitten).pose.yaw;
    public double Lift => kitten.pose.offset.y;
    public RectangleF Footprint => guide.Footprint;
    public int LastEvents => audio.LastEvents;
    public Simulation() => cast.Sound += cue => { if(stage || guide.Audible)audio.FigureCue(role,cue,time); };

    public void Dispose()
    {
        probe.Stop();
#if PAW_CARD_LAB
        ink?.Dispose();
#endif
        front.Dispose(); back.Dispose(); model?.Dispose(); audio.Dispose();
    }
    void Prepare(int n)
    {
        if (!role.Figure && (density!=n || model==null))
        {
            model?.Dispose();
            model = new Cat(n);
            density = n;
        }
    }
    void ChangeRole(Partner pick)
    {
        // Studio uses Shelf thumbnails. Only the active desktop selection
        // needs live figure bodies, their coatings and projected faces.
        if (role.Kind!=Partner.Cat)
        {
            if (pick.Kind==Partner.Cat) Art.Release();
            else if (role.ArtId!=pick.ArtId) Wardrobe.Retain(pick.ArtId);
        }
        if (pick.Figure)
        {
            model?.Dispose();
            model=null;
        }
    }

    static Partner Selection(in Tick q)
    {
        var p = Partner.New(q.Kind, q.Id);
        p.Spot = q.Spot; p.Size = q.Size;
        if (q.Spot == 4)
            p.Pin = new Point((int)Math.Round(q.PinX), (int)Math.Round(q.PinY));
        if (!p.Valid) throw new ArgumentOutOfRangeException(nameof(q.Id));
        return p;
    }
    double Zoom => stage ? (role.Size switch { 0 => 1.16, 1 => 1.38, _ => 1.56 })*
        (role.Kind==Partner.Cat?AnimalBook.Scale(role.Id):1) :
        role.Kind==Partner.Cat && role.Spot==Partner.Classic ? role.ClassicScale : role.CatScale;
    Vec StageFoot() => new(sw*.5+64*Math.Tanh((kitten.x-sw*.5)/64),
        sh*.791+8*Math.Tanh((kitten.y-sh*.791)/8));

    void ObserveSpace(in Tick q,in FrameInput f,RectangleF work)
    {
        guide.Nearby=null;
        if (!q.Has(Tick.Sample) || stage || role.Spot!=Partner.Smart || f.reduced || f.noPointer)
        {
            probe.Stop();sampling=false;
            return;
        }
        if(!sampling || f.reset || sourceDisplay!=q.Display || sourceX!=q.Left || sourceY!=q.Top ||
            sourceScale!=q.Scale)
        {
            sampling=true;
            sourceDisplay=q.Display;sourceX=q.Left;sourceY=q.Top;sourceScale=q.Scale;
            probe.ChangeSource(new NativeSpace(q).Read);
        }
        if((f.press&2)!=0)menuUntil=time+1.8;
        bool busy=f.leftHeld || f.press!=0 || f.menu || f.scroll!=0 || f.dragging ||
            f.precision || time<menuUntil;
        var mouse=new Point((int)Math.Round(cursor.X),(int)Math.Round(cursor.Y));
        guide.Nearby=probe.Update(time,mouse,Rectangle.Round(work),1,role,busy,f.scroll!=0,
            (IntPtr)q.Foreground,f.reset?RectangleF.Empty:guide.Footprint);
    }

#if PAW_PORTABLE
    public void CatalogChanged()
    {
        if(role.Kind!=Partner.Cat||role.Id<PawCatalog.BuiltInCount)return;
        audio.FlushPackAudio();
        started=false;
    }
#endif
    public void Advance(in Tick input)
    {
        if (!double.IsFinite(input.Width + input.Height + input.X + input.Y + input.Delta + input.Scale) ||
            input.Width < 80 || input.Height < 80 || input.Width > 65536 || input.Height > 65536)
            throw new ArgumentOutOfRangeException(nameof(input.Width));
        double dt = Math.Clamp(input.Delta, .001, .06);
        time += dt;
        var pick = Selection(input);
        bool preview = input.Has(Tick.Stage), inside = input.Has(Tick.Inside);
        bool reset = !started || input.Has(Tick.Reset) || stage != preview || !role.Equals(pick) ||
            sw != input.Width || sh != input.Height;
        if (role.Kind!=pick.Kind || role.Id!=pick.Id) ChangeRole(pick);
        audio.SetVolume(input.Volume);
        sw = input.Width; sh = input.Height; role = pick; stage = preview;
        cursor = !stage && role.Fixed ? new Vec(input.X,input.Y) : new Vec(Math.Clamp(input.X, 0, sw), Math.Clamp(input.Y, 0, sh));
        if (stage && !inside) cursor = new Vec(sw * .53, sh * .67);
        if (reset)
        {
            audio.ResetScene();
            stagePlay.Clear();menuUntil=0;
            if (role.Kind == Partner.Cat) kitten = new Kitten();
            else if(stage)cast.Start(role, new RectangleF(0, 0, (float)sw, (float)sh), 1, cursor, true);
            started = true;
        }
        int press = input.Buttons & 7;
        int action = input.Action==99 ? -1 : input.Action-1;
        var work=new RectangleF(0,0,(float)sw,(float)sh);
        var sample=new FrameInput {
            dt=dt,time=time,x=cursor.X,y=cursor.Y,width=sw,height=sh,unit=Zoom,
            press=press,scroll=input.Scroll,toy=input.Toy,reset=reset,
            toyReaction=input.Has(Tick.ToyPlay),grab=input.Has(Tick.Grab),
            canGrab=input.Has(Tick.YarnEnabled),shapeUnavailable=input.Has(Tick.ShapeUnavailable),
            dragging=input.Has(Tick.Drag),leftHeld=input.Has(Tick.Held),reduced=input.Has(Tick.Reduce),
            precision=input.Has(Tick.Precision),textPointer=input.Has(Tick.TextPointer),onStage=stage,fastRest=false,caret=RectangleF.Empty,
            noPointer=input.Has(Tick.NoPointer),menu=input.Has(Tick.Menu),obscured=input.Has(Tick.ReservedArea),
            demo=(uint)action < Moves.Length ? Moves[action] : ""
        };
        guide.Distance=Math.Min(2,(input.Flags/Tick.DistanceBit)&3);
        guide.Policy=(input.Flags/Tick.PointerPolicy)&15;
        guide.KeepClear=!input.Has(Tick.AllowOverlap);
        ObserveSpace(input,sample,work);
        bool hand=inside && !reset && !sample.reduced && !sample.leftHeld && !sample.dragging &&
            !sample.noPointer && !sample.menu && press==0 && input.Scroll==0 && action<0;
        if (role.Kind == 0)
        {
            double u = Zoom;
            double x = cursor.X, y = cursor.Y;
            if (stage)
            {
                x = inside ? Math.Clamp(x, sw*.22, sw*.78) : sw*.5-29.55*u;
                y = inside ? Math.Clamp(y, sh*.64, sh*.88) : sh*.791+11.07*u;
            }
            sample.x=x; sample.y=y; sample.animal=role.Id;
#if PAW_CARD_LAB
            Outfit(input,sample);
#endif
            if(stage)
            {
                Vec feet=StageFoot();
                bool dizzy=stagePlay.Push(cursor,feet,u,1,time,hand && kitten.CanWatchMouse);
                sample.fastPull=stagePlay.Flick;
                sample.gazeX=kitten.x+cursor.X-feet.X;
                sample.gazeY=kitten.y+cursor.Y-feet.Y;
                if(dizzy || stagePlay.Watching)kitten.WatchMouse(ref sample,dizzy,stagePlay.Clockwise);
                if(sample.press>2)sample.press=3;
                if(sample.press!=0 && sample.demo=="")
                {
                    sample.demo=Moves[3+sample.press];
                    sample.press=0;
                }
                kitten.Step(sample);
            }
            else guide.Cat(kitten,role,work,1,sample);
#if PAW_CARD_LAB
            AdvanceCompanion(sample);
#endif
            if(!stage && !guide.Audible){audio.Stop();return;}
#if PAW_CARD_LAB
            audio.CardStep(role.Id,dressed,kitten.state,time,kitten.hit,kitten.voice,kitten.motionCue);
#else
            audio.PartnerStep(role.Id,kitten.state,time,kitten.hit,kitten.voice,kitten.motionCue);
#endif
        }
        else
        {
#if PAW_CARD_LAB
            trail.Clear();
#endif
            if(!stage)guide.Cast(cast,role,work,1,sample);
            else if (input.Buttons!=0 || input.Scroll!=0)cast.React(press,input.Scroll,cursor);
            if (action >= 0 && action <= 10) cast.Demo(action, cursor.X < sw*.5 ? -1 : 1);
            if(stage)
            {
                cast.WatchCat(stagePlay,cursor,1,time,hand);
                cast.Step(dt,cursor,inside);
            }
            else if(!guide.Audible)audio.Stop();
        }
        if(input.Action==99)audio.Example(role);
    }

    // Track the actors, not the pointer. A fast cursor move between opposite
    // corners should never create a full desktop-sized RGBA allocation.
    RectangleF Box(double scale)
    {
        if (stage) return new RectangleF(0,0,(float)sw,(float)sh);
        double l,r,t,b;
        if (role.Kind == 0)
        {
            double u = Zoom;
            l=kitten.x-119*u; r=kitten.x+119*u;
            t=kitten.y-171*u; b=kitten.y+71*u;
        }
        else
        {
            var scene=cast.Actors;
            double u=cast.Unit;
            var foot=scene.Actor(0).Foot;
            l=r=foot.X; t=b=foot.Y;
            for (int i=1; i<scene.Count; i++)
            {
                foot=scene.Actor(i).Foot;
                l=Math.Min(l,foot.X); r=Math.Max(r,foot.X);
                t=Math.Min(t,foot.Y); b=Math.Max(b,foot.Y);
            }
            l-=102*u; r+=102*u; t-=(role.Duo?300:216)*u; b+=43*u;
        }
        return RoundedBox(l,t,r,b,scale);
    }
    static RectangleF RoundedBox(double l,double t,double r,double b,double scale)
    {
        // Quantize span, never origin. Reuse buffers during walks and jumps.
        int width = 32*(int)Math.Ceiling((r-l+8)/32);
        int height = 32*(int)Math.Ceiling((b-t+8)/32);
        return new RectangleF((float)(Math.Floor((l-4)*scale)/scale),
            (float)(Math.Floor((t-4)*scale)/scale), width, height);
    }
    public DisplayFrame Render(in Tick q)
    {
        double scale = Math.Clamp(q.Scale, 1, 2);
        bool split = !stage && role.Duo;
        Prepare((stage || scale*Zoom>1.74) ? 3 : 2);
        var result = new DisplayFrame { Alpha=1 };
        var surface = front.Begin(Box(scale),scale,out result.Front);
        int state=surface.Save();
        var oldStyles=Art.StylePreview;
        bool oldOutline=Cat.BodyOutline;
        try
        {
            Cat.BodyOutline=!q.Has(Tick.HideOutline);
            if(role.Figure)
            {
                for(int n=0;n<(role.Group?5:1);n++)
                {
                    int index=Outfits.Figure+(role.Group?25+n:role.Id);
                    figures[index]=NativeLook.Read(q,index,n);
                }
                Art.StylePreview=figures;
            }
#if PAW_CARD_LAB
            // A paused native preview can repaint a different look before
            // the next motion tick. Always resolve the live render request.
            if(model!=null){
                if(role.Kind==Partner.Cat){
                    var original=NativeLook.Read(q,role.Id);
                    dressed=stage&&!q.Has(Tick.LocalDesktop)?original:CardCloset.Display(role.Id,original);
                    model.Preview=dressed;
                }else model.Preview=null;
            }
#else
            if(model!=null)model.Preview=role.Kind==Partner.Cat?NativeLook.Read(q,role.Id):null;
#endif
            if (role.Kind==0)
            {
                float u=(float)Zoom;
                double x=kitten.x, y=kitten.y;
                if (stage)
                {
                    var pos=StageFoot();
                    x=pos.X;y=pos.Y;
                }
                surface.TranslateTransform((float)x,(float)y);
                surface.ScaleTransform(u,u);
#if PAW_CARD_LAB
                DrawCompanion(surface,q,x,y,u,ref result.Front);
#else
                model.Draw(surface, role.Id, kitten.pose, time);
#endif
            }
            else if (split)
            {
                // The same paint order as Companions.Draw: rear kitten, then
                // Bubu. Avoid allocating the (often empty) area between them.
                Vec pos=cast.Duet.CatFoot;
                float u=(float)cast.Unit;
                var box=RoundedBox(pos.X-116*u,pos.Y-165*u,pos.X+116*u,pos.Y+68*u,scale);
                var rear=back.Begin(box,scale,out result.Back);
                int saved=rear.Save();
                try
                {
                    rear.TranslateTransform((float)pos.X,(float)pos.Y);
                    rear.ScaleTransform(u,u);
                    model.Draw(rear,6,cast.Duet.Cat.pose,cast.Actors.Time);
                }
                finally { rear.Restore(saved); }
                PenKit.Quality(surface);
                Art.DrawScene(surface,cast.Actors);
            }
            else cast.Draw(surface,model);
        }
        finally
        {
            Art.StylePreview=oldStyles;
            Cat.BodyOutline=oldOutline;
            surface.Restore(state);
#if PAW_PORTABLE
            // Projected pieces own their pixels. Do not keep the verified
            // compressed archive between frames, even for a group of five.
            if(role.Kind!=Partner.Cat)Wardrobe.FinishLoading();
#endif
        }
#if PAW_CARD_LAB
        if(!split&&!DrawTrail(scale,ref result.Back))back.Dispose();
#else
        if (!split) back.Dispose();
#endif
        bool cat = role.Kind==0;
        if (!stage)
        {
            guide.Mark(surface,0,0);
            result.Alpha=guide.Alpha/255.0;
        }
        bool sleep = cat ? kitten.state=="sleep" : cast.Actors.Sleeping && !role.Duo;
        bool calm = cat ? kitten.state is "sit" or "idle" or "lieDown" : cast.Calm;
        audio.Take(ref result);
        result.Samples=probe.Gate.Count;
        result.SampleTenths=(int)Math.Round(Math.Min(9999,probe.Gate.LastMs)*10);
        result.SampleState=probe.Gate.Failed?2:probe.Gate.Cooling(time)?1:0;
        // Keep the fade smooth even when a pointer enters an editor during
        // a nap. Throttle the fully hidden state as we do for sleeping.
        result.Rest=result.Alpha==0?2:result.Alpha<1?0:sleep?2:calm?1:0;
        result.Holding=cat && kitten.ball?1:0;
        return result;
    }
}
