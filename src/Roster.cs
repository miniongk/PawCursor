using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Globalization;
using Pocket;

// Artwork addresses stay stable. Expression plates 2 and 3 are never selectable roles.
internal struct Partner : IEquatable<Partner>
{
    public const int Cat=0, Bubu=1, Balls=2, Pair=3;
    public int Kind, Id, Size, Spot; // -1 follows, 0..3 corners, 4 custom point
    public Point Pin;
    public bool Figure { get { return Kind==Bubu || Kind==Balls; } }
    public bool Group { get { return Kind==Balls && Id==Shelf.AllFive; } }
    public bool Fixed { get { return Figure && Spot>=0; } }
    public bool Duo { get { return Kind==Pair; } }
    public int ArtId { get { return Figure?Id:Shelf.Classic; } }
    public int Coat { get { return Kind==Cat?Id:6; } }
    public float CatScale { get { return Size==0?.70f:Size==1?1.16f:1.54f; } }
    public float DollScale { get { return Size==0?.78f:Size==1?1.1f:1.52f; } }
    public static Partner New(int kind,int id)
    {
        return new Partner {Kind=kind,Id=id,Size=1,Spot=-1};
    }
    public bool Valid
    {
        get
        {
            if(Kind<Cat||Kind>Pair||Size<0||Size>2||Spot< -1||Spot>4||(!Figure&&Spot!=-1))return false;
            if(Math.Abs((long)Pin.X)>1000000||Math.Abs((long)Pin.Y)>1000000)return false;
            switch(Kind)
            {
                case Cat:return Id>=0&&Id<12;
                case Bubu:return Id>=0&&Id<25&&!Shelf.IsExpression(Id);
                case Balls:return Id>=25&&Id<=40;
                default:return Id==0;
            }
        }
    }
    public bool Equals(Partner b)
    {
        return Kind==b.Kind&&Id==b.Id&&Size==b.Size&&Spot==b.Spot&&(Spot<0||Pin==b.Pin);
    }
    public string Serialize()
    {
        return string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5}",Kind,Id,Size,Spot,Pin.X,Pin.Y);
    }
    public static bool TryRead(string line,out Partner role)
    {
        role=new Partner();
        int[] v;
        if(!Roster.Decode(line,6,out v))return false;
        role=new Partner{Kind=v[0],Id=v[1],Size=v[2],Spot=v[3],Pin=new Point(v[4],v[5])};
        if(role.Kind==Bubu)role.Id=Shelf.Character(role.Id);
        return role.Valid;
    }
}

internal sealed class Roster
{
    public readonly Partner[] Slots={
        Partner.New(Partner.Cat,0),Partner.New(Partner.Bubu,0),
        Partner.New(Partner.Balls,40),Partner.New(Partner.Pair,0)
    };
    public readonly int[] Levels={2,0,0,0};
    public int Active;
    public Partner Previous;
    public bool HasPrevious, Muted;
    public Partner Current { get {return Slots[Active];} }
    public void Select(Partner next)
    {
        if(!next.Valid)throw new ArgumentException("Invalid partner");
        if(Current.Equals(next))return;
        Previous=Current;
        HasPrevious=true;
        Active=next.Kind;
        Slots[Active]=next;
    }
    public void Import(int coat,int size,int volume,Settings live)
    {
        Slots[0]=Partner.New(0,coat);Slots[0].Size=size;
        Levels[0]=volume;
        if(live==null)return;
        int family=live.Figure<25?1:2;
        for(int k=1;k<4;k++) {
            Levels[k]=live.Mute?0:2;
            if(k==3)continue;
            Slots[k].Size=live.Size;
            Slots[k].Spot=live.Follow?-1:live.Corner;
            Slots[k].Pin=live.Location;
        }
        Slots[family].Id=Shelf.Character(live.Figure);
    }
    public static bool Decode(string s,int n,out int[] values)
    {
        values=new int[n];
        if(String.IsNullOrEmpty(s)||s.Length>256)return false;
        string[] parts=s.Split(',');
        if(parts.Length!=n)return false;
        for(int i=0;i<n;i++)
            if(!Int32.TryParse(parts[i],NumberStyles.Integer,CultureInfo.InvariantCulture,out values[i]))return false;
        return true;
    }
    public string Serialize()
    {
        var b=new StringBuilder();
        b.AppendLine(String.Join(",",2,Active,Muted?1:0,Levels[0],Levels[1],Levels[2],Levels[3]));
        foreach(Partner role in Slots)b.AppendLine(role.Serialize());
        if(HasPrevious)b.AppendLine(Previous.Serialize());
        return b.ToString();
    }
    public bool Parse(string text)
    {
        if(String.IsNullOrEmpty(text)||text.Length>1024)return false;
        string[] lines=text.TrimEnd().Replace("\r","").Split('\n');
        int[] header;
        if(lines.Length<5||lines.Length>6||!Decode(lines[0],7,out header)||header[0]!=2||
           header[1]<0||header[1]>3||header[2]<0||header[2]>1)return false;
        var roles=new Partner[4];
        for(int i=0;i<4;i++)
            if(!Partner.TryRead(lines[i+1],out roles[i])||roles[i].Kind!=i||header[i+3]<0||header[i+3]>4)return false;
        Partner prev=new Partner();
        if(lines.Length==6&&!Partner.TryRead(lines[5],out prev))return false;
        Array.Copy(roles,Slots,4);
        Array.Copy(header,3,Levels,0,4);
        Active=header[1];Muted=header[2]!=0;
        Previous=prev;HasPrevious=lines.Length==6&&!Current.Equals(prev);
        return true;
    }
    public static void AtomicWrite(string file,string text)
    {
        string dir=Path.GetDirectoryName(file);
        Directory.CreateDirectory(dir);
        string temp=Path.Combine(dir,Path.GetRandomFileName());
        try{
            File.WriteAllText(temp,text,new UTF8Encoding(false));
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
}
