using System;
using System.Drawing;
using Pocket;

partial class DesktopCat
{
    // An unshown, silent host. Do not read profiles, sample system input,
    // start a tray icon, or depend on a foreground application.
    sealed class FullscreenProbe {}
    DesktopCat(FullscreenProbe probe)
    {
        config="";test=true;
        effects=new Effects(true);
        icon=(Icon)SystemIcons.Application.Clone();
    }

    internal static void FullscreenChecks()
    {
        Rectangle left=new Rectangle(-1920,-120,1920,1080);
        var full=new Edges{Left=-1920,Top=-120,Right=0,Bottom=960};
        Verify.Check(CoversScreen(full,left),"borderless fullscreen");
        full.Bottom-=40;
        Verify.Check(!CoversScreen(full,left),"maximized above taskbar");
        full.Bottom+=40;
        var parked=new Point(-960,420);
        var other=new Point(960,540);
        int checks=0;
        Func<Point,bool> covers=p=>{checks++;return left.Contains(p)&&CoversScreen(full,left);};
        var hidden=new CursorState{pos=parked,cursor=new IntPtr(1)};
        var shown=new CursorState{pos=new Point(-1650,230),cursor=new IntPtr(1),flags=1};
        using(var app=new DesktopCat(new FullscreenProbe()))
        {
            var role=Partner.New(Partner.Cat,0);
            Verify.Check(!app.SuspendForPointer(false,new CursorState(),role,covers),"unknown is not hidden");
            Verify.Check(!app.SuspendForPointer(true,shown,role,covers)&&checks==0,"queried visible cursor");
            foreach(int spot in new[]{Partner.Classic,Partner.Smart,Partner.Playful,Partner.Custom})
            foreach(int kind in new[]{Partner.Cat,Partner.Bubu,Partner.Balls,Partner.Pair})
            foreach(var sample in new[]{hidden,new CursorState{flags=2,pos=parked},
                new CursorState{flags=1,pos=parked,cursor=IntPtr.Zero}})
            {
                role=Partner.New(kind,0);role.Spot=spot;role.Pin=parked;
                app.havePointer=false;app.ready=true;
                app.rawPress=3;app.wheel=120;app.dragging=true;app.demo="roll";
                Verify.Check(app.SuspendForPointer(true,sample,role,covers),"hidden on first sample");
                Verify.Check(!app.ready&&app.rawPress==0&&app.wheel==0&&!app.dragging&&app.demo=="",
                    "stale input on entry");
                app.rawPress=1;app.wheel=-120;
                Verify.Check(app.SuspendForPointer(false,new CursorState(),role,covers)&&
                    app.rawPress==0&&app.wheel==0,"failed query moved to screen zero");
                Verify.Check(!app.SuspendForPointer(true,shown,role,covers)&&!app.gameHidden&&
                    !app.ready&&app.ignoreThrough==0,"delayed or stale resume");

                app.havePointer=true;app.lastPointer=other;role.Pin=other;
                Verify.Check(!app.SuspendForPointer(true,sample,role,covers),"hid another display");
                if(role.Fixed)role.Pin=parked;else app.lastPointer=parked;
                var locked=sample;locked.pos=other;
                Verify.Check(app.SuspendForPointer(true,locked,role,covers),"lost companion display");
                Verify.Check(!app.SuspendForPointer(true,locked,role,p=>false),"stayed hidden after exit");
            }
            Verify.Check(!app.IsHandleCreated&&!app.overlay.IsHandleCreated&&!app.laserOverlay.IsHandleCreated,
                "test created a desktop surface");
            app.CheckGameResume(parked,shown,covers);
            app.CheckPolledInput(parked,shown,covers);
        }
        Console.WriteLine("PASS  fullscreen cursor, suppressed/null/unknown, display isolation, fallback polling and raw input recovery");
    }

    void CheckGameResume(Point parked,CursorState shown,Func<Point,bool> covers)
    {
        rawListening=true;
        foreach(int spot in new[]{Partner.Classic,Partner.Smart,Partner.Playful})
        {
            var role=Partner.New(Partner.Cat,0);role.Spot=spot;
            var work=new RectangleF(-1920,-120,1920,1080);
            var motion=DesktopGuide.ForDesktop();
            var cat=new Kitten();
            var f=new FrameInput{x=parked.X,y=parked.Y,dt=1d/60,time=3,unit=1,reset=true,demo=""};
            motion.Cat(cat,role,work,1,f);
            lastPointer=parked;havePointer=true;ready=true;
            Verify.Check(SuspendForPointer(true,new CursorState{pos=parked},role,covers),"game started");
            gameButtons=0;gameVolume=1;
            QueuePointer(1,-120,false);
            Verify.Check(rawPress==0&&wheel==0&&gameButtons==1,"hidden packet queued");
            Verify.Check(!SuspendForPointer(true,shown,role,covers),"cursor did not restore");
            var held=new Input{time=4};
            ReadActions(ref held,shown,1,1);
            Verify.Check(held.press==0&&!held.leftHeld&&!held.dragging&&held.volume==0,"held inputs replayed");
            Verify.Check(SuspendForPointer(true,new CursorState{pos=parked},role,covers),"game restarted");
            // A fresh packet may arrive before the next timer tick.
            QueuePointer(1,0,true);
            Verify.Check(!SuspendForPointer(true,shown,role,covers),"cursor did not restore");
            var click=new Input{time=5};
            ReadActions(ref click,shown,1,0);
            Verify.Check(click.press==1&&!click.dragging&&click.scroll==0&&gameButtons==0&&gameVolume==0,
                "first new click lost");
            f.x=shown.pos.X;f.y=shown.pos.Y;f.reset=!ready;f.press=click.press;
            int hits=0;
            for(int j=0;j<40;j++){
                f.time+=f.dt;
                motion.Cat(cat,role,work,1,f);
                if(j==0)Verify.Check(Math.Abs(cat.x+work.Left-f.x)<210&&motion.Alpha==255,
                    "did not restart at current cursor");
                if(cat.hit==1)hits++;
                f.press=0;f.reset=false;
            }
            Verify.Check(hits==1,"first click after fullscreen "+spot);
        }
    }
    void CheckPolledInput(Point parked,CursorState shown,Func<Point,bool> covers)
    {
        rawListening=false;
        var role=Partner.New(Partner.Cat,0);
        foreach(bool sawRelease in new[]{true,false})
        {
            Verify.Check(SuspendForPointer(true,new CursorState{pos=parked},role,covers),"game resumed");
            gameButtons=1;
            if(sawRelease)
            {
                Verify.Check(SuspendForPointer(true,new CursorState{pos=parked},role,covers),"game waiting");
                gameButtons=0;
            }
            Verify.Check(!SuspendForPointer(true,shown,role,covers),"game ended");
            var first=new Input{time=6};
            ReadActions(ref first,shown,1,0);
            Verify.Check(first.press==(sawRelease?1:0)&&first.leftHeld==sawRelease&&!first.dragging,
                "polled click lost or held button replayed");
            var up=new Input{time=7};
            ReadActions(ref up,shown,0,0);
            var down=new Input{time=8};
            ReadActions(ref down,shown,1,0);
            Verify.Check(down.press==1&&!down.dragging,"polled second click lost");
        }
    }
}
