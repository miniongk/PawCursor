#if PAW_CARD_LAB
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

internal static class CardFileLockChecks
{
    static void Check(bool condition,string message){
        if(!condition)throw new InvalidOperationException(message);
    }
    static void Refused(Action write){
        try{write();}
        catch(IOException){return;}
        catch(UnauthorizedAccessException){return;}
        throw new InvalidOperationException("Write unexpectedly succeeded.");
    }
    static FileStream Lock(string file){
        return File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
    }
    static string[] Broken(string path){
        return Directory.GetFiles(Path.GetDirectoryName(path),Path.GetFileName(path)+".broken-*");
    }
    static CardBook Open(string dir){return new CardBook(dir,new Random(177));}
    static PetCard Dressed(int id){
        var look=Outfits.Saved[id];
        look.CardTrail=8;
        return PetCard.Native(id).Clothed(look);
    }
    static bool Worn(CardCloset closet,int id){return closet.Outfit(PetCard.Native(id)).CardTrail==8;}
    static void Closet(string dir,CardBook book){
        var file=Path.Combine(dir,"closet.v2");
        var good=new CardCloset(dir);
        good.Wear(Dressed(0));good.Wear(Dressed(1));
        var bytes=File.ReadAllBytes(file);
        CardCloset blocked,reopen;
        using(Lock(file)){
            blocked=new CardCloset(dir);
            reopen=new CardCloset(dir);
            Check(blocked.Damaged,"show the unreadable wardrobe notice");
            Refused(()=>blocked.Wear(Dressed(2)));
            Refused(()=>blocked.Clear());
            Refused(()=>good.Wear(Dressed(2)));
            Check(Worn(good,0)&&Worn(good,1)&&!Worn(good,2),"roll back failed wear");
        }
        Check(bytes.SequenceEqual(File.ReadAllBytes(file)),"blocked wardrobe changed");
        reopen.Current(book,0);
        Check(!reopen.Damaged&&Worn(reopen,0)&&Worn(reopen,1),"album did not retry wardrobe");
        blocked.Wear(Dressed(2));
        good=new CardCloset(dir);
        Check(Worn(good,0)&&Worn(good,1)&&Worn(good,2)&&Broken(file).Length==0,"wear replaced a valid wardrobe");

        var pet=book.Cards[0];
        good.Wear(pet);
        var role=Partner.New(Partner.Cat,pet.Id);
        using(Lock(file))good=new CardCloset(dir);
        good.Wear(PetCard.Native(pet.Id),true);
        Check(good.Swap(role)&&good.Current(book,pet.Id).Number==pet.Number,"reload before choosing the previous outfit");
        CardCloset.Live=good;
        string old=pet.Name;
        book.Edit(pet,false,"新名字");
        using(Lock(file))Refused(()=>good.Retitle(pet));
        Check(CardCloset.Name(role,"")==old,"failed rename leaked into memory");
        good.Retitle(pet);
        Check(CardCloset.Name(role,"")==pet.Name,"rename retry");
        CardCloset.Live=null;

        File.WriteAllText(file,"truncated");
        var invalid=new CardCloset(dir);
        Check(invalid.Damaged,"missed invalid wardrobe");
        invalid.Wear(Dressed(1));
        Check(!invalid.Damaged&&Worn(new CardCloset(dir),1)&&
            File.ReadAllText(Broken(file).Single())=="truncated","preserve genuinely damaged wardrobe");
    }
    static void Keep(CardSavedLooks store,CardBook book,int id){
        store.Keep(book,PetCard.Native(id),Outfits.Saved[id]);
    }
    static CardBook RollBack(string folder){
        File.WriteAllText(Path.Combine(folder,"album.v2"),"truncated");
        var book=Open(folder);
        Check(book.Recovered,"album backup not restored");
        return book;
    }
    static void RecoveredCloset(string root){
        string dir=Path.Combine(root,"hidden");
        var book=Open(dir);
        Check(book.Tear(0)&&book.Flip(2)&&book.Flip(4),"reveal trail and partner");
        var pet=book.Current(4);int id=pet.Id;
        var role=Partner.New(Partner.Cat,id);
        var closet=CardCloset.Live=new CardCloset(dir);
        var look=closet.Outfit(pet);look.CardTrail=8;
        closet.Wear(pet.Clothed(look));
        book=RollBack(dir);
        Check(book.Mask==4,"backup should predate the fifth reveal");
        closet.Reconcile(book);
        closet=CardCloset.Live=new CardCloset(dir);
        Check(!CardCloset.Overlay(id,Outfits.Saved[id])&&closet.Current(book,id).Number<0,
            "hidden partner remained active after restart");
        Check(book.Flip(4),"reveal again");
        pet=book.Current(4);
        Check(closet.Outfit(pet).Equals(look),"hidden wardrobe was erased");

        book.Edit(pet,true,"小满");closet.Wear(pet.Clothed(look));
        book.Edit(pet,false,"新名字");closet.Retitle(pet);
        book=RollBack(dir);
        string file=Path.Combine(dir,"closet.v2");
        using(Lock(file)){
            closet.Reconcile(book);
            Check(CardCloset.Name(role,"")=="小满","in-memory name disagrees with recovery");
        }
        closet.Reconcile(book);
        closet=CardCloset.Live=new CardCloset(dir);
        Check(CardCloset.Name(role,"")=="小满"&&closet.Current(book,id).Pinned&&
            closet.Outfit(book.Current(4)).Equals(look),"repaired name or individual lost on restart");

        // The same rig number can describe a different body in a restored
        // wardrobe. A numbered stock rabbit must not become a moon rabbit.
        var other=PetCard.Native(id);other.Number=book.Current(4).Number;
        var stock=Outfits.Saved[id];stock.Mark=look.Mark;
        closet.Wear(other.Clothed(stock));closet.Reconcile(book);
        Check(!CardCloset.Overlay(id,Outfits.Saved[id]),"reused number matched the wrong body");

        dir=Path.Combine(root,"pieces");book=Open(dir);
        Check(book.Tear(0)&&book.Flip(4)&&book.Flip(2),"reveal partner and trail");
        closet=CardCloset.Live=new CardCloset(dir);
        closet.Wear(Dressed(0));closet.Wear(Dressed(id));closet.Wear(book.Current(4),true);
        Check(CardCloset.PreviousName(role)!=null,"missing swap candidate");
        book=RollBack(dir);closet.Reconcile(book);
        closet=CardCloset.Live=new CardCloset(dir);
        Check(!book.Unlocked(RewardKind.Trail,8)&&!CardCloset.Overlay(0,Outfits.Saved[0])&&
            CardCloset.PreviousName(role)==null&&!closet.Swap(role),"locked item reached desktop or swap");
        Check(closet.Current(book,id)==book.Current(4)&&book.Flip(2)&&Worn(closet,0)&&Worn(closet,id),
            "recovery discarded an unlocked partner or the dormant pieces");
    }
    static void AbsentModel(string root){
        string dir=Path.Combine(root,"missing");
        var book=Open(dir);var closet=new CardCloset(dir);
        int id=Enumerable.Range(0,Cat.CoatCount).First(i=>PetLook.Preset(i).Hat!=HatType.None||
            PetLook.Preset(i).Collar!=CollarType.None);
        var clean=Outfits.Saved[id];
        Check(clean.Hat==HatType.None&&clean.Collar==CollarType.None,"inherited accessory on a plain coat");
        // Recreate an old unedited preset. A subsequent load should rebase
        // this one instead of charging a locked prize against the wardrobe.
        var previous=PetLook.Preset(id);
        Outfits.Saved[id]=previous;
        try{closet.Wear(PetCard.Native(id));}finally{Outfits.Saved[id]=clean;}
        string file=Path.Combine(dir,"closet.v2");
        closet.Reconcile(book);
        Check(new CardCloset(dir).Outfit(PetCard.Native(id)).Equals(clean),"old stock gear not migrated");
        // An explicitly customized native outfit keeps its accessories.
        var custom=previous;custom[0]=unchecked((int)0xffb58f73);
        Outfits.Saved[id]=custom;
        try{
            closet.Wear(PetCard.Native(id));
            byte[] own=File.ReadAllBytes(file);closet.Reconcile(book);
            Check(own.SequenceEqual(File.ReadAllBytes(file))&&closet.Outfit(PetCard.Native(id)).Equals(custom),
                "lost personal accessory or custom pigment");
        }finally{Outfits.Saved[id]=clean;}
        closet.Wear(PetCard.Native(id));
        byte[] before=File.ReadAllBytes(file);
        closet.Reconcile(book);
        Check(before.SequenceEqual(File.ReadAllBytes(file)),"native default required an item");
        // With the model absent the snapshot cannot be evaluated, even
        // though this particular trail is not in the recovered catalogue.
        closet.Wear(Dressed(id));
        var lines=File.ReadAllLines(file);
        var parts=lines[1].Split('|');
        parts[1]=Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("missing-companion"));
        lines[1]=string.Join("|",parts);
        File.WriteAllLines(file,lines);
        before=File.ReadAllBytes(file);
        new CardCloset(dir).Reconcile(book);
        Check(before.SequenceEqual(File.ReadAllBytes(file)),"temporary model absence changed the wardrobe");
    }
    static void Shelf(string dir,CardBook book){
        var file=Path.Combine(dir,"looks.v1");
        var store=new CardSavedLooks(dir);
        Check(!store.Unavailable&&!store.Recovered,"fresh shelf");
        Keep(store,book,0);Keep(store,book,1);
        var primary=File.ReadAllBytes(file);
        var previous=File.ReadAllBytes(file+".bak");
        CardSavedLooks blocked;
        using(Lock(file)){
            blocked=new CardSavedLooks(dir);
            Check(blocked.Unavailable&&!blocked.Recovered&&blocked.Items.Count==0,"used stale backup on sharing violation");
            Refused(()=>Keep(blocked,book,2));
            Refused(()=>store.Remove(0));
            Check(store.Items.Count==2&&store.Items[0].Key==Rewards.StockKey(1),"failed removal changed shelf");
        }
        Refused(()=>Keep(blocked,book,2));
        Check(primary.SequenceEqual(File.ReadAllBytes(file))&&previous.SequenceEqual(File.ReadAllBytes(file+".bak"))&&
            Broken(file).Length==0,"blocked shelf changed");
        store=new CardSavedLooks(dir);
        Check(!store.Unavailable&&!store.Recovered&&store.Items.Count==2,"reopen after unlock");
        Keep(store,book,2);
        Check(new CardSavedLooks(dir).Items.Count==3,"new recipe lost earlier looks");

        File.WriteAllText(file,"bad primary");
        using(Lock(file+".bak"))Check(new CardSavedLooks(dir).Unavailable,"locked backup");
        store=new CardSavedLooks(dir);
        Check(store.Recovered&&!store.Unavailable&&store.Items.Count==2,"backup recovery");
        store.Remove(0);
        Check(!store.Recovered&&File.ReadAllText(Broken(file).Single())=="bad primary","lost broken copy");
        File.Delete(file);
        store=new CardSavedLooks(dir);
        Check(store.Recovered&&!store.Unavailable&&store.Items.Count==2,"missing primary");
        File.WriteAllText(file,"bad");File.WriteAllText(file+".bak","bad");
        store=new CardSavedLooks(dir);
        Check(store.Unavailable&&!store.Recovered,"invalid pair");
        Refused(()=>Keep(store,book,1));
    }

    static CardBook Album(string dir){
        string file=Path.Combine(dir,"album.v2");
        var prior=Thread.CurrentThread.CurrentCulture;
        try{
            var custom=(CultureInfo)CultureInfo.InvariantCulture.Clone();
            custom.NumberFormat.NegativeSign="\u2212";
            Thread.CurrentThread.CurrentCulture=custom;
            Open(dir).Sound();
            Check(File.ReadAllLines(file)[0]=="PC02|-1|1|0|0"&&Open(dir).Silent,"idle mask used local negative sign");
            File.WriteAllText(file,"PC02|\u22121|1|0|0\n");
            Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
            Check(Open(dir).Silent,"old Unicode minus after locale change");
            custom.NumberFormat.NegativeSign="~";Thread.CurrentThread.CurrentCulture=custom;
            File.WriteAllText(file,"PC02|~1|1|0|0\n");
            Check(Open(dir).Silent,"old Windows custom minus");
            File.WriteAllText(file,"PC02|~2|1|0|0\n");
            bool invalid=false;
            try{Open(dir);}catch(InvalidDataException){invalid=true;}
            Check(invalid,"invalid mask accepted");
            File.Delete(file);
            var book=Open(dir);
            Check(book.Tear(0)&&book.Flip(0)&&book.Flip(3),"open pack");
            byte[] bytes=File.ReadAllBytes(file);
            using(Lock(file)){
                Refused(()=>Open(dir));
                Refused(()=>book.Flip(2));
                Check(book.Mask==9&&book.Seen==2,"failed flip changed visible cards");
            }
            Check(bytes.SequenceEqual(File.ReadAllBytes(file))&&Broken(file).Length==0,"locked album changed");
            File.WriteAllText(file,"");
            book=Open(dir);
            Check(book.Recovered&&book.Mask==1&&book.Seen==1&&Broken(file).Length==1,"truncated album recovery");
            for(int i=1;i<5;i++)Check(book.Flip(i),"resume after recovery");
            book.Collect();
            book=Open(dir);
            Check(!book.Recovered&&!book.Pending&&book.Seen==5,"collection did not survive restart");
            return book;
        }finally{Thread.CurrentThread.CurrentCulture=prior;}
    }
#if !PAW_PORTABLE
    static void PreparedFlips(string dir){
        var book=Open(dir);
        Check(book.Tear(0),"deal turn probes");
        string path=Path.Combine(dir,"album.v2");
        byte[] sealedFan=File.ReadAllBytes(path);
        int files=Directory.GetFiles(dir).Length;
        var cancel=new CardBook.FlipWrite(book,0);
        cancel.Cancel();
        Refused(()=>cancel.Commit(1));
        Check(book.Mask==0&&Open(dir).Mask==0,"unseen card was filed");

        var blocked=new CardBook.FlipWrite(book,2);
        using(Lock(path)){
            double t=0;
            bool failed=false;
            for(int n=0;n<1000&&!failed;n++){
                try{Check(!blocked.Commit(t),"locked flip succeeded");}
                catch(IOException){failed=true;}
                catch(UnauthorizedAccessException){failed=true;}
                if(!failed){Thread.Sleep(2);t+=.02;}
            }
            Check(failed&&book.Seen==0,"lock did not end with a retryable back");
        }
        blocked.Cancel();
        Check(File.ReadAllBytes(path).SequenceEqual(sealedFan),"failed turn changed disk");
        var stale=new CardBook.FlipWrite(book,1);
        book.Sound();
        Refused(()=>stale.Commit(0));stale.Cancel();
        Check(Open(dir).Silent&&book.Mask==0,"stale write replaced a newer edit");

        book.Want(book.Current(2).Plate);
        foreach(int i in new[]{2,1,4,3,0}){
            int previous=book.Mask;
            var write=new CardBook.FlipWrite(book,i);
            Check(Open(dir).Mask==previous&&!book.IsOpen(i),"early reveal");
            Check(SpinWait.SpinUntil(()=>write.Commit(1),3000),"write timeout");
            Refused(()=>write.Commit(2));
            var reopened=Open(dir);
            Check(reopened.Mask==book.Mask&&reopened.IsOpen(i)&&reopened.Wish==null&&reopened.Silent,
                "saved flip lost the card, wish or settings");
            Check(book.Known.Contains(book.Current(i).Plate),"missing live card");
            Check(File.ReadAllLines(path+".bak")[0].StartsWith("PC02|"+previous+"|"),"previous flip backup");
        }
        Check(!book.Pending&&Open(dir).Seen==5,"last card was not filed atomically");
        Check(SpinWait.SpinUntil(()=>Directory.GetFiles(dir).Length==files+1,3000),"abandoned temp");
    }
#endif
    static int Main(string[] args){
        var original=CardCloset.Live;
        try{
            if(args.Length!=1)throw new ArgumentException("CardFileLockChecks.exe <output directory>");
            string dir=Path.Combine(Path.GetFullPath(args[0]),"文件锁 checks "+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            Outfits.Load(dir);
#if !PAW_PORTABLE
            PreparedFlips(Path.Combine(dir,"prepared-turns"));
#endif
            var book=Album(dir);
            Closet(dir,book);
            Shelf(dir,book);
            RecoveredCloset(dir);
            AbsentModel(dir);
            Console.WriteLine("PASS restored names, hidden partners, locked pieces and absent models.");
            Console.WriteLine("PASS: album locale, lock rollback, wardrobe reload, saved looks and corruption recovery.");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{CardCloset.Live=original;}
    }
}
#endif
