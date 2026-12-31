using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Pocket;

// Deterministic checks. No pointer changes, legacy configuration writes or audio output.
internal static class FusionChecks
{
    static void Check(bool ok,string name){ if(!ok)throw new InvalidDataException("Fusion: "+name); }
    public static List<Partner> Gallery()
    {
        var all=new List<Partner>();
        for(int id=0;id<Cat.CoatCount;id++) all.Add(Partner.New(0,id));
        for(int i=0;i<23;i++) all.Add(Partner.New(1,Shelf.IdAt(false,i)));
        for(int i=0;i<16;i++) all.Add(Partner.New(2,Shelf.IdAt(true,i)));
        return all;
    }
#if PAW_ANIMALS
    static void VerifyWhiteCat()
    {
        const int white=Cat.WhiteCat;
        var natural=PetLook.Original(white);
        Check(natural.Print==PrintType.Natural,"plain white by default");
        var heart=natural;
        heart.Print=PrintType.WhiteHeart;
        for(int id=0;id<Cat.CoatCount;id++)
            Check(Outfits.PrintAllowed(id,heart.Print)==(id==white),"white heart scope");
        for(int lang=0;lang<Locale.Count;lang++)
            Check(PartnerTitles.Print((int)heart.Print,lang).Length>0,"white heart label");
        PetLook saved;
        var custom=heart;
        custom[8]=unchecked((int)0xff975270);
        custom.Collar=CollarType.Bell;
        Check(PetLook.Read(white,custom.Pack(),out saved) && saved.Equals(custom),"white heart round trip");
        Check(!PetLook.Read(0,custom.Pack(),out saved),"reject white heart on black cat");
        foreach(string legacy in new[]{"Heart","5"})
            Check(PetLook.Read(white,custom.Pack().Replace("WhiteHeart",legacy),out saved)
                && saved.Print==PrintType.Natural && saved[8]==0 && saved.Collar==custom.Collar,"retired sticker stays off");
        using(var model=new Cat(2))
        using(var plain=AnimalBook.Portrait(model,white,natural,0))
        using(var marked=AnimalBook.Portrait(model,white,heart,0))
        using(var reset=AnimalBook.Portrait(model,white,natural,0))
        {
            int darker=0;
            for(int y=0;y<plain.Height;y++)
            for(int x=0;x<plain.Width;x++)
            {
                var a=plain.GetPixel(x,y);
                var b=marked.GetPixel(x,y);
                Check(reset.GetPixel(x,y)==a && a.A==b.A,"white coat reset and silhouette");
                if(a.R-b.R>40 && a.G-b.G>40 && a.B-b.B>40)darker++;
            }
            Check(darker>100,"optional grey forehead marking");
        }
    }
    static void VerifyLynxPoint()
    {
        var natural=new PetLook();
        var lynx=natural;
        lynx.Print=PrintType.LynxPoint;
        Check(Outfits.PrintAllowed(Cat.Siamese,lynx.Print) && !Outfits.PrintAllowed(1,lynx.Print),"Siamese print scope");
        PetLook restored;
        Check(PetLook.Read(Cat.Siamese,lynx.Pack(),out restored) && restored.Equals(lynx),"Lynx Point round trip");
        Check(!PetLook.Read(1,lynx.Pack(),out restored),"reject Lynx Point on another cat");
        for(int lang=0;lang<Locale.Count;lang++)
            Check(PartnerTitles.Print((int)lynx.Print,lang).Length>0,"Lynx Point label");
        using(var model=new Cat(2))
        foreach(double yaw in new[]{0.0,1.2})
        using(var before=AnimalBook.Portrait(model,Cat.Siamese,natural,yaw))
        using(var after=AnimalBook.Portrait(model,Cat.Siamese,lynx,yaw))
        {
            Check(before.Width==after.Width && before.Height==after.Height,"Lynx Point silhouette");
            int changed=0;
            for(int y=0;y<before.Height;y+=4)
            for(int x=0;x<before.Width;x+=4)
                if(after.GetPixel(x,y)!=before.GetPixel(x,y))changed++;
            Check(changed>100,"Lynx Point markings");
        }
    }
#endif
    public static void Verify()
    {
#if PAW_ANIMALS
        VerifyWhiteCat();
        VerifyLynxPoint();
#endif
        var list=Gallery();
        Check(list.Count==Cat.CoatCount+39,"gallery size");
        Check(Partner.New(0,Cat.RedPanda).Valid && Partner.New(0,Cat.Cameo).Valid &&
            !Partner.New(0,Cat.CoatCount).Valid,"companion range");
        var db=new Roster();
        var copy=new Roster();
        var unique=new HashSet<string>();
        var legacy=new Settings();
        Check(legacy.Parse("4,2,2,4,-611,305,1,0,0,0"),"legacy read");
        db.Import(6,1,1,legacy);
        Check(db.Current.Coat==6 && db.Slots[1].Id==0 && db.Slots[1].Pin.X==-611 && db.Levels[2]==2,"migration");
        foreach(var p in list)
        {
            Check(p.Valid && unique.Add(p.Serialize()),"selection "+p.Id);
            for(int lang=0;lang<Locale.Count;lang++)Check(new Words(lang).Name(p).Length>0,"missing label");
            var old=db.Current;
            db.Select(p);
            Check(db.HasPrevious && db.Previous.Equals(old),"undo");
            Check(copy.Parse(db.Serialize()) && copy.Current.Equals(p) && copy.Previous.Equals(old),"storage");
        }
        Check(!copy.Parse("2,3,0") && copy.Current.Group,"corrupt preferences");
        Check(Companions.Gesture(3,0,1)==Cue.Love && Companions.Gesture(4,0,1)==Cue.Cheer &&
            Companions.Gesture(4,0,5)==Cue.Wave && Companions.Gesture(1,0,1)==Cue.Pop &&
            Companions.Gesture(0,-120,1)==Cue.Tumble,"button mask");
        using(var sound=new Effects(true))
        {
            sound.SetVolume(35);
            double t=1;
            foreach(Cue cue in new[]{Cue.Pop,Cue.Love,Cue.Cheer,Cue.Tumble,Cue.None})sound.Doll(cue,t++);
            foreach(string cue in Effects.Extras)Check(sound.Tested.Contains(cue),"missing clip "+cue);
            sound.Tested.Clear();
            sound.Doll(Cue.Nap,t++);
            sound.SetVolume(0);
            sound.Doll(Cue.Pop,t++);
            Check(sound.Tested.Count==0,"silent modes");
        }
        var stage=new Companions();
        var pointer=new Vec(159,113);
        using(var image=new Bitmap(360,262))
        using(var g=Graphics.FromImage(image))
        using(var model=new Cat(2))
        {
            foreach(Partner role in list)
            {
                g.Clear(Color.Transparent);
                if(role.Kind==0)
                {
                    var save=g.Save();
                    g.TranslateTransform(180,188);
                    model.Draw(g,role.Id,Moves.Sit(.8,false),.8);
                    g.Restore(save);
                }
                else
                {
                    stage.Start(role,new RectangleF(0,0,360,262),1,pointer,true);
                    stage.React(4,0,pointer);
                    for(int i=0;i<20;i++)stage.Step(1.0/60,pointer,false);
                    stage.Draw(g,model);
                    Check(stage.Actors.Count==(role.Group?5:1),"actor count");
                }
                int painted=0;
                for(int x=1;x<360;x+=4)for(int y=1;y<262;y+=4)
                    if(image.GetPixel(x,y).A>=150)painted++;
                Check(painted>=44,"empty preview "+role.Serialize());
            }
        }
        foreach(float dpi in new[]{1f,1.5f,2f})
        {
            var work=new Rectangle(-1920,-200,1920,1080);
            var pin=Partner.New(2,40);
            pin.Spot=4;pin.Pin=new Point(-905,202);
            stage.Start(pin,work,dpi,pointer,false);
            Vec before=stage.Actors.Actor(2).Foot;
            stage.React(4,0,new Vec(-600,55));
            for(int i=0;i<240;i++)stage.Step(1.0/120,new Vec(900+i,200),true);
            for(int i=0;i<5;i++)
            {
                var actor=stage.Actors.Actor(i);
                Check(actor.Landings==1 && actor.Foot.X<0,"wave or negative screen");
            }
            Check((before-stage.Actors.Actor(2).Foot).Length<.01,"pinned drift");
        }
        foreach(int hz in new[]{30,60,120,160,200})VerifyPair(hz);
    }
    static void VerifyPair(int hz)
    {
        var show=new Companions();
        var pointer=new Vec(190,150);
        show.Start(Partner.New(3,0),new RectangleF(0,0,360,262),1,pointer,true);
        show.Demo(8,1);
        var cat=show.Duet.Cat;
        bool reversed=false,turnedBack=false,sawWalk=false;
        for(int i=0;i<10*hz;i++)
        {
            V before=cat.path.center;
            double oldYaw=cat.path.yaw;
            show.Step(1.0/hz,pointer,false);
            if(show.Duet.Lane<0)reversed=true;
            if(reversed && show.Duet.Lane>0)turnedBack=true;
            if(cat.state=="walk"||cat.state=="run")sawWalk=true;
            if(cat.state=="sit"||cat.state=="sleep")
                Check((cat.path.center-before).Length<.001 && Math.Abs(oldYaw-cat.path.yaw)<.001,"seated drift "+hz);
            var leader=show.Actors.Actor(0);
            double clearance=Math.Abs(leader.Foot.X-show.Duet.CatFoot.X)/show.Unit;
            Check(clearance>79 || leader.Rise>88,"duet clearance "+hz+" tick "+i);
        }
        Check(sawWalk && turnedBack && cat.state=="sit","duet rehearsal "+hz);
    }
}
