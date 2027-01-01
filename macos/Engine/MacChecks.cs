using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Pocket;
using SkiaSharp;

// Exercise the actual BGRA transfer path in addition to the shared model
// checks. No system windows, audio devices or saved preferences are touched.
internal static unsafe class MacChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidDataException("Frame: " + message);
    }

    static int VerifyFrame(in Tick q, in ImagePlane f, bool inspectAll)
    {
        Check(f.Pixels!=0 && f.PixelWidth>0 && f.PixelHeight>0 &&
              f.Stride>=f.PixelWidth*4 && f.Stride%4==0, "buffer layout");
        Check(double.IsFinite(f.Left+f.Top), "invalid origin or opacity");
        Check(Math.Abs(f.PixelWidth-q.Scale*f.Width)<.01 && Math.Abs(f.PixelHeight-q.Scale*f.Height)<.01,
            "point to pixel mapping");
        if (q.Has(Tick.Stage))
            Check(f.Width==q.Width && f.Height==q.Height && f.Left==0 && f.Top==0, "stage bounds");
        else
            Check(f.Width<1152 && f.Height<880, $"excessive overlay size {q.Kind}/{q.Id} {f.Width}x{f.Height} at {f.Left},{f.Top}");
        int n=inspectAll ? 1 : 3;
        int clear=0, solid=0, allowed=50, l=f.PixelWidth, r=-1, t=f.PixelHeight, b=-1;
        for (int y=0;y<f.PixelHeight;y+=n)
        {
            byte* row=(byte*)f.Pixels+y*f.Stride;
            for (int x=0;x<f.PixelWidth;x+=n)
            {
                byte* p=row+4*x;
                int a=p[3];
                if (p[0]>a || p[1]>a || p[2]>a) throw new InvalidDataException("Non-premultiplied BGRA");
                if (a==0) clear++;
                if (a>180) solid++;
                if (a>allowed) { l=Math.Min(x,l); r=Math.Max(x,r); t=Math.Min(y,t); b=Math.Max(y,b); }
            }
        }
        Check(clear>30 && solid>16, $"empty or opaque {q.Kind}/{q.Id}");
        return Math.Min(Math.Min(l,f.PixelWidth-1-r),Math.Min(t,f.PixelHeight-1-b));
    }

    static Tick Query(Partner p, bool stage, int size, int scale) => new Tick {
        Kind=p.Kind, Id=p.Id, Size=size, Spot=-1, Volume=35, Delta=1.0/60,
        Width=stage ? 356 : 1920, Height=stage ? 287 : 1080, Scale=scale,
        X=stage ? 182 : 960, Y=stage ? 175 : 540, Flags=Tick.Reset | (stage ? Tick.Stage : 0)
    };

    static uint Signature(nint pixels,int bytes)
    {
        uint code=2166136261;
        foreach(byte part in new ReadOnlySpan<byte>((void*)pixels,bytes))
            code=unchecked((code^part)*16777619);
        return code;
    }
    static uint Image(Simulation sim,in Tick q)
    {
        var plane=sim.Render(q).Front;
        return Signature(plane.Pixels,plane.PixelHeight*plane.Stride);
    }
    static void CheckBuffers()
    {
        using var source=new Bitmap(8,6);
        source.SetPixel(3,2,Color.Coral);
        using (var borrowed=source.BorrowImage())
        using (var view=borrowed.PeekPixels())
            Check(view.GetPixels()==source.Pixels,"synchronous draw copied the source");
        using var png=source.Native.Encode(SKEncodedImageFormat.Png,100);
        using var stream=png.AsStream();
        using var decoded=new Bitmap(stream);
        var bounds=new Rectangle(0,0,8,6);
        using var atlas=decoded.Clone(bounds,PixelFormat.Format32bppPArgb);
        Check(decoded.Pixels==atlas.Pixels,"duplicate decoded atlas");
        using(var g=Graphics.FromImage(decoded))g.Clear(Color.Black);
        Check(decoded.Pixels!=atlas.Pixels&&decoded.GetPixel(3,2).ToArgb()==Color.Black.ToArgb()&&
            atlas.GetPixel(3,2).ToArgb()==Color.Coral.ToArgb(),"atlas write isolation");
        using var tile=atlas.Clone(new Rectangle(3,2,2,2),PixelFormat.Format32bppPArgb);
        Check(tile.Native.RowBytes==8&&tile.GetPixel(0,0).ToArgb()==Color.Coral.ToArgb(),
            "cropped atlas stride");
        using var scene=new Simulation();
        foreach(var actor in new[]{Partner.New(Partner.Bubu,4),Partner.New(Partner.Bubu,5),Partner.New(Partner.Cat,0)})
        {
            var q=Query(actor,false,1,1);q.Volume=0;
            scene.Advance(q);scene.Render(q);
            Check((Wardrobe.CachedBody(4)!=null)==(actor.Id==4)&&
                (Wardrobe.CachedBody(5)!=null)==(actor.Id==5),"inactive figure retained");
        }
    }
#if PAW_CARD_LAB
    internal static void CheckSiameseLooks()
    {
        using var scene=new Simulation();
        foreach(bool stage in new[]{true,false})
        foreach(var print in new[]{PrintType.Natural,PrintType.LynxPoint})
        {
            var q=Query(Partner.New(Partner.Cat,Cat.Siamese),stage,1,2);
            q.Flags|=Tick.CustomLook;
            q.Volume=0;
            var initial=PetLook.Original(Cat.Siamese);
            initial.Print=print;
            NativeLook.Put(ref q.Look,0,initial);
            scene.Advance(q);
            uint plain=Image(scene,q);
            Check(Image(scene,q)==plain,"stable pose for colour comparison");
            initial.Collar=CollarType.Scarf;
            NativeLook.Put(ref q.Look,0,initial);
            uint scarf=Image(scene,q);
            Check(scarf!=plain,"Siamese neckwear "+print+" stage="+stage);
            foreach(int index in new[]{0,1,2,3,4,5,7,8}){
                // Plain coats have no extra print ink to edit.
                if(index==8 && print==PrintType.Natural)continue;
                var tint=initial;
                tint[index]=unchecked((int)0xff336699);
                NativeLook.Put(ref q.Look,0,tint);
                uint changed=Image(scene,q);
                Check(scene.Wearing.Equals(tint),"draft overwritten by a previous look");
                Check(changed!=scarf,$"colour ignored: stage={stage} {print} part={index}");
            }
            NativeLook.Put(ref q.Look,0,initial);
            Check(Image(scene,q)==scarf,"return to the same saved colours");
            // An already visible editor must also respond before another motion step.
            var saved=initial;
            saved[0]=unchecked((int)0xff996644);
            saved[7]=unchecked((int)0xff416987);
            NativeLook.Put(ref q.Look,0,saved);
            var preview=Image(scene,q);
            Check(preview!=scarf,"two simultaneous colour edits");
            q.Flags&=~Tick.Reset;
            scene.Advance(q);
            scene.Render(q);
            Check(scene.Wearing.Equals(saved),"edited colours lost on the next frame");
        }
        Console.WriteLine("PASS Siamese & lynx point: preview and desktop body, markings, neckwear and reset");
    }
#endif

    static uint Sample(in DisplayFrame frame)
    {
        Check((frame.Sounds & ~Effects.StopFlag)==Effects.WaveFlag &&
            frame.Wav!=0 && frame.WavLength>64,"missing WAV");
        var pcm=new ReadOnlySpan<byte>((void*)frame.Wav,frame.WavLength);
        Check(pcm[..4].SequenceEqual("RIFF"u8) && pcm[8..12].SequenceEqual("WAVE"u8)
            && BitConverter.ToInt16(pcm[20..])==1 && BitConverter.ToInt16(pcm[22..])==1
            && BitConverter.ToInt32(pcm[24..])==24000 && BitConverter.ToInt16(pcm[34..])==16
            && BitConverter.ToInt32(pcm[40..])==pcm.Length-44
            && pcm[44..].IndexOfAnyExcept((byte)0)>=0,"invalid native PCM");
        return Signature(frame.Wav,frame.WavLength);
    }
    static void NativeProfiles(List<Partner> list)
    {
        using var sim=new Simulation();
        var calls=new HashSet<uint>();
        int styles=0;
        foreach(var p in list)
        {
            var q=Query(p,true,1,1);
            q.Action=99;
            sim.Advance(q);
            var frame=sim.Render(q);
            uint call=Sample(frame);
            if(p.Kind==Partner.Cat)Check(calls.Add(call),"duplicate animal voice "+p.Id);
            var repeat=sim.Render(q);
            Check(repeat.Sounds==0 && repeat.Wav==0 && repeat.WavLength==0,"stale voice");
            q.Volume=100;
            q.Flags &= ~Tick.Reset;
            sim.Advance(q);
            Check(Sample(sim.Render(q))==call,"host gain applied twice");
            q.Volume=0;
            sim.Advance(q);
            var silent=sim.Render(q);
            Check((silent.Sounds&~Effects.StopFlag)==0 && silent.Wav==0 && silent.WavLength==0,"mute");
            if(p.Duo)continue;
            q.Action=0;
            uint original=Image(sim,q);
            if(p.Kind==Partner.Cat)
            {
                q.Flags|=Tick.HideOutline;
                Check(Image(sim,q)!=original,"unchanged outline "+p.Id);
                q.Flags&=~Tick.HideOutline;
            }
            q.Flags|=Tick.CustomLook;
            uint previous=original;
            for(int n=0;n<(p.Group?5:1);n++)
            {
                int id=p.Figure?Outfits.Figure+(p.Group?25+n:p.Id):p.Id;
                var item=PetLook.Original(id);
                item[0]=unchecked((int)0xffad36dd);
                item.Hat=HatType.Knit;item.Collar=CollarType.Scarf;
                item.Print=(p.Figure?Outfits.Stickers:AnimalBook.Patterns(id))[^1];
                if(AnimalBook.Get(id)?.Ham!=null)item.Long=!item.Long;
                NativeLook.Put(ref q.Look,n,item);
                Check(NativeLook.Read(q,id,n).Equals(item),"look transport "+id);
                uint adjusted=Image(sim,q);
                Check(adjusted!=previous,"unchanged appearance "+id);
                previous=adjusted;
                styles++;
            }
            q.Flags&=~Tick.CustomLook;
            Check(Image(sim,q)==original,"style leaked into next render "+p.Kind+"/"+p.Id);
        }
        Check(calls.Count==Cat.CoatCount,"incomplete voice bank");
        Console.WriteLine($"Native: {calls.Count} animal calls, {list.Count} sound checks, {styles} looks, outfit reset and outlines OK.");
    }

    public static void Verify(bool thorough=false)
    {
        Tick packet=default;
        DisplayFrame output=default;
        Check(sizeof(Tick)==384 && sizeof(ImagePlane)==56 && sizeof(DisplayFrame)==160 &&
            (byte*)&packet.Look-(byte*)&packet==120 && (byte*)&output.Wav-(byte*)&output==144,
            "interop sizes and offsets");
        CheckBuffers();
        CompanionChecks.Verify();
        var list=FusionChecks.Gallery();
        list.Add(Partner.New(Partner.Pair,0));
        NativeProfiles(list);
        using var sim=new Simulation();
        int count=0, audio=0;
        var clipped = new HashSet<string>();
        void Frame(Tick q)
        {
            sim.Advance(q);
            var frame=sim.Render(q);
            audio |= sim.LastEvents;
            if((frame.Sounds&Effects.WaveFlag)!=0)Sample(frame);
            else Check(frame.Wav==0 && frame.WavLength==0,"non-event playback");
            Check(frame.Alpha==1,"opacity");
            int margin=VerifyFrame(q,frame.Front,thorough);
            bool split=q.Kind==Partner.Pair && !q.Has(Tick.Stage);
            Check((frame.Back.Pixels!=0)==split, "wrong number of layers");
            if (split) margin=Math.Min(margin,VerifyFrame(q,frame.Back,thorough));
            if (margin==0) clipped.Add($"{q.Kind}/{q.Id}, size={q.Size}, stage={q.Has(Tick.Stage)}, pose={sim.State}");
            count++;
        }
        foreach (var p in list)
        {
            foreach (bool stage in new[]{true,false})
            {
                for (int size=thorough ? 0 : 1; size<=(thorough ? 2 : 1); size++)
                {
                    var q=Query(p,stage,size,(p.Id%2==0 || p.Group) ? 2 : 1);
                    Frame(q);
                    q.Flags &= ~Tick.Reset;
                    q.Buttons=p.Kind==0 ? 3 : 4;
                    sim.Advance(q);
                    q.Buttons=0;
                    for (int k=0;k<14;k++) sim.Advance(q);
                    Frame(q);
                    if (!stage && p.Figure && (p.Id==0 || p.Group))
                    {
                        for (int place=0;place<5;place++)
                        {
                            q.Spot=place; q.PinX=231; q.PinY=156;
                            Frame(q);
                            var pos=sim.Foot;
                            q.X=1710; q.Y=900;
                            for (int i=0;i<16;i++) sim.Advance(q);
                            Check((sim.Foot-pos).Length<1, "pinned actor moved");
                        }
                    }
                }
            }
        }
        Check((audio & (1<<4))!=0 && (audio & (1<<15))!=0,"missing click and wave audio");
        // Sweep opposite edges of a large screen. This catches accidental
        // allocations spanning both the cursor and a still-moving actor.
        foreach (var p in new[]{list[0],list[^2],list[^1]})
        {
            var q=Query(p,false,2,2);
            q.Width=6016; q.Height=3384;
            Frame(q);
            q.Flags=0;
            for (int i=0;i<180;i++)
            {
                q.X=(i/57)%2==0 ? 10:6006;
                q.Y=(i/34)%2==0 ? 15:3360;
                if (i%17==0) Frame(q); else sim.Advance(q);
            }
        }
        if (thorough)
        {
            // Exercise every animal body plan through the real native input
            // path, including a non-default outfit at maximum size.
            var actors=new List<Partner>{list[0],list[Cat.RedPanda],list[Cat.Cameo],
                list[Cat.CoatCount],list[^2],list[^1]};
            var tested=new HashSet<string>();
            for(int id=AnimalBook.First;id<Cat.CoatCount;id++)
                if(tested.Add(AnimalBook.LineKey(id)))actors.Add(list[id]);
            foreach (var p in actors)
            {
                for (int action=1;action<=(p.Kind==0 ? Simulation.Moves.Length : 11);action++)
                {
                    foreach (bool stage in new[]{true,false})
                    {
                        var q=Query(p,stage,2,1);
                        bool outfit=p.Kind==Partner.Cat && p.Id>=AnimalBook.First;
                        if(outfit)
                        {
                            var style=PetLook.Original(p.Id);
                            style.Hat=HatType.Knit;
                            style.Collar=CollarType.Scarf;
                            NativeLook.Put(ref q.Look,0,style);
                            q.Flags|=Tick.CustomLook;
                        }
                        Frame(q);
                        q.Flags &= ~Tick.Reset;
                        audio=0;
                        for (int i=0;i<170;i++)
                        {
                            q.Action=i==4 ? action : 0;
                            if (i%(outfit?31:9)==0) Frame(q); else sim.Advance(q);
                        }
                        if (p.Kind==Partner.Cat && Simulation.Moves[action-1]=="meow")
                        {
                            int expected=Cat.UsesChirp(p.Id) ? 2 : 1;
                            Check((audio & 3)==expected, $"wrong call cue for {p.Id}, stage={stage}");
                        }
                    }
                }
            }
        }
        Check(clipped.Count==0, "cropped edges: "+string.Join(" | ",clipped));
        Console.WriteLine($"Renderer: {count} BGRA frames, {list.Count} selections, Retina scaling, pins and pointer jumps OK.");
    }
}
