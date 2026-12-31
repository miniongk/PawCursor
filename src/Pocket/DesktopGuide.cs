using System;
using System.Drawing;

namespace Pocket
{
    // All desktop hosts steer the existing walkers and jumpers. Changing an
    // input mode must never respawn, blank, or fade a visible character.
    internal sealed class DesktopGuide
    {
        Vec previous, anchor, goal, pointer;
        RectangleF caret;
        bool started, above, smart, quiet, unavailable, protective, touching;
        double dt, scale, speed, settled, slow, pause, pressure, sinceMove, menuTime;
        double approach, contact, wheelPause;
        bool waitingForUp, playAllowed, yarnArmed, yarnDropPending;
        readonly MousePlay play=new MousePlay();
        readonly IdleTricks tricks=new IdleTricks();
        Vec downPoint,tapPoint;
        public int Distance { get; set; }
        SpaceMap pendingSpace;
        Vec sampledAt;
        double expires;
        public SpaceMap Nearby { private get; set; }
        public RectangleF Footprint { get; private set; }
#if PAW_CARD_LAB
        internal void ShiftFootprint(int dx,int dy)
        {
            var box=Footprint;
            box.Offset(dx,dy);
            Footprint=box;
        }
#endif
        readonly ClassicFollow follow=new ClassicFollow();
        bool classic;
        // Native desktop overlays supply pointer shape, visibility and drag context.
        public bool Directional { get; private set; }
        public bool KeepClear=true;
        public static DesktopGuide ForDesktop()
        {
            return new DesktopGuide{Directional=true,Policy=ClassicFollow.HideOnText};
        }
        int policy;
        public int Policy { get { return policy; } set { policy=ClassicFollow.Sanitize(value); } }
        public byte Alpha { get { return !classic?(byte)255:Directional?follow.Opacity:follow.Hidden?(byte)0:(byte)255; } }
        public void Mark(Graphics g,double left,double top)
        {
            if(classic)follow.Paint(g,left,top,scale);
        }
        public bool Audible { get; private set; }

        static double Fit(double v, double lo, double hi)
        {
            return lo>hi ? (lo+hi)*.5 : MathEx.Clamp(v,lo,hi);
        }

        void Begin(Partner role, RectangleF work, double dpi, ref FrameInput f)
        {
            scale=Math.Max(.25,dpi);
            dt=MathEx.Clamp(f.dt,.001,.1);
            unavailable=f.noPointer;
            pointer=unavailable && started && !f.reset ? previous : new Vec(f.x,f.y);
            tapPoint=pointer;
            caret=f.caret;
            bool next=role.Spot==Partner.Classic;
            if(next!=classic){classic=next;f.reset=true;}
            if(!started || f.reset)
            {
                started=f.reset=true;
                previous=anchor=pointer;
                waitingForUp=yarnArmed=yarnDropPending=false;wheelPause=0;
                above=true;
                pause=pressure=slow=settled=sinceMove=menuTime=approach=contact=0;
            }
            Vec movement=pointer-previous;
            speed=movement.Length/(dt*scale);
            previous=pointer;
            sinceMove+=dt;
            settled=speed<5 ? settled+dt : 0;
            if(classic)
            {
                smart=playAllowed=touching=false;
                quiet=true;
                if(Directional)
                {
                    follow.Track(ref f,pointer,scale,policy,KeepClear,movement.Y<0);
                    // When leaving a precision area, appear already headed in
                    // the direction of travel. No sweep through the pointer.
                    if(f.reset)
                    {
                        double pixels=movement.Length/scale;
                        f.face=pixels>1 && pixels<135?
                            Math.Atan2(movement.X,movement.Y/Axes.Below):-Math.PI/4;
                    }
                }
                else follow.Begin(ref f,pointer,work,scale,policy);
                protective=follow.Protected;
                Audible=!protective && !f.reduced;
                if(role.Kind==Partner.Cat && f.press>2)f.press=3;
                return;
            }
            smart=!role.Fixed && (role.Spot==Partner.Smart || f.reduced);
            quiet=smart || role.Fixed;
            // Holding the follow target still is independent of performing a
            // gesture. In particular a right click opens a menu, and a roll
            // starts a scroll pause. Neither should cancel the action or sound.
            bool selecting=f.dragging || f.grab || f.precision;
            bool disabled=role.Fixed || f.reduced || unavailable;
            // Only a clean press can start a yarn drag. Crossing a gap while
            // selecting text must never turn the selection into play.
            if(!smart || disabled || f.reset || role.Kind!=Partner.Cat || !f.leftHeld ||
                !f.canGrab || f.precision || f.textPointer || f.shapeUnavailable ||
                f.obscured || f.busy || f.menu || (f.press&6)!=0)
                yarnArmed=false;
            else if((f.press&1)!=0 && menuTime<=0)yarnArmed=true;
            pause=Math.Max(0,pause-dt);
            menuTime=Math.Max(0,menuTime-dt);
            wheelPause=Math.Max(0,wheelPause-dt);
            if(f.menu || (f.press&2)!=0)menuTime=f.menu?.35:1.8;
            if(selecting)pause=.42;
            if(f.scroll!=0)pause=Math.Max(pause,.32);
            protective=unavailable || (quiet && (pause>0 || menuTime>0 || f.leftHeld));
            playAllowed=!f.reset && !disabled && !selecting && !f.menu && menuTime<=0 &&
                pause<=0 && !f.leftHeld && !f.busy && f.press==0 && f.scroll==0 && f.volume==0;
            bool canTouch=!protective && !f.reduced && !f.reset && f.press==0 && f.scroll==0;
            slow=canTouch && speed<460 ? slow+dt : 0;
            touching=slow>.095 && settled<.15;
            if(!canTouch || speed>550)approach=contact=0;
            else
            {
                approach=Math.Max(0,approach-dt);
                contact=Math.Max(0,contact-dt);
            }

            if(disabled || (smart && selecting))
            {
                waitingForUp=false;
                f.press=f.scroll=f.volume=0;
                f.grab=yarnArmed && f.dragging && f.grab;
            }
            else if(smart)
            {
                // A down/up pair shorter than one frame is still a click.
                // A held left button is undecided until it moves or lifts.
                if(waitingForUp && (pointer-downPoint).Length>8*scale)waitingForUp=false;
                if(f.menu)
                {
                    waitingForUp=false;
                    f.press&=2;
                    f.scroll=0;
                }
                if((f.press&1)!=0 && f.leftHeld)
                {
                    waitingForUp=true;downPoint=pointer;f.press&=~1;
                }
                if(waitingForUp && (!f.leftHeld || (f.press&6)!=0))
                {
                    waitingForUp=false;f.press|=1;tapPoint=downPoint;
                }
                // A continuous wheel stream earns one roll, then the
                // companion watches until scrolling stops. Clicks take priority.
                if(f.scroll!=0)
                {
                    waitingForUp=false;
                    if(wheelPause>0 || f.press!=0 || f.leftHeld)f.scroll=0;
                    wheelPause=.40;
                }
                f.smartGestures=!protective && f.press==0;
            }
            if(role.Kind==Partner.Cat && f.press>2)f.press=3;
            Audible=!unavailable && !f.reduced && !(quiet && selecting);
        }

        // Reserve a short approach to a resting companion. Someone trying to
        // scratch its head must be able to reach it before it walks away.
        bool Stroke(Vec foot, double unit, bool resting)
        {
            if(!resting && contact<=0)return false;
            Vec delta=pointer-(foot-new Vec(0,44*unit));
            // Don't step away during the few frames needed to distinguish
            // the start of a slow circle from a stroke across the forehead.
            if(!touching)
            {
                if(slow>0 && slow<=.095 && delta.Length<80*unit)approach=.14;
                return false;
            }
            if(delta.Length<136*unit+34*scale && speed>2)approach=.26;
            if(Math.Abs(delta.X)>53*unit || Math.Abs(delta.Y)>58*unit)return false;
            contact=.44;
            return true;
        }

        bool CoversCaret(double left,double top,double right,double bottom)
        {
            return caret.Height>0 && right>caret.Left-212*scale && left<caret.Right+156*scale &&
                   bottom>caret.Top-22*scale && top<caret.Bottom+84*scale;
        }

        bool Blocked(Vec foot,double halfWidth,double height,double bottom)
        {
            if(CoversCaret(foot.X-halfWidth,foot.Y-height,foot.X+halfWidth,foot.Y+bottom))return true;
            if(unavailable)return false;
            double x=(Math.Abs(foot.X-pointer.X)-halfWidth)/scale;
            double y=(Math.Max(foot.Y-pointer.Y-height,pointer.Y-foot.Y-bottom))/scale;
            return (x<180 && y<16) || (x<22 && y<19) ||
                (menuTime>0 && x<235 && foot.Y+bottom>pointer.Y && foot.Y-height<pointer.Y+214*scale);
        }

        Vec Destination(Partner role, RectangleF work, double unit, bool reset, bool reduced, bool chase=false)
        {
            if(Nearby!=null)
            {
                pendingSpace=Nearby;
                Nearby=null;
                sampledAt=pointer;
                expires=.55;
            }
            expires-=dt;
            if(reset || protective || reduced || expires<=0 ||
                (pendingSpace!=null && (sampledAt-pointer).Length>10*scale))pendingSpace=null;
            double drift=(pointer-anchor).Length/scale;
            // A final short diagonal can put a formerly safe landing right
            // under the pointer. Refresh that goal before takeoff, even if the
            // last few pixels are inside the normal follow dead zone.
            bool finish=chase && !protective && speed<145 && drift>2.5;
            bool yieldSpace=pressure>.14 && sinceMove>.36;
            bool fresh=pendingSpace!=null;
            if(!reset)
            {
                if(approach>0 || contact>0)return goal;
                if(!yieldSpace && !fresh && !finish)
                {
                    if(protective || sinceMove<.09)return goal;
                    if(reduced && (settled<.30 || drift<320))return goal;
                    double threshold=Distance==0?70:Distance==1?96:128;
                    if(drift<threshold || (drift<threshold*1.95 && settled<.105))return goal;
                }
            }

            var places=new RestingPlace(role,work,pointer,goal,!reset,scale,unit,Distance,
                above,menuTime>0,caret,pendingSpace);
            pendingSpace=null;
            Vec next=places.Find();
            if(!reset && (next-goal).Length<((yieldSpace || finish) ? .5 : 17)*scale)
            {
                pressure=0;
                anchor=pointer;
                return goal;
            }
            above=places.Body(next).Bottom<=pointer.Y;
            anchor=pointer;
            pressure=sinceMove=0;
            return goal=next;
        }

        static RectangleF Box(Vec foot,double half,double h,double down)
        {
            return new RectangleF((float)(foot.X-half),(float)(foot.Y-h),(float)(2*half),(float)(h+down));
        }

        void End(bool blocked)
        {
            pressure=smart && blocked && approach<=0 && contact<=0 ? pressure+dt : 0;
        }

        public void Cat(Kitten kitten,Partner role,RectangleF work,float dpi,FrameInput f)
        {
            f.animal=role.Id;
            f.suppressIdle=f.BusyForIdle;
            Begin(role,work,dpi,ref f);
            double u=f.unit;
            Vec oldFoot=new Vec(work.Left+kitten.x,work.Top+kitten.y);
            bool fall=play.Push(pointer,oldFoot,u,scale,f.time,playAllowed && f.press==0 &&
                kitten.CanWatchMouse);
            bool circle=play.Watching || fall;
            f.fastPull=play.Flick && !circle;
            bool resting=kitten.state=="sit" || kitten.state=="idle" || kitten.state=="pet" ||
                kitten.state=="sleep" || kitten.state=="lieDown";
            bool pet=!circle && Stroke(oldFoot,u,resting);
            Vec target=pointer;
            if(role.Fixed)
            {
                Vec pos=role.Station(work);
                double cx=Fit(pos.X,work.Left+93*u,work.Right-93*u);
                double cy=Fit(pos.Y+42*u,work.Top+112*u,work.Bottom-27*u);
                V face=Pursuit.Forward(-Math.PI/4)*Pursuit.Radius;
                target=new Vec(cx+face.x*u,cy+face.z*u*Axes.Below);
            }
            else if(smart && !circle)
            {
                if(f.grab)
                {
                    // Begin already ruled out text, menus and unavailable pointers.
                    // Steer the normal pursuit with the live tip, not the parked goal.
                    yarnDropPending=true;
                    pendingSpace=Nearby=null;
                    goal=anchor=pointer;
                    pressure=sinceMove=0;
                }
                else
                {
                    // Recompute a safe spot at the drop, even for a short drag.
                    // Reset placement only: the kitten still walks there.
                    bool drop=yarnDropPending && !f.leftHeld && !unavailable && !f.reduced;
                    if(drop)yarnDropPending=false;
                    target=Destination(role,work,u,f.reset || drop,f.reduced,f.fastPull);
                }
            }
            f.guided=quiet;
            f.anchored=role.Fixed || classic;
            if(classic)
            {
                double reach=Pursuit.Radius;
#if PAW_ANIMALS
                Creature animal=AnimalBook.Get(role.Id);
                if(animal!=null && AnimalMotion.UsesOwnStrike(animal))reach=AnimalMotion.Reach(animal);
#endif
                f.fastPull=false;
                if(Directional && !f.reduced)
                {
                    f.tether=true;
                    f.reach=reach;
                    f.anchored=false;
                    target=follow.Anchor;
                    f.directHit=follow.Near;
                }
                else
                {
                    Vec at=follow.Foot(u,reach,work);
                    f.classic=true;
                    f.lockX=at.X-work.Left;
                    f.lockY=at.Y-work.Top;
                    f.face=-follow.Side*Math.PI/4;
                    // Don't reach across a whole window while yielding or at a
                    // clamped screen edge. The click mark still uses the real tip.
                    f.directHit=follow.Near && Math.Abs(pointer.Y-at.Y-reach*u*Axes.Below*Math.Sqrt(.5))<5*u;
                    target=at+new Vec(-follow.Side*reach*u*Math.Sqrt(.5),reach*u*Axes.Below*Math.Sqrt(.5));
                    if(f.directHit)target=pointer;
                }
            }
            f.allowPet=pet;
            f.pointerSpeed=speed*scale/u;
            f.gazeX=pointer.X-work.Left;
            f.gazeY=pointer.Y-work.Top;
            f.width=work.Width;f.height=work.Height;
            f.x=target.X-work.Left;f.y=target.Y-work.Top;
            // The space chosen for an idle cat is not a pointer coordinate.
            // Take this sample only after drag/selection filtering. A small
            // motion between button down and release doesn't change the tap.
            if(f.press!=0 && !f.reduced && !f.menu && !f.dragging && !f.noPointer &&
                ((!classic && !role.Fixed && !f.precision && !f.textPointer && !f.busy && !f.obscured) ||
                 (f.tether && f.directHit && KeepClear)))
                f.tapPoint=new V(tapPoint.X-work.Left,0,tapPoint.Y-work.Top);
            if(circle)kitten.WatchMouse(ref f,fall,play.Clockwise);
            f.suppressIdle|=protective || circle || pet || speed>=5;
            kitten.Step(f);
            Vec foot=new Vec(work.Left+kitten.x,work.Top+kitten.y);
            if(f.tether)
            {
                foot=follow.Display(foot,follow.Anchor,work,u,dt,f.reset,KeepClear,
                    kitten.ball,kitten.state=="spinFall",kitten.ContactWeight,
                    f.toy==CursorToys.Default && !f.textPointer?19*scale:0,kitten.SteppingToTap);
                kitten.x=foot.X-work.Left;
                kitten.y=foot.Y-work.Top;
            }
            double rise=Math.Max(0,kitten.pose.offset.y)*u;
            Footprint=Box(foot,76*u,98*u+rise,15*u);
            End(!circle && Blocked(foot,70*u,98*u+rise,12*u));
        }

        public void Cast(Companions cast,Partner role,RectangleF work,float dpi,FrameInput f)
        {
            // Begin may consume a click for a protected area or a fixed companion.
            bool busy=f.BusyForIdle;
            f.unit=dpi*role.DollScale;
            Begin(role,work,dpi,ref f);
            if(f.reset)cast.Start(role,work,dpi,pointer,false);
            double u=cast.Unit;
            Scene actors=cast.Actors;
            actors.TravelLimit(smart?(f.reduced?875:1290)*scale:0);
            bool circle=cast.WatchCat(play,pointer,scale,f.time,playAllowed && f.press==0);
            bool pet=false;
            if(touching && !circle)
                for(int i=0;i<actors.Count;i++)pet|=Stroke(actors.Actor(i).Foot,u,actors.Still);
            Vec target=smart && !circle?Destination(role,work,u,f.reset,f.reduced):pointer;
            if(smart && f.reset)
            {
                if(role.Duo)cast.Duet.Pin(target);
                else actors.Pin(target-new Vec(0,(Wardrobe.Height(role.ArtId)*.5)*u));
            }
            if(f.press!=0 || f.scroll!=0)cast.React(f.press,f.scroll,pointer);
            if(classic)
                cast.Advance(dt,pointer,Directional && !f.reduced?follow.TrackFigure(role,work,u,dt,f.reset):
                    follow.FigureCenter(role,u),false,false,!protective && !f.reduced,true);
            else cast.Advance(dt,pointer,target,smart || !protective,smart,!circle && !protective && (!quiet || pet));
            tricks.Step(cast,dt,f.reset,!busy && !circle && !protective && !pet && speed<5);
            Footprint=role.Duo ? Box(cast.Duet.CatFoot,77*u,102*u,15*u) : RectangleF.Empty;
            bool risk=role.Duo && Blocked(cast.Duet.CatFoot,73*u,100*u,12*u);
            for(int i=0;i<actors.Count;i++)
            {
                Frame frame=actors.Actor(i).Read();
                int id=actors.Model(i);
                double h=Wardrobe.Height(id)*frame.ScaleY;
                double w=Wardrobe.Width(id)*frame.ScaleX*.5;
                var box=Box(frame.Foot,(w+6)*u,(h+frame.Height+6)*u,8*u);
                Footprint=Footprint.IsEmpty?box:RectangleF.Union(Footprint,box);
                risk|=Blocked(frame.Foot,(w+8)*u,(h+frame.Height+8)*u,8*u);
            }
            End(!circle && risk);
        }
    }
}
