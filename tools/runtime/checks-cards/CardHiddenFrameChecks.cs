#if PAW_CARD_LAB
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using Pocket;

// Offline, no application message loop, desktop hooks, audio or visible surfaces.
internal static class CardHiddenFrameChecks
{
    [STAThread] static int Main(string[] args)
    {
        try
        {
            string root=AppDomain.CurrentDomain.BaseDirectory;
            PawCatalog.Publish(new CompanionLibrary(Path.Combine(root,"Companions")).Scan());
            Outfits.Load(Path.Combine(root,"scratch-"+Guid.NewGuid().ToString("N")));
            CardCloset.Live=new CardCloset(null);
            DesktopCat.CheckHiddenFrames();
            Console.WriteLine("OK hidden startup, zero paint, fade, wake on next paint, companion and duo");
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}

partial class DesktopCat
{
    sealed class HiddenFrameProbe{}
    DesktopCat(HiddenFrameProbe probe)
    {
        config="";
        effects=new Effects(true);
        icon=(Icon)SystemIcons.Application.Clone();
        shuttingDown=true;
        dpi=1.5f;
        area=pocketArea=new Rectangle(0,0,3840,2160);
        guide.Policy=ClassicFollow.HideOnText;
    }
    static void CheckSkip(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException(reason);
    }
    void CheckHiddenSolo()
    {
        var role=Partner.New(Partner.Cat,41);
        role.Spot=Partner.Classic;
        roster.Select(role);
        CreateSurface();
        var f=new Input{pointer=new Point(700,600),dt=.036,time=1,demo="",
            reset=true,textPointer=true,precision=true};
        Render(f);
        CheckSkip(model==null && PetHidden && SkipPetPresentation(f,true),"hidden cold start rasterized");
        f.reset=false;
        var timer=Stopwatch.StartNew();
        for(int n=0;n<1000;n++)
        {
            f.time+=f.dt;
            f.pointer.X=700+n;
            Render(f);
            CheckSkip(SkipPetPresentation(f,true),"transparent window submitted");
        }
        timer.Stop();
        CheckSkip(model==null && !IsHandleCreated && !overlay.IsHandleCreated,"created invisible image or window");
        Console.WriteLine("Hidden 1000 updates, no raster, {0:F2} ms",timer.Elapsed.TotalMilliseconds);
        f.textPointer=f.precision=false;
        f.time+=f.dt;
        Render(f,false);
        CheckSkip(guide.Alpha>0 && model==null && SkipPetPresentation(f,false),"paint cap bypassed");
        f.time+=f.dt;
        Render(f);
        CheckSkip(!SkipPetPresentation(f,true) && guide.Alpha<255 && model!=null,"missing first visible pose");
        for(int i=0;i<5;i++){f.time+=f.dt;Render(f);}
        CheckSkip(guide.Alpha==255,"failed to restore");
        f.textPointer=f.precision=true;
        for(int i=0;i<6;i++)
        {
            f.time+=f.dt;
            bmpGraphics.Clear(Color.Red);
            Render(f);
            bool skipped=SkipPetPresentation(f,true);
            CheckSkip(skipped==(guide.Alpha==0),"fade submitted at wrong alpha");
            CheckSkip(bitmap.GetPixel(0,0).A==(skipped?255:0),"unexpected full-surface draw or stale fade");
        }
        CheckSkip(PetHidden && trailLayer==null && !Visible && !IsHandleCreated,"hidden host leaked a surface");
    }
    internal static void CheckHiddenFrames()
    {
        using(var host=new DesktopCat(new HiddenFrameProbe()))
        {
            try{host.CheckHiddenSolo();}finally{host.EndRenderer();}
        }
        foreach(int kind in new[]{Partner.Bubu,Partner.Balls,Partner.Pair})
        using(var host=new DesktopCat(new HiddenFrameProbe()))
        {
            var role=Partner.New(kind,kind==Partner.Balls?Shelf.AllFive:0);
            role.Spot=Partner.Classic;
            host.roster.Select(role);
            var sample=new FrameInput{x=800,y=500,time=1,dt=.036,textPointer=true,reset=true};
            host.guide.Cast(host.companions,role,host.area,host.dpi,sample);
            CheckSkip(host.PetHidden && host.SkipPetPresentation(new Input(),true),"companion did not hide");
            sample.time+=sample.dt;
            sample.reset=sample.textPointer=false;
            host.guide.Cast(host.companions,role,host.area,host.dpi,sample);
            CheckSkip(!host.SkipPetPresentation(new Input(),true) && !host.overlay.IsHandleCreated,
                "companion did not resume");
        }
    }
}
#endif
