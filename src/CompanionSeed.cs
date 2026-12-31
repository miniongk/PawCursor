#if PAW_PACKS
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Legacy IDs are an immutable ABI. This file is generated from validated recipes
// and pinned at build time. The program never loads code from a content package.
internal static class CompanionSeed
{
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    internal static string Text(BinaryReader input)
    {
        int size=input.ReadByte();
        byte[] data=input.ReadBytes(size);
        if(data.Length!=size)throw new EndOfStreamException();
        return Utf8.GetString(data);
    }
    internal static T Tag<T>(BinaryReader input) where T:struct
    {
        T value;
        if(!Enum.TryParse<T>(Text(input),true,out value)||!Enum.IsDefined(typeof(T),value))
            throw new InvalidDataException("Unsupported companion parameter.");
        return value;
    }
    internal static Patch[] Marks(BinaryReader reader)
    {
        var a=new Patch[reader.ReadByte()];
        for(int j=0;j<a.Length;j++)a[j]=new Patch(reader.ReadDouble(),reader.ReadDouble(),
            reader.ReadDouble(),reader.ReadDouble(),reader.ReadDouble(),reader.ReadByte());
        return a;
    }
    internal static void Palette(BinaryReader r, Creature c)
    {
        c.Coat=r.ReadInt32();c.Cream=r.ReadInt32();c.Ink=r.ReadInt32();
        c.Detail=r.ReadInt32();c.Inner=r.ReadInt32();c.Iris=r.ReadInt32();
        c.Accent=r.ReadInt32();c.Edge=r.ReadInt32();c.Sole=r.ReadInt32();
    }
    internal static void Shape(BinaryReader r,Creature c)
    {
        c.Length=r.ReadDouble();c.Fluff=r.ReadDouble();c.Bands=r.ReadDouble();c.Ear=r.ReadDouble();
        c.Spread=r.ReadDouble();c.Step=r.ReadDouble();c.Dash=r.ReadDouble();c.Drop=r.ReadDouble();
        c.Cheek=r.ReadDouble();c.Wag=r.ReadDouble();c.Eye=r.ReadDouble();c.Socks=r.ReadDouble();
        c.Bounce=r.ReadDouble();c.Nose=r.ReadDouble();
    }
    static Creature ReadRow(BinaryReader r)
    {
        var c=new Creature{Kind=Text(r),Label=Text(r),English=Text(r),Group=Text(r),
            Zh=Text(r),En=Text(r),Voice=Text(r),Layout=Tag<SurfaceLayout>(r),
            DefaultPrint=Tag<PrintType>(r),Hat=Tag<HatType>(r),Collar=Tag<CollarType>(r),Stock=Tag<HamCoat>(r)};
        c.Designs=new PrintType[1+r.ReadByte()];
        for(int i=1;i<c.Designs.Length;i++)c.Designs[i]=Tag<PrintType>(r);
        c.Plush=r.ReadBoolean();
        if(r.ReadBoolean())c.Ham=new HamsterShape(Text(r),Text(r),Text(r),Tag<HamSize>(r),
            r.ReadDouble(),r.ReadDouble(),r.ReadDouble(),r.ReadDouble(),r.ReadDouble());
        c.Gait=Tag<GaitType>(r);c.Ears=Tag<EarsType>(r);c.Mask=Tag<MaskType>(r);
        c.Muzzle=Tag<MuzzleType>(r);c.Tail=Tag<TailType>(r);c.Wear=Tag<WearType>(r);
        Shape(r,c);Palette(r,c);c.Marks=Marks(r);
        return c;
    }
    internal static Creature[] Read()
    {
        string file=Path.Combine(MediaStore.Root,"animals.pawbase");
#if PAW_NATIVE_SCENE
        using(var stream=SceneSeed.Open(file))
        {
#else
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create())
        {
            if(stream.Length!=AnimalBook.BaseBytes ||
                BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=AnimalBook.BaseHash)
                throw new InvalidDataException("Content/animals.pawbase · 数据不完整，请重新解压原始安装包。");
            stream.Position=0;
#endif
            using(var r=new BinaryReader(stream,Utf8))
            {
                if(Utf8.GetString(r.ReadBytes(8))!="PAWBASE1"||r.ReadInt32()!=AnimalBook.Builtins)
                    throw new InvalidDataException("Wrong base catalogue.");
                var items=new Creature[AnimalBook.Builtins];
                for(int i=0;i<items.Length;i++)items[i]=ReadRow(r);
                if(stream.Position!=stream.Length)throw new InvalidDataException();
                return items;
            }
        }
    }
}
#endif
