#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Compare cached Studio shelf transitions against a fresh render. This is
// deliberately offline: no Start, visible window or user profile.
internal static class CardBrowserPerfChecks
{
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        string root=AppDomain.CurrentDomain.BaseDirectory;
        string folder=Path.Combine(root,"hover-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        PawCatalog.Publish(new CompanionLibrary(Path.Combine(root,"Companions")).Scan());
        Outfits.Load(folder);CardCloset.Live=new CardCloset(folder);
        var book=new CardBook(folder,new Random(41));
        foreach(var e in book.Entries){
            book.Cards.Add(e.Make(700+book.Cards.Count,book.Cards.Count+1,e.Global?0:e.Series));
            book.Known.Add(e.Plate);
        }
        book.WelcomeDone=true;
        using(var room=new CardRoom(book,false,0,0,CardCloset.Live)){
            room.JoinHome(null,Partner.New(Partner.Cat,0),true,null);
            room.CheckTilePatches();
        }
    }
}
internal sealed partial class CardRoom
{
    static byte[] ShelfBytes(Bitmap bitmap){
        var p=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),
            ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{
            var bytes=new byte[p.Stride*p.Height];
            Marshal.Copy(p.Scan0,bytes,0,bytes.Length);
            return bytes;
        }finally{bitmap.UnlockBits(p);}
    }
    internal void CheckTilePatches(){
        int n=0;
        var cached=new Stopwatch();var fresh=new Stopwatch();
        using(var image=new Bitmap(1080,720))
        using(var g=Graphics.FromImage(image)){
            foreach(int which in new[]{StudioIndex.Friends,StudioIndex.Style}){
                Drawer(which);slide=sideSlide=1;
                if(strip.Items.Count<CapacityHome)throw new Exception("Full browser fixture required");
                foreach(float zoom in new[]{.8f,1f,1.25f,1.5f,2f}){
                    over="";hits.Clear();BrowserLayer(g,zoom);
                    foreach(string target in new[]{"pick0","saveTile0","pick0","blank","pick1","pick6","pick19","saveTile19","pick12",""}){
                        over=target;hits.Clear();
                        cached.Start();BrowserLayer(g,zoom);cached.Stop();
                        var zones=hits.ToArray();var before=ShelfBytes(shelfImage);
                        hits.Clear();cachedEpoch=-1;
                        fresh.Start();BrowserLayer(g,zoom);fresh.Stop();
                        if(zones.Length!=hits.Count)throw new Exception("Hit count "+target);
                        for(int i=0;i<zones.Length;i++)
                            if(!zones[i].Equals(hits[i]))throw new Exception("Hit order "+target);
                        var after=ShelfBytes(shelfImage);
                        for(int i=0;i<after.Length;i++)
                            if(before[i]!=after[i])throw new Exception("Patch mismatch at "+zoom+"x "+target+
                                " pixel "+(i/4%shelfImage.Width)+","+(i/4/shelfImage.Width));
                        n++;
                    }
                }
            }
        }
        Console.WriteLine("PASS {0} hover transitions, exact pixels and hits. Cached {1}ms, full {2}ms",
            n,cached.ElapsedMilliseconds,fresh.ElapsedMilliseconds);
    }
}
#endif
