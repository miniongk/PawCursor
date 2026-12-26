using System;
using System.Drawing;
using Pocket;

internal static class Physics
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    static readonly RectangleF area = new RectangleF(-1920, -50, 1920, 1080);
    static void Travel(int hz,double size)
    {
        double dt = 1.0/hz;
        var hero = new Jumper(0);
        hero.Unit = size;
        Vec pointer = new Vec(1260,380);
        hero.Reset(new Vec(46,147)*size);
        int quiet = 0, moving = 0;
        for(int step=0; step<hz*5; step++)
        {
            double t = step*dt;
            double x = t<.63?1570 : t<1.45?54 : t<1.71?65 : 1365;
            Vec aim = new Vec(x*size,(t<.4 ? 770 : 365)*size);
            Vec before = hero.Foot;
            bool flying = hero.Airborne;
            hero.Update(dt,aim,pointer);
            Frame f=hero.Read();
            double speed=(hero.Foot-before).Length / (size*dt);
            if(!flying && !hero.Airborne && (hero.Foot-before).Length>1e-7)
                throw new Exception("Ground slip at "+hz+"Hz, frame "+step);
            if(!hero.Airborne) Check(f.Height < 1e-6,"Air gap at contact");
            Check(f.Height>=0 && f.Height<=58.0001,"Height");
            Check(f.ScaleX > .71 && f.ScaleX < 1.45 && f.ScaleY > .51 && f.ScaleY < 1.31,"Squash");
            Check(speed < 4000,"Speed jump "+speed+" at "+hz+"Hz");
            if(speed > 1e-5) moving++;
            if(step > 4*hz)
            {
                Check((hero.Foot-aim).Length/size < .01,"Did not reach final mark at "+hz);
                if(speed <= 1e-5) quiet++;
            }
        }
        Check(quiet >= hz-2 && moving>hz && hero.Landings>3,"No complete travel or arrest");
    }
    static void Gestures(int hz)
    {
        Jumper hero=new Jumper(0);
        Vec at = new Vec(580,370);
        double dt = 1.0/hz;
        foreach(Cue cue in new Cue[]{Cue.Love,Cue.Pop,Cue.Tumble,Cue.Cheer,Cue.Wave,Cue.Nap})
        {
            hero.Reset(at);
            hero.Trigger(cue,-1,0);
            double height=0, turn=0, smile=0, sleep=0, angle=0;
            double landing=0, stretch=0, cheer=0, left=0, right=0, tuck=0;
            bool sparks=false, hearts=false, stars=false;
            for(int i=0; i<hz*2; i++)
            {
                hero.Update(dt,at,at);
                var f=hero.Read();
                Check((f.Foot-at).Length<1e-6, "Unrequested translation during "+cue);
                height=Math.Max(height,f.Height);
                smile=Math.Max(smile,f.Smile);
                turn=Math.Max(turn,Math.Abs(f.Spin));
                angle=Math.Max(angle,Math.Abs(f.Tilt));
                sleep=Math.Max(sleep,f.Drowse);
                if (hero.Landings>0)
                {
                    landing=Math.Max(landing,f.Landing);
                    stretch=Math.Max(stretch,f.ScaleY);
                }
                cheer=Math.Max(cheer,f.Cheer);
                left=Math.Min(left,f.Sway);
                right=Math.Max(right,f.Sway);
                tuck=Math.Max(tuck,f.Tuck);
                if(f.Sparks>=0 && f.Sparks<1) sparks=true;
                if(f.Hearts>=0 && f.Hearts<1) hearts=true;
                if(f.Crown>=0 && f.Crown<1) stars=true;
                Check(Math.Abs(f.Bend)<37 && Math.Abs(f.Yaw)<=50 && Math.Abs(f.Pitch)<=13,"Joint limit");
            }
            Check(cue==Cue.Love ? smile>.6 && angle>5 : cue==Cue.Nap ? sleep>.98 : height>25,"Missing pose "+cue);
            Check((cue == Cue.Tumble) == (turn>300),"Unexpected spin in "+cue);
            Check(hero.Landings == (cue==Cue.Love || cue==Cue.Nap ? 0 : 1),"Interrupted landing "+cue);
            if(hero.Landings>0) Check(landing>.35 && stretch>1.01,"No compression or recovery "+cue);
            Check((cue==Cue.Cheer || cue==Cue.Pop)==sparks && (cue==Cue.Love)==hearts &&
                (cue==Cue.Wave || cue==Cue.Tumble)==stars,"Wrong effect "+cue);
            Check((cue==Cue.Tumble)==(tuck>.95),"Missing tuck "+cue);
            if(cue==Cue.Cheer) Check(cheer>.96 && left<-.73 && right>.73,"Cheer lacked alternating accents");
            Check(hero.Read().Height==0,"Cue did not land");
            if(cue == Cue.Nap)
            {
                hero.Stimulate();
                double lift=0;
                for(int i=0;i<hz/2;i++)
                {
                    hero.Update(dt,at,at);
                    lift=Math.Max(lift,hero.Read().Wake);
                }
                Check(hero.Sleep<.02 && lift>.93,"Did not wake up");
            }
        }
        hero.Reset(at);
        for (int i=0;i<19*hz;i++) hero.Update(dt,at,at);
        Check(hero.Sleep>.99 && hero.Read().Lid>.99,"Idle sleep");
        for(int i=0;i<4*hz;i++)
        {
            if(i<hz) hero.Trigger((Cue)(1+i%4), i%2==0 ? 1 : -1,0);
            hero.Update(dt,at+new Vec(112,47),at);
        }
        Check(hero.Quiet && hero.Sleep<1e-3 && hero.Landings>0,"Input burst did not settle");
    }
    static void Braking(int hz)
    {
        double dt=1.0/hz;
        var hero=new Jumper(0);
        Vec from=new Vec(250,400), far=new Vec(1900,400);
        hero.Reset(from);
        for(int i=0;i<1.24*hz;i++) hero.Update(dt,far,far);
        Check((hero.Foot-far).Length<.01,"Distant pursuit too slow");
        for(int pass=0;pass<10;pass++)
        {
            hero.Reset(from);
            for(int i=0;i<(.08+.03*pass)*hz;i++) hero.Update(dt,far,far);
            double x=hero.Foot.X;
            for(int i=0;i<1.2*hz;i++)
            {
                double previous=hero.Foot.X;
                hero.Update(dt,from,from);
                Check(hero.Foot.X-x<83,"Braking distance at "+hz+" Hz");
                if(i*dt>.11) Check(hero.Foot.X<previous+1e-6,"Continued away from reversed pointer");
                Check(hero.Foot.X>=from.X-1e-6,"Crossed the stop");
            }
            Check((hero.Foot-from).Length<1.61,"Reversal did not finish");
        }
    }
    static void View(int hz)
    {
        double dt=1.0/hz;
        var hero=new Jumper(0);
        Vec foot=new Vec(180,440), eye=foot-new Vec(0,32);
        hero.Reset(foot);
        Check(hero.Read().Yaw==0 && hero.Read().Pitch==0,"Non-neutral starting pose");
        foreach(Vec offset in new[]{new Vec(66,0),new Vec(-750,0),new Vec(0,700),new Vec(0,-700)})
        {
            for(int i=0;i<hz;i++)
            {
                hero.Update(dt,foot,eye+offset);
                Frame f=hero.Read();
                if(i==0 && offset.X==66) Check(f.LookX>f.Yaw/27,"Eyes did not lead the head");
                Check(Math.Abs(f.Yaw)<=50 && Math.Abs(f.Pitch)<=13,"View out of range");
            }
            Frame settled=hero.Read();
            if(offset.X==66) Check(Math.Abs(settled.Yaw-27)<1,"Near gaze direction");
            if(offset.X<0) Check(settled.Yaw < -48 && settled.LookX<-.98,"Far gaze direction");
            if(offset.Y!=0) Check(Math.Sign(offset.Y)*settled.Pitch>12,"Vertical gaze direction");
        }
        hero.Reset(foot);
        double blink=0;
        for(int i=0;i<3*hz;i++)
        {
            hero.Update(dt,foot,eye);
            blink=Math.Max(blink,hero.Read().Lid);
        }
        Check(blink>.73 && hero.Read().Lid<.01,"Blink did not close and reopen");
    }

    static void Interruptions()
    {
        Vec at=new Vec(380,460);
        var hero=new Jumper(0);
        hero.Reset(at);
        Frame last=hero.Read();
        Cue[] sequence={ Cue.Love,Cue.Pop,Cue.Cheer,Cue.Wave,Cue.Tumble,Cue.Nap };
        const int hz=240;
        for(int step=0;step<6*hz;step++)
        {
            if(step%93==0) hero.Trigger(sequence[(step/93)%sequence.Length],1,0);
            hero.Update(1.0/hz,at,at+new Vec(step%144<72 ? -840 : 840,-32));
            Frame f=hero.Read();
            Check(Math.Abs(f.Yaw-last.Yaw)<4 && Math.Abs(f.ScaleY-last.ScaleY)<.055,"Interrupted turn or squash snapped");
            Check(Math.Abs(f.Lid-last.Lid)<.17 && Math.Abs(f.Smile-last.Smile)<.12 &&
                Math.Abs(f.Beat-last.Beat)<.12 && Math.Abs(f.Sway-last.Sway)<.12,"Interrupted expression snapped");
            last=f;
        }
    }

    static void PinAndPet(int id,bool stage)
    {
        var scene=new Scene();
        bool group=id==Wardrobe.Group;
        RectangleF viewport=stage ? (group ? new RectangleF(28,106,330,264) : new RectangleF(28,80,330,298)) : area;
        Vec center=new Vec(viewport.Left+viewport.Width*.5,viewport.Top+viewport.Height*.5);
        scene.Start(id,stage ? (group?1.05:1.76) : 1.25,viewport,center,stage);
        if(!stage) scene.Pin(center);
        double unit=scene.Unit;
        Vec[] at=new Vec[scene.Count];
        double top=Double.MaxValue, bottom=Double.MinValue;
        for(int i=0;i<at.Length;i++)
        {
            at[i]=scene.Actor(i).Foot;
            top=Math.Min(top,at[i].Y-unit*Wardrobe.Height(scene.Model(i)));
            bottom=Math.Max(bottom,at[i].Y);
        }
        if(!stage) Check(Math.Abs((top+bottom)*.5-center.Y)<.001 && Math.Abs(at[at.Length/2].X-center.X)<.001,
            "Pin must use the visible centre");
        int events=0, loves=0;
        scene.Performed+=delegate(Cue cue){ events++; if(cue==Cue.Love) loves++; };
        scene.Act(Cue.None,1);
        scene.Act(Cue.Tumble,1);
        for(int step=0;step<120;step++)
        {
            if(!stage) scene.Pin(center);
            scene.Step(1.0/60,center+new Vec(300,150),stage);
            for(int i=0;i<at.Length;i++)
            {
                Frame f=scene.Actor(i).Read();
                Check((f.Foot-at[i]).Length<1e-7,"Pinned motion translated");
                Check(f.Foot.Y-(f.Height+Wardrobe.Height(scene.Model(i))*f.ScaleY)*unit>viewport.Top,
                    "Tumble exceeded preview height");
            }
        }
        Check(events==1 && scene.Actor(0).Landings==1 && Math.Abs(scene.Actor(0).Clock-2)<1e-6,
            "Pin restarted a cue or clock");
        Vec pet=at[0]-new Vec(0,Wardrobe.Height(scene.Model(0))*.48*unit);
        for(int step=0;step<28;step++)
            scene.Step(1.0/60,pet+new Vec(Math.Sin(step*.34)*21*unit,0),false);
        Check(events==2 && loves==1,"Stroking must trigger Love exactly once");
        scene.Act(Cue.Nap,1);
        for(int step=0;step<150;step++) scene.Step(1.0/60,pet,false);
        Check(scene.Sleeping && scene.Actor(0).Read().Pitch>9,"Cast did not nod off");
        scene.Wake();
        for(int step=0;step<40;step++) scene.Step(1.0/60,pet,false);
        Check(!scene.Sleeping && scene.Actor(0).Sleep<.01,"Wake did not clear nap");
        if(stage)
        {
            scene.SetTarget(center);
            for(int i=0;i<60;i++) scene.Step(1.0/60,pet,false);
            scene.ResetStage();
            for(int i=0;i<60;i++) scene.Step(1.0/60,pet,false);
            Check((scene.Actor(0).Foot-at[0]).Length<1.61*unit,"ResetStage did not return");
        }
        else
        {
            Vec destination=center+new Vec(580,160);
            scene.Step(1.0/60,destination,false);
            for(int i=0;i<120;i++) scene.Step(1.0/60,destination,true);
            Check((scene.Actor(at.Length/2).Foot-destination).Length/unit<150,"Follow after pin");
        }
    }
    static void Ceiling(bool group)
    {
        var scene=new Scene();
        Vec from=new Vec(-1560,520), far=new Vec(-200,520);
        scene.Start(group?Wardrobe.Group:0,1,area,from,false);
        scene.SetTarget(far);
        for(int i=0;i<27;i++) scene.Step(1.0/120,from,false);
        double high=scene.Actor(0).Read().Height;
        scene.SetTarget(new Vec(-870,area.Top));
        scene.Step(1.0/120,from,false);
        Check(high>30 && Math.Abs(high-scene.Actor(0).Read().Height)<3,"Sudden height change on remote edge input");
        for(int i=0;i<360;i++)
        {
            if(i==210) scene.Act(Cue.Tumble,1);
            scene.Step(1.0/120,from,false);
            for(int k=0;k<scene.Count;k++)
            {
                Frame f=scene.Actor(k).Read();
                Check((f.Foot.Y-area.Top)/scene.Unit-f.Height-Wardrobe.Height(scene.Model(k))*f.ScaleY>0,
                    "Edge jump reached past ceiling");
            }
        }
    }

    static void FaceLimits(Frame f)
    {
        Check(f.Awe>=0 && f.Awe<=1 && f.Grin>=0 && f.Grin<=1 && f.Awe*f.Grin==0,"Mixed expression prints");
        if(f.Lid>=.67 || f.Drowse>=.4) Check(f.Awe+f.Grin==0,"A special print remained behind closed eyes");
    }
    static void Expressions()
    {
        var scene=new Scene();
        var viewport=new RectangleF(28,80,330,298);
        var pointer=new Vec(193,260);
        const double dt=1.0/60;
        int events=0;
        scene.Performed+=delegate(Cue cue){ events++; };
        for(int id=0;id<=Wardrobe.Group;id++)
        {
            scene.Start(id,1.4,viewport,pointer,true);
            int before=events;
            foreach(int choice in new[]{2,3,3,2})
            {
                scene.TryExpression(choice);
                Frame previous=scene.Actor(0).Read();
                for(int tick=0;tick<18;tick++)
                {
                    scene.Step(dt,pointer,false);
                    Frame f=scene.Actor(0).Read();
                    FaceLimits(f);
                    Check(Math.Abs(f.Awe-previous.Awe)+Math.Abs(f.Grin-previous.Grin)<.31,"Abrupt expression switch");
                    Check(f.Height==0 && scene.Actor(0).Playing==Cue.None,"Standalone expression caused motion");
                    previous=f;
                }
                Check(id==0 ? (choice==2?previous.Awe:previous.Grin)>.8 : previous.Awe+previous.Grin==0,
                    "Expression preview did not respect selection "+id);
            }
            Check(events==before && scene.Selection==id && scene.Actor(0).Landings==0,"Preview changed model or fired a gesture");
            for(int tick=0;tick<120;tick++) scene.Step(dt,pointer,false);
            Check(scene.Actor(0).Read().Awe+scene.Actor(0).Read().Grin==0,"Preview failed to return to neutral");
            foreach(Cue cue in new[]{ Cue.Pop,Cue.Cheer,Cue.Love,Cue.Tumble,Cue.Wave,Cue.Nap })
            {
                scene.Act(cue,1);
                bool awe=false,grin=false;
                int landings=scene.Actor(0).Landings;
                for(int tick=0;tick<120;tick++)
                {
                    scene.Step(dt,pointer,false);
                    for(int k=0;k<scene.Count;k++)
                    {
                        Jumper actor=scene.Actor(k);
                        Frame f=actor.Read();
                        FaceLimits(f);
                        if(id!=0 || cue!=Cue.Cheer) Check(f.Awe==0,"Unexpected cheer expression");
                        if(id!=0 || cue!=Cue.Pop || actor.Landings==landings) Check(f.Grin==0,"Premature or foreign grin");
                        if(f.Awe>.9 && f.Flying) awe=true;
                        if(f.Grin>.9 && !f.Flying) grin=true;
                    }
                }
                Check(awe==(id==0 && cue==Cue.Cheer) && grin==(id==0 && cue==Cue.Pop),"Automatic expression timing");
                Check(scene.Actor(0).Read().Awe+scene.Actor(0).Read().Grin==0,"Persistent gesture expression");
            }
            if(id!=0) continue;
            Check(scene.Sleeping,"Expected nap before expression preview");
            scene.TryExpression(2);
            for(int tick=0;tick<18;tick++)
            {
                scene.Step(dt,pointer,false);
                FaceLimits(scene.Actor(0).Read());
            }
            Check(!scene.Sleeping && scene.Actor(0).Read().Awe>.8,"Preview failed to wake and react");
            for(int tick=0;tick<80;tick++)
            {
                scene.TryExpression(2+(tick/3)%2);
                scene.Step(dt,pointer,false);
                FaceLimits(scene.Actor(0).Read());
            }
            scene.Act(Cue.Love,1);
            for(int tick=0;tick<120;tick++)
            {
                scene.Step(dt,pointer,false);
                Frame f=scene.Actor(0).Read();
                FaceLimits(f);
                if(tick>6) Check(f.Awe+f.Grin==0,"Expression persisted through Love");
            }
        }
        scene.Start(0,1,area,pointer,false);
        for(int tick=0;tick<360;tick++)
        {
            scene.Step(dt,new Vec(-960+800*Math.Sin(tick*.04),450),true);
            Frame f=scene.Actor(0).Read();
            Check(f.Awe+f.Grin==0,"A pursuit hop triggered an expression");
        }
        // Start before, during and after natural blinks, including the double
        // blink. A preview must not flash on and off as the eyes reopen.
        for(int offset=139;offset<620;offset+=3)
        {
            scene.Start(0,1.4,viewport,pointer,true);
            for(int i=0;i<offset;i++) scene.Step(dt,pointer,false);
            scene.TryExpression((offset&1)==0 ? 2 : 3);
            double prior=0;
            for(int tick=0;tick<36;tick++)
            {
                scene.Step(dt,pointer,false);
                Frame f=scene.Actor(0).Read();
                FaceLimits(f);
                Check(f.Awe+f.Grin>=prior-1e-6,"Expression flickered across a blink at "+offset);
                prior=f.Awe+f.Grin;
                if(tick==17) Check(prior>.8,"A blink blocked the expression preview");
            }
        }
        Console.WriteLine("PASS  classic expressions, samples at 0.30 s, touch-down grin, airborne cheer, replay, wake and model isolation");
    }

    static void AllCorners()
    {
        var scene=new Scene();
        for(int id=0;id<=Wardrobe.Group;id++)
        for(int corner=0;corner<4;corner++)
        {
            Vec pin=new Vec((corner&1)==0 ? area.Left : area.Right,(corner&2)==0 ? area.Top : area.Bottom);
            scene.Start(id,(corner&1)==0 ? .72 : 2,area,pin,false);
            scene.Pin(pin);
            foreach(Cue cue in new[]{Cue.Pop,Cue.Tumble,Cue.Cheer})
            {
                scene.Act(cue,(corner&1)==0 ? 1 : -1);
                for(int tick=0;tick<36;tick++)
                {
                    scene.Step(1.0/30,pin,false);
                    for(int k=0;k<scene.Count;k++)
                    {
                        Frame f=scene.Actor(k).Read();
                        double w=Wardrobe.Width(scene.Model(k)),h=Wardrobe.Height(scene.Model(k));
                        double side=Math.Min(f.Foot.X-area.Left,area.Right-f.Foot.X)/scene.Unit;
                        double top=(f.Foot.Y-area.Top)/scene.Unit-f.Height;
                        double bottom=(area.Bottom-f.Foot.Y)/scene.Unit;
                        Check(side>w*f.ScaleX*.5 && top>h*f.ScaleY && bottom>8,"Offscreen silhouette "+id);
                        if(f.Sparks>=0 && f.Sparks<1)
                            Check(side>Math.Min(46,.48*w)+32 && top>h+20,"No room for corner sparks "+id);
                    }
                }
            }
        }
    }
    static void Track(int hz,double size,bool group)
    {
        Scene scene = new Scene();
        Vec from=new Vec(-1880,300);
        scene.Start(group?Wardrobe.Group:0,size,area,from,false);
        double dt=1.0/hz;
        Vec end = new Vec();
        Vec[] points = { new Vec(-12, 42),new Vec(-1919,1029),new Vec(-0.25,1029),new Vec(-1220,514),new Vec(-1554,-42) };
        foreach(Vec aim in points)
        {
            for(int i=0;i<3.8*hz;i++)
            {
                double d=(i%3==0?.91:i%3==1?1.11:.98)*dt;
                scene.Step(d,aim,true);
                for(int k=0;k<scene.Count;k++)
                {
                    Frame f=scene.Actor(k).Read();
                    double u=scene.Unit;
                    Check(f.Foot.X-32*u>=area.Left-1 && f.Foot.X+32*u<=area.Right+1,"Off side");
                    Check(f.Foot.Y+4*u<=area.Bottom+1,"Off bottom");
                    Check(f.Foot.Y-(f.Height+Wardrobe.Height(scene.Model(k)))*u>=area.Top-3, "Off top");
                }
            }
            end = scene.Actor(scene.Count/2).Foot;
            Check((end-scene.Target).Length/scene.Unit<(group?8.2:1.7),"Overshot");
            Check((end-aim).Length/scene.Unit < (group?240:144),"Lost pointer");
            Check(scene.Still,"Cursor stationary but actors moving");
        }
        if(group)
        {
            scene.Act(Cue.Wave,1);
            double[] lifted = new double[5];
            for(int i=0;i<2*hz;i++)
            {
                scene.Step(dt,points[4],true);
                for(int j=0;j<5;j++) if(scene.Actor(j).Airborne && lifted[j]==0) lifted[j]=i*dt;
            }
            for(int j=1;j<5;j++) Check(lifted[j]>lifted[j-1],"Wave order");
        }
    }
    public static void Verify()
    {
        Interruptions();
        Expressions();
        AllCorners();
        foreach(bool group in new[]{false,true})
        {
            Ceiling(group);
            PinAndPet(group?Wardrobe.Group:0,false);
            PinAndPet(group?Wardrobe.Group:0,true);
        }
        foreach (int hz in new int[]{24,30,60,90,120,144})
        {
            Braking(hz);
            View(hz);
            Gestures(hz);
            foreach (double scale in new double[]{.72,1,1.25,1.5,2,3})
            {
                Travel(hz,scale);
                Track(hz,scale,false);
                Track(hz,scale,true);
            }
        }
        Console.WriteLine("PASS motion | 6 frame rates x 6 sizes | pursuit, braking, contact, corners, pin, pet, gaze, blink, cues and wake");
    }
}
