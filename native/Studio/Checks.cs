using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Pocket;

internal static class StudioChecks
{
    internal static void Require(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    internal static void Write(Bitmap img,string path){
        using var stream=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None);
        img.Save(stream,ImageFormat.Png);
    }
    internal static void Verify(string destination)
    {
        MediaStore.VerifyAll();
        var root=Path.GetFullPath(destination);
        var folder=Path.Combine(root,"test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        using var packages=new NativeCompanions(true,null);
        packages.Library.InstallStarters();
        var snapshot=packages.Library.Scan();
        var map=PawCatalog.Publish(snapshot);Outfits.RefreshCatalog(map);
        Console.WriteLine("Verified starter models: "+snapshot.Extras.Length);
        Require(snapshot.Extras.Length==36,"36 first-party companions");
        Outfits.Load(folder); CardCloset.Live=new CardCloset(folder);
        MacChecks.CheckSiameseLooks();
        var day=new DateTime(2026,12,30);
        var pace=new CompanionPacks(folder);pace.Pulse(day,0,0,true);
        var book=new CardBook(folder,new Random(445),pace);
        CardCloset.Live.Reconcile(book);
        Console.WriteLine("Native album total "+book.Total+" / "+book.Banked+" unopened");
        Require(book.Total==560&&book.Banked==1,"Welcome, discovery and 560 cards");
        using(var page=new CardRoom(book,false,65,0,CardCloset.Live)){
            page.JoinHome(new StudioWindow(),Partner.New(Partner.Cat,0),true,s=>{
                var fit=s.Active.Dressed();
                s.Closet.Wear(fit);s.Applied=s.Active.Copy();return null;
            });
            page.CheckSurface(root);
        }
        for(int ms=5000;ms<=7200000;ms+=5000)pace.Pulse(day,ms,0,true);
        Require(pace.Today==4&&book.Banked==3,"4 daily packs, one spent");
        pace.Stop();
        var reloaded=new CompanionPacks(folder);reloaded.Pulse(day,0,0,true);
        var copy=new CardBook(folder,new Random(),reloaded);
        Require(copy.Known.Count==5&&copy.Banked==3,"restart, saved album and balance");
        using(var scene=new Simulation()){
            var tick=new Tick { Kind=0,Id=0,Width=1280,Height=800,Scale=2,Size=1,Spot=-1,
                Volume=45,Delta=.016,Flags=Tick.Reset,X=930,Y=388 };
            scene.Advance(tick);
            var frame=scene.Render(tick);
            Require(scene.Wearing.CardHead!=0||scene.Wearing.Hat!=0,"same accessory on desktop");
            Require(frame.Front.Pixels!=0,"native desktop image");
            var desktop=scene.Wearing;
            tick.Flags=Tick.Stage|Tick.LocalDesktop|Tick.Reset;
            tick.Width=360;tick.Height=235;tick.X=151;tick.Y=109;
            scene.Advance(tick);scene.Render(tick);
            Require(scene.Wearing.Equals(desktop),"Wayland companion window keeps the outfit");
            tick.Flags=Tick.Stage;
            scene.Advance(tick);scene.Render(tick);
            Require(!scene.Wearing.Equals(desktop),"independent native appearance editor");
            using var world=new NativeStudio(packages,scene,true);
            world.VerifyBridge(root);
        }
        Console.WriteLine("PASS native collection, drag/tear, 5 reveals, apply, four grants & restart");
    }
}
internal sealed partial class CardRoom
{
    internal void CheckSurface(string folder)
    {
        using var image=new Bitmap(1080,720);
        using var g=Graphics.FromImage(image);
        void Frame(string name=null){
            Draw(g);
            if(name!=null)StudioChecks.Write(image,Path.Combine(folder,name+".png"));
        }
        void Wait(double seconds){
            int n=(int)Math.Ceiling(seconds*40);
            for(int j=0;j<n;j++)Advance(now+.025);
            Frame();
        }
        void Click(string op){
            var h=hits.FindLast(v=>v.Value==op);
            var a=h.Key;
            if(a.IsEmpty)throw new InvalidDataException("Missing "+op+": "+string.Join(",",hits.ConvertAll(v=>v.Value)));
            int x=(int)(a.Left+a.Width/2), y=(int)(a.Top+a.Height/2);
            Pointer(1,x,y,0,0);Pointer(2,x,y,0,0);Pointer(3,x,y,0,0);Frame();
        }
        Wait(.8);Frame("01-home");
        Click("gift");Wait(.6);Frame("02-pack");
        StudioChecks.Require(modal==1,"pack");
        Pointer(1,407,184,0,0);Pointer(2,407,184,0,0);Pointer(1,532,182,0,0);
        Frame("03-tear");
        Pointer(1,669,182,0,0);Pointer(3,669,182,0,0);Wait(1.5);Frame("04-sealed");
        foreach(int i in new[]{2,1,0,4,3}){Click("prize"+i);Wait(1.1);}
        Frame("05-awards");
        StudioChecks.Require(book.Known.Count==5&&book.Shown==5,"all five cards");
        int hat=-1;for(int i=0;i<5;i++)if(book.Current(i).Kind==RewardKind.Head)hat=i;
        StudioChecks.Require(hat>=0,"welcome accessory");
        Click("prize"+hat);Wait(.6);Frame("06-fitted");
        Click("apply");Wait(.5);
        StudioChecks.Require(session.Wearing(book.Current(hat))&&!session.Changed,"wear on desktop");
        Click("dock1");Wait(.55);Frame("07-friends");
    }
}
