using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Pocket;

// This probe is compiled separately by check.py. It opens no desktop window,
// plays no audio and does not read preferences.
sealed partial class Effects
{
    internal void CheckBanks(int volume)
    {
        SetVolume(volume);
        foreach(var key in Names)LoadSource(key);
        foreach(var key in Extras)LoadSource(key);
        foreach(var clip in players.OrderBy(p=>p.Key))
            MediaChecks.Hash(volume+"-base-"+clip.Key,clip.Value);
        foreach(var role in FusionChecks.Gallery().Concat(new[]{Partner.New(Partner.Pair,0)}))
        {
            ChooseVoice(role.Kind,role.Id);
            foreach(var clip in players.OrderBy(p=>p.Key))
                if(clip.Key.StartsWith("@"))
                    MediaChecks.Hash(volume+"-"+role.Kind+"-"+role.Id+"-"+clip.Key,clip.Value);
        }
    }
}

sealed partial class StudioWindow
{
    internal void CheckPortrait(Graphics g,int id)
    {
        Portrait(g,id,new RectangleF(0,0,144,144));
    }
}

internal static class MediaChecks
{
    static void Require(bool ok,string label)
    {
        if(!ok) throw new InvalidDataException(label);
    }

    internal static void Hash(string tag,byte[] bytes)
    {
        using(var sha=SHA256.Create())
            Console.WriteLine(tag+" "+Convert.ToBase64String(sha.ComputeHash(bytes)));
    }

    static void Images(bool includeShelf)
    {
        Cat.BodyOutline=true;
        using(var image=new Bitmap(144,144))
        using(var g=Graphics.FromImage(image))
        using(var window=new StudioWindow())
        for(int i=0;i<(includeShelf?55:14);i++)
        {
            g.Clear(Color.Transparent);
            if(i<14)window.CheckPortrait(g,i);
            else Shelf.Paint(g,i-14,72,72,140);
            int visible=0;
            for(int x=1;x<144;x+=4)for(int y=1;y<144;y+=4)
                if(image.GetPixel(x,y).A!=0)visible++;
            Require(visible>30,"Blank image "+i);
            using(var stream=new MemoryStream())
            {
                image.Save(stream,ImageFormat.Png);
                Hash("image-"+i,stream.ToArray());
            }
        }
    }

#if PAW_SPLIT
    static void Fault(string pack,string expected)
    {
        bool rejected=false;
        try { MediaStore.VerifyAll(); }
        catch(InvalidDataException e)
        {
            rejected=e.Message.Contains(pack) && e.Message.Contains(expected);
        }
        Require(rejected,"Pack validation failed to diagnose "+pack);
        Require(DesktopCat.HasArtwork()==(pack!="pocket.pawbase"),"Wrong artwork availability");
        if(pack=="portraits.pawbase")
        {
            // A bad first or last entry must not invalidate the healthy middle.
            if(expected=="SHA-256")
                using(var input=MediaStore.Open("cat1.png"))Require(input.Length>0,"Lost intact portrait");
            Images(false);
        }
        if(pack=="effects.pawbase" || pack=="voices.pawbase")
            using(var effects=new Effects(true))effects.CheckBanks(65);
    }
#endif

    [STAThread] public static int Main(string[] args)
    {
        try
        {
            var names=typeof(MediaChecks).Assembly.GetManifestResourceNames();
#if PAW_SPLIT
            if(args[0]=="--fault"){Fault(args[1],args[2]);return 0;}
            MediaStore.VerifyAll();
            Require(names.Length==0,"Unexpected embedded resources");
#endif
            foreach(string source in args)
            {
                string name=Path.GetFileName(source);
#if PAW_SPLIT
                using(var input=MediaStore.Open(name))
#else
                Require(names.Contains(name),"Missing embedded reference "+name);
                using(var input=typeof(MediaChecks).Assembly.GetManifestResourceStream(name))
#endif
                using(var reader=new BinaryReader(input))
                {
                    Require(input.CanSeek && !input.CanWrite,"Wrong stream mode "+name);
                    var bytes=reader.ReadBytes((int)input.Length);
                    Require(File.ReadAllBytes(source).SequenceEqual(bytes),"Raw mismatch "+name);
                    Hash(name,bytes);
                }
            }
            Require(DesktopCat.HasArtwork(),"Missing artwork");
            FusionChecks.Verify();
            Images(true);
            using(var effects=new Effects(true))
                foreach(int volume in new[]{15,35,65,100})effects.CheckBanks(volume);
#if PAW_SPLIT
            Require(MediaStore.LastError=="",MediaStore.LastError);
            foreach(string key in new[]{null,"","../Parts.bin","CAT0.PNG","cat0.png:alt","cat0.png\0"})
            {
                bool rejected=false;
                try { using(var input=MediaStore.Open(key)) { } }
                catch(InvalidDataException e) { rejected=e.Message.Contains("Unknown built-in media key"); }
                Require(rejected,"Unexpected lookup for unknown key");
            }
#endif
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
