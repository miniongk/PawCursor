using System;
using Pocket;

// Replay the same ABI packets the AppKit and GTK hosts send. No screen
// capture, real pointer events, user settings or audio output are required.
internal static class CompanionChecks
{
    static void Require(bool test,string name)
    {
        if(!test)throw new InvalidOperationException("Companion: "+name);
    }
    static Tick Payload(int hz=60,int size=1,int kind=Partner.Cat,int spot=Partner.Smart) => new() {
        Width=1440,Height=860,Scale=2,Delta=1d/hz,Size=size,Spot=spot,
        X=712,Y=448,Kind=kind,Volume=35,PinX=374,PinY=581
    };
    static void Wait(Simulation sim,in Tick q,double duration)
    {
        for(int i=0;i<(int)Math.Round(duration/q.Delta);i++)sim.Advance(q);
    }
    static void Swats(int flag)
    {
        using var sim=new Simulation();
        var q=Payload();
        Wait(sim,q,2.5);
        q.Buttons=1;
        q.Flags=flag|Tick.Held;
        sim.Advance(q);
        q.Buttons=0;
        for(int i=0;i<10;i++) {
            if(flag==Tick.Drag)q.X+=22;
            sim.Advance(q);
            Require(sim.CatState!="pawLeft","tap fired before release");
        }
        q.Flags=flag&~Tick.Drag;
        Wait(sim,q,1.5);
        sim.Render(q);
        int sound=sim.LastEvents;
        Require(((sound&4)!=0)==(flag==0),$"left click/drag suppression {flag} {sound}");
        if(flag!=0)return;
        foreach(int mask in new[]{2,4}) {
            q.Buttons=mask;
            sim.Advance(q);
            q.Buttons=0;
            Wait(sim,q,1.8);
            sim.Render(q);
            Require((sim.LastEvents&(mask==2?8:16))!=0,"right/middle tap "+mask);
        }
    }
    static void SmartYarn(int guard,bool interrupt=false)
    {
        using var sim=new Simulation();
        var q=Payload();
        Wait(sim,q,2);
        q.Buttons=1;
        q.Flags=Tick.Held|Tick.YarnEnabled|(interrupt?0:guard);
        sim.Advance(q);
        q.Buttons=0;
        q.Flags=Tick.Held|Tick.YarnEnabled|Tick.Grab|Tick.Drag;
        if(interrupt) {
            for(int i=0;i<12;i++){q.X+=5;sim.Advance(q);}
            Require(sim.Render(q).Holding==1,"Smart yarn before interruption");
            q.Flags|=guard;
            sim.Advance(q);
            Require(sim.Render(q).Holding==0,"Smart yarn during interruption "+guard);
            q.Flags&=~guard; // Continuing the same drag must not re-arm play.
        }
        foreach(int step in new[]{5,-7}) {
            double start=sim.Foot.X;
            for(int i=0;i<60;i++){q.X+=step;sim.Advance(q);}
            Require(sim.Render(q).Holding==(guard==0?1:0),"Smart yarn guard "+guard);
            if(guard!=0)continue;
            int dir=Math.Sign(step);
            Require((sim.Foot.X-start)*dir>155,"Smart yarn stuck in place");
            Require(Math.Sin(sim.CatYaw)*dir>.65,"Smart yarn facing away");
        }
        q.Flags=0;
        sim.Advance(q);
        Require(sim.Render(q).Holding==0,"Smart yarn release");
    }
    static void Orbit(int hz,int size,int direction,bool pair,bool stage)
    {
        using var sim=new Simulation();
        var q=Payload(hz,size,pair?Partner.Pair:Partner.Cat);
        if(stage) {
            q.Flags=Tick.Stage|Tick.Inside;
            q.Width=direction>0?335:356;q.Height=direction>0?258:287;
            q.X=q.Width*.53;q.Y=q.Height*.67;
        }
        Wait(sim,q,3);
        var role=Partner.New(q.Kind,0);role.Size=size;
        double u=pair?role.DollScale:role.CatScale;
        if(stage)u=pair
            ? Math.Min(q.Width/427,size switch {0=>.615,1=>.751,_=>.846})
            : size switch {0=>1.16,1=>1.38,_=>1.56};
        var center=sim.CatFoot-new Vec(0,42*u);
        double start=Math.Atan2(q.Y-center.Y,q.X-center.X);
        int fell=-1;
        for(int i=0;i<=hz;i++) {
            double angle=start+direction*i*2*Math.PI/hz;
            q.X=Math.Round(center.X+Math.Cos(angle)*81*u);
            q.Y=Math.Round(center.Y+Math.Sin(angle)*65*u);
            sim.Advance(q);
            if(sim.CatState=="spinFall" && fell<0)fell=i;
        }
        string which=$"{hz}Hz size {size} dir {direction} pair {pair} stage {stage}";
        Require(fell>=hz*.67 && fell<=hz,$"orbit {which} frame {fell}");
        sim.Render(q);
        Require((sim.LastEvents&256)!=0,"fall cue "+which);
        double rotation=0;
        for(int i=0;i<hz;i++){
            double previous=sim.CatYaw;
            sim.Advance(q);
            rotation+=Ease.Delta(sim.CatYaw-previous);
        }
        Require(rotation*direction<-3,"wrong spin direction "+which);
        Wait(sim,q,3);
        Require(sim.CatState!="spinFall" && !sim.Crossing,"recovery "+which);
    }
    static void Flight(int hz,int size,int direction)
    {
        using var sim=new Simulation();
        var q=Payload(hz,size);
        q.X=direction>0?232:1192;
        q.Y=458;
        double first=q.X;
        Wait(sim,q,2.5);
        bool ran=false,clicked=false;
        double height=0;
        for(int i=0;i<4*hz;i++) {
            double v=Math.Min(1,i/(hz*.19));
            q.X=first+direction*877*v*v*(3-2*v);
            q.Y=458-116*v*v*(3-2*v);
            bool press=!clicked && sim.CatState=="pounce" && sim.Lift>22;
            if(press)clicked=true;
            q.Flags=press?Tick.Held:0;
            q.Buttons=press?1:0;
            sim.Advance(q);
            if(sim.CatState=="run" && height==0)ran=true;
            if(sim.CatState=="pounce")height=Math.Max(height,sim.Lift);
        }
        var frame=sim.Render(q);
        Require(ran && height>32 && clicked && sim.CatState!="pounce" && (sim.LastEvents&68)==68,
            $"run, jump, buffered swat and landing {hz}/{size}/{direction} lift {height} sounds {sim.LastEvents}");
        Require(frame.Alpha==1 && !sim.Footprint.Contains((float)q.X,(float)q.Y),"covered pointer");
    }
    static void PreviewFlick(int hz,int size,int sign,double idle)
    {
        using var sim=new Simulation();
        var q=Payload(hz,size);
        q.Flags=Tick.Stage|Tick.Inside;
        q.Width=335;q.Height=258;
        q.X=sign>0?14:321;q.Y=188;
        double first=q.X;
        Wait(sim,q,idle);
        double height=0;
        for(int i=0;i<hz*2;i++) {
            q.X=first+sign*307*Math.Min(1,i/(hz*.15));
            sim.Advance(q);
            if(sim.CatState=="pounce")height=Math.Max(height,sim.Lift);
        }
        Require(height>24,$"preview flick {hz}/{size}/{sign} idle {idle} reached {height}");
    }
    static void DistanceAndSound()
    {
        double lastGap=0;
        for(int distance=0;distance<3;distance++) {
            using var sim=new Simulation();
            var q=Payload();
            q.Flags=distance*Tick.DistanceBit;
            Wait(sim,q,2.6);
            double gap=q.Y-sim.Footprint.Bottom;
            Require(gap>lastGap+15 && sim.Render(q).Samples==0,"distance "+distance+" gap "+gap);
            lastGap=gap;
            q.Scroll=120;
            sim.Advance(q);
            q.Scroll=0;
            Wait(sim,q,1.5);
            sim.Render(q);
            Require((sim.LastEvents&128)!=0,"roll cue");
            q.Volume=0;
            q.Buttons=2;
            sim.Advance(q);
            q.Buttons=0;
            Wait(sim,q,1);
            var silent=sim.Render(q);
            Require((silent.Sounds&~Effects.StopFlag)==0 && silent.Wav==0 && silent.WavLength==0,"muted reaction");
        }
    }
    static void Budgets()
    {
        var direct=new SamplingGate();
        var snapshot=new SamplingGate(systemSnapshot:true);
        direct.Complete(1,35,true);
        snapshot.Complete(1,35,true);
        Require(direct.Cooling(3) && !snapshot.Cooling(3),"frame wait vs direct read");
        snapshot.Complete(4,110,true);
        Require(snapshot.Cooling(8) && !snapshot.Cooling(10),"snapshot backoff");
        snapshot.Complete(10,120,true);
        Require(snapshot.Cooling(69) && !snapshot.Cooling(71),"repeated slow snapshot");
        snapshot.Complete(80,1,false);
        Require(snapshot.Failed && snapshot.Cooling(139),"snapshot unavailable");
    }
    static void Fixed()
    {
        using var sim=new Simulation();
        foreach(int kind in new[]{Partner.Cat,Partner.Pair,Partner.Bubu,Partner.Balls}) {
            for(int spot=0;spot<=4;spot++) {
                var q=Payload(60,1,kind,spot);
                if(kind==Partner.Balls)q.Id=40;
                Wait(sim,q,2);
                var origin=sim.Foot;
                q.X=-330;q.Y=800;q.Flags=Tick.NoPointer;
                Wait(sim,q,1.5);
                Require((origin-sim.Foot).Length<1,"fixed spot "+kind+"/"+spot);
            }
        }
    }
    static void Classic()
    {
        const int normal=ClassicFollow.HideOnText*Tick.PointerPolicy|Tick.YarnEnabled;
        foreach(int hz in new[]{30,60,120})for(int size=0;size<3;size++)
        {
            using var sim=new Simulation();
            var q=Payload(hz,size,Partner.Cat,Partner.Classic);
            q.Flags=normal;
            q.Scale=size==0?1:2;
            for(int i=0;i<=2*hz;++i) {
                q.X=512+405*(1-Math.Abs(1-i/(double)hz));
                sim.Advance(q);
                if(i==hz)Require(sim.Foot.X<q.X-5,"rightward travel");
                if(i==2*hz)Require(sim.Foot.X>q.X+5,"reverse direction");
                Require((sim.Foot-new Vec(q.X,q.Y)).Length<175,"classic tether");
            }
            Wait(sim,q,2);
            Require(sim.CatState=="sit","sit after turning");
            q.Buttons=1;q.Flags=normal|Tick.Held;sim.Advance(q);
            q.Buttons=0;q.Flags=normal;Wait(sim,q,1);
            sim.Render(q);
            Require((sim.LastEvents&4)!=0,"classic click sound");
            for(int i=0;i<hz/2;i++){q.Y-=256d/hz;sim.Advance(q);}
            double gap=sim.Foot.Y-q.Y;
            q.Flags|=Tick.AllowOverlap;
            for(int i=0;i<hz/2;i++){q.Y-=256d/hz;sim.Advance(q);}
            Require(gap>sim.Foot.Y-q.Y+12,"head clearance toggle");
        }
        for(int kind=0;kind<4;kind++)
        {
            using var sim=new Simulation();
            var q=Payload(60,1,kind,Partner.Classic);
            if(kind==Partner.Balls)q.Id=40;
            q.Flags=normal;
            Wait(sim,q,1);
            foreach(int flag in new[]{Tick.TextPointer,Tick.Precision,Tick.NoPointer,Tick.Menu,Tick.ReservedArea}) {
                q.Flags=normal|flag;sim.Advance(q);
                var fade=sim.Render(q);
                Require(fade.Alpha>0 && fade.Alpha<1 && fade.Rest==0,"fade begins");
                Wait(sim,q,.20);
                Require(sim.Render(q).Alpha==0,"hide "+kind+"/"+flag);
                q.X+=q.X>600?-460:460;
                q.Flags=normal;sim.Advance(q);
                fade=sim.Render(q);
                Require(fade.Alpha>0 && fade.Alpha<1 && (sim.Foot-new Vec(q.X,q.Y)).Length<200,"local recovery");
                Wait(sim,q,.25);
                Require(sim.Render(q).Alpha==1,"restore");
            }
            foreach(int start in new[]{Tick.TextPointer,Tick.ShapeUnavailable}) {
                q.Flags=normal|start|Tick.Held;q.Buttons=1;sim.Advance(q);
                q.Flags=normal|Tick.Drag|Tick.Held|(start&Tick.ShapeUnavailable);
                q.Buttons=0;q.X-=90;Wait(sim,q,.25);
                Require(sim.Render(q).Alpha==0,"drag guard across cursor change");
                q.Flags=normal;Wait(sim,q,.25);
            }
            q.Flags=normal|Tick.NoPointer|Tick.ShapeUnavailable;Wait(sim,q,.25);
            Require(sim.Render(q).Alpha==1,"no compositor coordinates: stay visible");
            q.Flags=ClassicFollow.ShowOnText*Tick.PointerPolicy|Tick.TextPointer;Wait(sim,q,.25);
            Require(sim.Render(q).Alpha==1,"show on text");
            q.Flags=normal|Tick.TextPointer;Wait(sim,q,.25);
            q.Flags=0;q.Spot=Partner.Smart;sim.Advance(q);
            Require(sim.Render(q).Alpha==1,"policy leaked into Smart");
        }
    }
    public static void Verify()
    {
        SmartYarn(0);
        foreach(int guard in new[]{Tick.TextPointer,Tick.Precision,Tick.ShapeUnavailable,Tick.Menu,
                Tick.ReservedArea,Tick.NoPointer,Tick.Reduce}) {
            SmartYarn(guard);
            SmartYarn(guard,true);
        }
        foreach(int block in new[]{0,Tick.Drag,Tick.Reduce,Tick.NoPointer,Tick.Menu,Tick.Precision})Swats(block);
        foreach(int hz in new[]{30,60,120})for(int size=0;size<3;size++)foreach(int sign in new[]{-1,1}) {
            Flight(hz,size,sign);
            Orbit(hz,size,sign,false,false);
            Orbit(hz,size,sign,true,false);
            Orbit(hz,size,sign,false,true);
            Orbit(hz,size,sign,true,true);
            for(int phase=0;phase<6;phase++)PreviewFlick(hz,size,sign,2+phase*.055);
        }
        Fixed();
        Classic();
        DistanceAndSound();
        Budgets();
        Console.WriteLine("Companion: classic reversals, clearance, fades, anonymous pointers, buttons, drag, yarn steering, menus, 126 flights, 72 orbits, sound, recovery, 20 pins and sampling limits OK.");
    }
}
