using System;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Pocket;

namespace Pocket
{
    internal static class Verify
    {
        internal static void Check(bool ok,string msg) {if(!ok)throw new InvalidDataException(msg);}
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int kind);
        internal static int Gdi {get{return GetGuiResources(Process.GetCurrentProcess().Handle,0);}}
        internal static long Memory {get{return Process.GetCurrentProcess().PrivateMemorySize64;}}
        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            try
            {
                if(args.Length==0 || args[0]=="art")
                {
                    Physics.Verify();
                    Check(FormationChecks.Main()==0,"formation");
                    LiveChecks.Audio(); LiveChecks.Artwork(); VolumeChecks.Run();
                    using(var overlay=new Overlay())LiveChecks.Present(overlay,new Rectangle(-1920,-200,1920,1080));
                    Console.WriteLine("PASS  invisible native layer, reuse, negative monitor");
                }
                if(args.Length==0 || args[0]=="host")
                {
                    FusionChecks.Verify();
                    DesktopCat.Exercise();
                    using(var window=new StudioWindow())window.Exercise();
                    using(var window=new StudioWindow())window.TestSounds();
                    using(var window=new StudioWindow())window.SafeArea();
                }
                if(args.Length==0 || args[0]=="talk")TalkChecks.Run();
                if(args.Length==0 || args[0]=="comfort")
                    using(var studio=new StudioWindow())studio.Comfort();
                if(args.Length==0 || args[0]=="classic")ClassicChecks.Run();
                if(args.Length==0 || args[0]=="fullscreen")DesktopCat.FullscreenChecks();
                if(args.Length==0 || args[0]=="steady")SteadyChecks.Run();
                if(args.Length==0 || args[0]=="interactions")SteadyChecks.Interactions();
                if(args.Length==0 || args[0]=="panda")PandaChecks.Run();
                if(args.Length==0 || args[0]=="mouse")
                {
                    SteadyChecks.MouseActions();
                    using(var studio=new StudioWindow())studio.MouseActions();
                }
                if(args.Length==0 || args[0]=="space")SpaceChecks.Run();
                if(args.Length>0 && args[0]=="bench")SpaceChecks.Benchmark();
                if(args.Length==0 || args[0]=="pair") DuetTrials.Run();
                Console.WriteLine("PASS");
                return 0;
            }
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally {Art.Release(); Shelf.Release();}
        }
    }
}

partial class DesktopCat
{
    public static void Exercise()
    {
        using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var open=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var app=new DesktopCat(quit,open,true))
        {
            var all=FusionChecks.Gallery();all.Add(Partner.New(3,0));
            Point pointer=new Point(500,360);
            var frame=new Input{pointer=pointer,time=2,dt=.016,reset=true,demo=""};
            int handles=0;long bytes=0;int worstGdi=0;double peak=0;
            var clock=Stopwatch.StartNew();
            int switches=3*all.Count;
            for(int n=0;n<switches;n++)
            {
                Partner role=all[n%all.Count];
                role.Size=(n+n/all.Count)%3;
                app.SelectRole(role);
                Verify.Check(app.roster.Current.Equals(role),"wrong partner "+role.Id);
                app.ready=false;
                frame.raw=4;
                frame.time+=.08;
                if(role.Kind!=0)
                {
                    app.RenderCompanions(frame,true);
                    Verify.Check(app.overlay.Visible && app.Visible==role.Duo,"layer visibility");
                    int count=app.companions.Actors.Count;
                    Verify.Check(count==(role.Group?5:1),"layer count");
                    frame.raw=0;
                    app.RenderCompanions(frame,true);
                }
                else
                {
                    app.area=SystemInformation.VirtualScreen;
                    app.dpi=1; app.CreateSurface();
                    var pose=app.Render(frame);
                    Verify.Check(!String.IsNullOrEmpty(pose.state),"cat render");
                }
                app.Withdraw();
                Verify.Check(!app.Visible && !app.overlay.Visible && app.wheel==0 && app.rawPress==0,"withdraw");
                int gdi=Verify.Gdi;
                worstGdi=Math.Max(gdi,worstGdi);
                peak=Math.Max(peak,Verify.Memory/1048576d);
                if(n==all.Count-1 || n==switches-1)
                {
                    GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                    if(n==all.Count-1){ handles=Verify.Gdi;bytes=Verify.Memory; }
                }
            }
            Console.WriteLine(switches+" switches: {0:N2}s, GDI {1}->{2} peak {3}, private MiB {4:N1}->{5:N1} peak {6:N1}",
                clock.Elapsed.TotalSeconds,handles,Verify.Gdi,worstGdi,bytes/1048576d,Verify.Memory/1048576d,peak);
            Verify.Check(Verify.Gdi<=handles+7,"GDI leak");
            Verify.Check(Verify.Memory<=bytes+72*1048576L,"excess sustained RAM growth");
            Verify.Check(app.roster.Current.Duo,"last role after three cycles");
            app.ReturnToPrevious();
            Verify.Check(app.roster.Current.Group,"previous");
            app.ToggleMute(); Verify.Check(app.effects.Volume==0,"mute");
            app.ToggleMute(); app.TogglePause(); Verify.Check(app.paused,"pause");
            app.TogglePause(); Verify.Check(!app.paused,"resume");
            app.EndRenderer();
        }
    }
}

sealed partial class StudioWindow
{
    public void Exercise()
    {
        var data=new Roster();
        var st=new State{Book=data,Dpi=1,Lang=0,CursorToy=1,Yarn=true,HideFromCapture=true,ToyReaction=true};
        int chosen=0;var sounds=new System.Collections.Generic.List<Cue>(); Chosen+=delegate(Partner p){data.Select(p);chosen++;};
        FigureSound+=delegate(Cue c){sounds.Add(c);};
        BeginDraft(st);
        Dispatch("family",1);Dispatch("page",1);Dispatch("role",24); Dispatch("size",2);
        Verify.Check(data.Active==0 && data.Slots[1].Id==0 && chosen==0 && Selection.Id==24,"preview leaked");
        Locate(new Point(-650,481));Dispatch("apply",0);
        Verify.Check(chosen==1 && data.Current.Id==24 && data.Current.Pin.X==-650 && data.Current.Spot==4,"apply F2");
        BeginDraft(st);Dispatch("family",1);Dispatch("role",0);StepPreview(.016); Dispatch("move",6);
        for(int i=0;i<24;i++)StepPreview(1.0/60);
        Verify.Check(cast.Actors.Actor(0).Read().Awe>.9,"expression");
        Dispatch("move",10);for(int i=0;i<30;i++)StepPreview(1.0/60);
        Verify.Check(cast.Actors.Actor(0).Read().Awe<.01,"expression reset");
        Dispatch("family",2); StepPreview(.016); Dispatch("move",4);
        Verify.Check(sounds.Count==3 && sounds[0]==Cue.Wow && sounds[1]==Cue.Rise && sounds[2]==Cue.Wave,
            "stage sound order "+string.Join(", ",sounds));
        for(int i=0;i<130;i++)StepPreview(1.0/60);
        Verify.Check(sounds.Count==4 && sounds[3]==Cue.None,"stage landing "+string.Join(", ",sounds));
        Verify.Check(data.Current.Id==24 && chosen==1,"unconfirmed group");
        for(int lang=0;lang<5;lang++)
        for(int f=0;f<4;f++)
        {
            st.Lang=lang;BeginDraft(st); Dispatch("family",f);
            if(f==0)Dispatch("lookAll",0);
            for(int tab=0;tab<4;tab++)
            {
                Dispatch("tab",tab);
                using(var bmp=Frame(new[]{1f,1.25f,1.5f,1.75f,2f}[lang],tab%2!=0))
                {
                    foreach(var zone in zones)Verify.Check(zone.Rect.X>=0 && zone.Rect.Y>=0 && zone.Rect.Right<=LogicalW && zone.Rect.Bottom<=LogicalH,"zone outside window");
                    Verify.Check(zones.Count>14 && bmp.Width>=984 && bmp.Height>=650,"UI render");
                    if(f==0 && tab==0)
                    {
                        // The first gallery page now contains groups, not
                        // all skins. Check each visible entry exactly once.
                        var featured=new System.Collections.Generic.HashSet<string>();
                        foreach(var z in zones)
                            if(z.Tag=="lookSpecies"||z.Tag=="lookCast")
                                Verify.Check(featured.Add(z.Tag+z.Index),"duplicate group "+z.Index);
                        Verify.Check(featured.Count==Library.Pages[page].Slots.Count+1 &&
                            featured.Contains("lookCast"+Partner.Pair),"missing gallery cards "+featured.Count);
                        Verify.Check(Library.Pages[0].Key==GalleryMap.Theme.Home &&
                            AnimalBook.Groups[Library.Pages[0].Slots[0]].Code=="cat"&&
                            AnimalBook.Groups[Library.Pages[0].Slots[1]].Code=="shiba","Cats and dogs first");
                    }
                }
            }
        }
        Console.WriteLine("PASS  80 Studio views, draft isolation, F2, confirm, facial expression and wave cues");
    }
}
