using System;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Pocket;

// One record for a single character, five consecutive records for a group.
// No managed references cross the ABI. All data is local to this request.
[InlineArray(65)]
internal struct LookBuffer
{
    int first;
}

internal static class NativeLook
{
    internal const int Width=13;
    internal static void Put(ref LookBuffer values,int slot,PetLook item)
    {
        int start=Width*slot;
        values[start]=(int)item.Print;
        values[start+1]=item.Long?1:0;
        values[start+2]=(int)item.Hat;
        values[start+3]=(int)item.Collar;
        for(int k=0;k<9;k++)values[start+4+k]=item[k];
    }
    internal static PetLook Read(in Tick q,int id,int slot=0)
    {
        if(!q.Has(Tick.CustomLook))return PetLook.Original(id);
        int start=Width*slot;
        var v=new PetLook {
            Print=(PrintType)q.Look[start], Long=q.Look[start+1]!=0,
            Hat=(HatType)q.Look[start+2], Collar=(CollarType)q.Look[start+3]
        };
        if(!Outfits.PrintAllowed(id,v.Print) || (uint)q.Look[start+1]>1 ||
           (v.Long && AnimalBook.Get(id)?.Ham==null) ||
           (uint)v.Hat>(int)HatType.Ribbon || (uint)v.Collar>(int)CollarType.Bandana)
            return PetLook.Original(id);
        for(int i=0;i<9;i++)
        {
            int c=q.Look[start+4+i];
            if(c!=0 && (uint)c>>24!=255)return PetLook.Original(id);
            v[i]=c;
        }
        return v;
    }
    internal static void Export(Utf8JsonWriter json,Partner p)
    {
        if(p.Group||p.Duo)return;
        int id=p.Figure?Outfits.Figure+p.Id:p.Id;
        PetLook original=PetLook.Original(id);
        var patterns=p.Figure?Outfits.Stickers:AnimalBook.Patterns(id);
        var buffer=new LookBuffer();
        Put(ref buffer,0,original);
        json.WriteStartObject(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        json.WriteStartArray("patterns");
        foreach(var item in patterns)json.WriteNumberValue((int)item);
        json.WriteEndArray();
        json.WriteBoolean("hair",AnimalBook.Get(id)?.Ham!=null);
        json.WriteStartArray("look");
        for(int i=0;i<Width;i++)json.WriteNumberValue(buffer[i]);
        json.WriteEndArray();
        json.WriteStartArray("palette");
        for(int k=0;k<9;k++)json.WriteNumberValue(original.Colour(id,k));
        json.WriteEndArray();
        // A pattern can supply its own base, points and ink. The editor
        // must show exactly the colour that the renderer uses after Reset.
        if(!p.Figure){
            json.WriteStartObject("patternPalettes");
            foreach(var item in patterns){
                if(CoatPattern.Resolve(id,item)==null)continue;
                var variant=original;
                variant.Print=item;
                json.WriteStartArray(((int)item).ToString(System.Globalization.CultureInfo.InvariantCulture));
                for(int k=0;k<9;k++)json.WriteNumberValue(variant.Colour(id,k));
                json.WriteEndArray();
            }
            json.WriteEndObject();
        }
        json.WriteStartArray("parts");
        for(int k=0;k<9;k++)if(!p.Figure||k==0||k>=6)json.WriteNumberValue(k);
        json.WriteEndArray();
        json.WriteEndObject();
    }
}
