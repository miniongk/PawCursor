using System;
using System.IO;
using System.Drawing;
using static StudioChecks;

internal sealed unsafe partial class NativeStudio
{
    internal void VerifyBridge(string destination){
        Require(sizeof(StudioIO)==8376,"Studio callback ABI size "+sizeof(StudioIO));
        Ready(1);
        var io=new StudioIO{
            Size=sizeof(StudioIO),Scale=2,Width=1280,Height=800,X=405,Y=380,Volume=65,Idle=1200,
            PetX=330,PetY=385,PetWidth=70,PetHeight=83,Flags=Blocked,Region=2
        };
        Pulse(ref io,0);
        Require(Packs.OfferPending&&Packs.Today==1,"welcome delivery");
        Delivery(ref io,0);
        Require(drop==null&&Packs.OfferPending,"busy: hold the notification");
        io.Flags=Busy;Delivery(ref io,800);
        Require(drop==null&&Packs.OfferPending,"dragging: hold the notification");
        io.Flags=0;Delivery(ref io,1100);
        Require(drop!=null&&gift!=null&&io.AcceptsInput==0,"courier must pass through");
        Require(!drop.Target.Contains(io.X,io.Y)&&!drop.Target.IntersectsWith(new Rectangle(330,385,70,83)),"safe arrival");
        io.Flags=FullScreen;Delivery(ref io,1600);
        Require(drop==null&&Packs.OfferPending,"no loss behind foreground game");
        io.Flags=0;Delivery(ref io,2400);
        Delivery(ref io,4010);
        Write(toast,Path.Combine(destination,"08-courier.png"));
        Require(io.Pixels!=0&&io.Stride>=io.PixelWidth*4,"courier pixels");
        Delivery(ref io,5400);
        Delivery(ref io,5750);
        Require(Packs.OfferPending&&io.AcceptsInput==1&&io.PixelWidth==536,"no premature receipt");
        Write(toast,Path.Combine(destination,"09-toast.png"));
        int targetX=drop.Target.Left;
        Run(12,ref io);
        Require(!Packs.OfferPending,"receipt after map");
        io.X=targetX<405?51:110;io.Y=71;
        io.Action=2;Run(11,ref io);io.Action=3;Run(11,ref io);
        Require(io.Commands==(int)HostCommand.ShowStudio&&drop==null,"open immediately");
        io.Width=1080;io.Height=720;
        Run(1,ref io);
        Require(Page.NativeShowingPack&&io.Dirty==1&&io.PixelWidth==2160,"Retina wrapper");
        Write(sheet,Path.Combine(destination,"10-wrapper@2x.png"));
        Run(8,ref io);
        Require(Page==null&&sheet==null&&canvas==null&&Packs.Balance(0)==1,"closing without spending");
        io.Scale=1;io.Width=864;io.Height=576;
        Run(1,ref io);Run(2,ref io);
        Require(Page!=null&&io.PixelWidth==864,"small screen");
        var draft=Page;
        draft.CheckWheelAndEdit();
        Run(15,ref io);Run(2,ref io);
        Require(!Page.Visible&&sheet==null&&canvas==null&&io.Pixels==0&&Page.ArtReleased,
            "park settings without retaining presentation or artwork");
        io.Scale=2;
        Run(16,ref io);Run(2,ref io);
        Require(Page==draft&&Page.Visible&&Page.HasStudioEdit&&io.Dirty==1&&io.PixelWidth==1728&&io.Pixels!=0,
            "return from settings preserves edits and rebuilds at new density");
        Run(8,ref io);
        io.Scale=1;
        for(int ms=5000;ms<=1200000;ms+=5000)Pulse(ref io,ms);
        Require(Packs.Today==2,"second grant");
        io.Flags=Reduced;io.X=830;io.Y=340;
        Delivery(ref io,1200200);
        Require(drop!=null&&gift==null&&io.AcceptsInput==1,"right corner, reduced motion");
        io.X=drop.Target.Left<io.X?150:209;io.Y=73;
        Run(12,ref io);
        io.Action=2;Run(11,ref io);io.Action=3;Run(11,ref io);
        Require(drop==null&&io.Commands==0&&Packs.Balance(0)==2,"save for later");
        for(int ms=1205000;ms<=3600000;ms+=5000)Pulse(ref io,ms);
        Require(Packs.Today==3,"third grant");
        io.Flags=Blocked|Mini|Locked;Run(10,ref io);
        Require(io.Pixels==0&&io.Commands==0&&Packs.OfferPending,"mini: never advertise on a locked desktop");
        io.Flags=Blocked|Mini;Run(10,ref io);
        Require(io.Pixels==0&&io.Commands==(int)HostCommand.NewPack&&Packs.OfferPending,"mini: offer without screen position");
        io.Flags=Mini;Run(1,ref io);
        Require(Page.NativeShowingPack&&Packs.Balance(0)==3,"mini: hand off unopened pack to Studio");
        Run(8,ref io);
        Console.WriteLine("PASS mini-window receipt and Studio hand-off");
        var book=new CardBook(folder,new Random(522),Packs);
        for(int i=0;i<3;i++){
            Require(book.Tear(i),"prepare unlocked native choices");book.FileFan();
        }
        var policy=Packs.Rotation;
        policy.Configure(1,false);
        var tomorrow=Packs.Day.AddDays(1).AddHours(9);
        Packs.Pulse(tomorrow,3610000,1200,true);
        Require(policy.Due&&Packs.OfferPending,"verified day changed");
        // Keep this simulated clock through the native callbacks.
        nextPulse=long.MaxValue;
        foreach(int flag in new[]{Blocked,Busy,Paused,Hidden,Locked,FullScreen,SaveFault}){
            io.Flags=flag|Mini;Run(10,ref io);Require((io.Commands&~(int)HostCommand.NewPack)==0,"blocked handoff "+flag);
        }
        io.Flags=Mini;io.Kind=0;io.Id=0;
        Run(10,ref io);
        Require(io.Commands==(int)(HostCommand.RotationReady|HostCommand.NewPack)&&io.Pixels==0,"rotation without a window");
        var stock=io;stock.Id=-1;Run(19,ref stock);
        Run(20,ref io);
        Require(io.Commands==(int)(HostCommand.Apply|HostCommand.NewPack)&&Page==null&&!policy.Due&&
            Partner.New(io.Kind,io.Id).Valid&&(io.Kind!=0||io.Id!=0),"native choice applied in background");
        Run(10,ref io);
        Require(io.Commands==(int)HostCommand.NewPack&&Packs.Balance(3)==1,"one rotation, no pack cost");
        Console.WriteLine("PASS native background rotation, preserved pack balance, no focus change");
        Console.WriteLine("PASS Studio bridge, fitted desktop, 1x & 2x, busy/fullscreen, courier, open now & keep");
    }
}

internal sealed partial class CardRoom
{
    internal bool ArtReleased=>roomArt==null&&shelfImage==null&&wearMask==null&&revealHalo==null&&
        homeThumbs.Count==0&&portraits.Count==0&&faces.Count==0;
    internal void CheckWheelAndEdit(){
        double yaw=turnTarget;
        Pointer(5,200,140,60,0);
        Require(turnTarget==yaw,"partial wheel detent");
        Pointer(5,200,140,60,0);
        Require(Math.Abs(turnTarget-yaw-.4)<1e-6,"one wheel action");
        session.Rename("Native draft");
        Require(session.Changed,"unsaved studio edit");
    }
}
