using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using Pocket;

sealed partial class StudioWindow
{
    Color paper,panel,muted,line,peach,accent,accentInk,ink,soft,green,warning;
    readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    readonly Bitmap[] heads=new Bitmap[12];
    readonly StringFormat centered=new StringFormat(StringFormatFlags.NoWrap) { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center, Trimming=StringTrimming.EllipsisCharacter };
    readonly StringFormat start=new StringFormat(StringFormatFlags.NoWrap) { Alignment=StringAlignment.Near, LineAlignment=StringAlignment.Center, Trimming=StringTrimming.EllipsisCharacter };
    bool recording;
    static Color C(int rgb){return PenKit.C(rgb);}
    static RectangleF R(float x,float y,float w,float h){return new RectangleF(x,y,w,h);}
    static void SetQuality(Graphics g)
    {
        PenKit.Quality(g);
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    }
    void Colors(bool d)
    {
        dark=d;
        paper=C(d?0x202329:0xfffefd);
        panel=C(d?0x2f333b:0xf4f3f0);
        muted=C(d?0xb5becd:0x606b7a);
        line=C(d?0x434953:0xe6e4df);
        ink=C(d?0xf6f6fb:0x202c3d);
        soft=C(d?0x282c34:0xffffff);
        peach=C(d?0x49332b:0xfff5eb);
        accent=C(d?0xf58140:0xea641d);
        accentInk=C(d?0xffb680:0xb9470f);
        green=C(d?0x71d6b3:0x268467);
        warning=C(d?0xff9c8f:0xb53a2c);
    }
    Font TypeFace(float size,bool bold)
    {
        int key=(int)Math.Round(size*2)+ (bold?1000:0)+current.Lang*2000;
        Font font;
        if(!fonts.TryGetValue(key,out font))
        {
            string face=current.Lang==2?"Segoe UI":current.Lang==3?"Yu Gothic UI":current.Lang==4?"Malgun Gothic":"Microsoft YaHei UI";
            fonts[key]=font=new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        return font;
    }
    void Write(Graphics g,string str,RectangleF r,float size,Color color,bool bold=false,bool left=false)
    {
        if(String.IsNullOrEmpty(str))return;
        Font f=TypeFace(size,bold);
        if(str.Length>3)
        {
            float width=g.MeasureString(str,f,1000,centered).Width;
            if(width>r.Width && size>10)f=TypeFace((float)Math.Max(10,Math.Floor(size*2*r.Width/width)/2),bold);
        }
        using(var brush=new SolidBrush(color))g.DrawString(str,f,brush,r,left?start:centered);
    }
    void DisposeArt()
    {
        foreach(var b in heads)if(b!=null)b.Dispose();
        Array.Clear(heads,0,heads.Length);
        foreach(var f in fonts.Values)f.Dispose();
        fonts.Clear();
        centered.Dispose(); start.Dispose();
    }
    void Portrait(Graphics g,int coat,RectangleF box)
    {
        if(heads[coat]==null)
        {
            using(var stream=typeof(StudioWindow).Assembly.GetManifestResourceStream("cat"+coat+".png"))
            using(var src=new Bitmap(stream))
                heads[coat]=src.Clone(new Rectangle(0,0,src.Width,src.Height),PixelFormat.Format32bppPArgb);
        }
        g.DrawImage(heads[coat],box);
    }
    static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static void FillRound(Graphics g, RectangleF r, float radius, Color fill, Color border, float penW)
    {
        using (var path = RoundedRect(r, radius))
        {
            if (fill.A > 0) using (var br = new SolidBrush(fill)) g.FillPath(br, path);
            if (border.A > 0 && penW > 0) using (var pn = new Pen(border, penW)) g.DrawPath(pn, path);
        }
    }

    static void DrawPawIcon(Graphics g, float x, float y, Color ink, float scale)
    {
        using (var br = new SolidBrush(ink))
        {
            g.FillEllipse(br, x - 4.8f * scale, y - 0.6f * scale, 9.6f * scale, 7.0f * scale);
            g.FillEllipse(br, x - 6.8f * scale, y - 5.6f * scale, 3.4f * scale, 4.0f * scale);
            g.FillEllipse(br, x - 1.8f * scale, y - 7.6f * scale, 3.6f * scale, 4.2f * scale);
            g.FillEllipse(br, x + 3.2f * scale, y - 5.6f * scale, 3.4f * scale, 4.0f * scale);
        }
    }

    void AddZone(RectangleF r, string tag, int index)
    {
        if(recording)zones.Add(new HitZone { Rect = r, Tag = tag, Index = index });
    }

    bool IsHover(string tag, int index)
    {
        return hoverTag == tag && hoverIndex == index;
    }

    void Divider(Graphics g,float x1,float y,float x2)
    {
        using(var pen=new Pen(line))g.DrawLine(pen,x1,y,x2,y);
    }
    static void Dot(Graphics g,float cx,float cy,float radius,Color color)
    {
        using(var b=new SolidBrush(color))g.FillEllipse(b,cx-radius,cy-radius,2*radius,2*radius);
    }
    void Check(Graphics g,float x,float y)
    {
        Dot(g,x,y,8,accent);
        using(var pen=new Pen(Color.White,1.75f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
            g.DrawLines(pen,new[]{new PointF(x-3.4f,y),new PointF(x-.6f,y+2.6f),new PointF(x+3.6f,y-3.1f)});
    }
    void Btn(Graphics g,RectangleF r,string label,string tag,int id,bool on=false,float size=13,bool flat=false)
    {
        bool hover=IsHover(tag,id);
        if(on || hover || !flat)
            FillRound(g,r,9,on || hover?peach:soft,on?accent:hover?accent:line,on?1.55f:1);
        Write(g,label,r,size,on||hover?accentInk:ink,on||hover);
        AddZone(r,tag,id);
    }
    void Bar(Graphics g,RectangleF r,string[] labels,int active,string tag,float fs)
    {
        FillRound(g,r,12,panel,Color.Transparent,0);
        float w=(r.Width-6)/labels.Length;
        for(int i=0;i<labels.Length;i++)
        {
            var chip=R(r.Left+3+i*w,r.Top+3,w,r.Height-6);
            if(i==active)
            {
                var shadow=chip;shadow.Offset(0,1.4f);
                FillRound(g,shadow,9,Color.FromArgb(20,0,0,0),Color.Transparent,0);
                FillRound(g,chip,9,soft,Color.Transparent,0);
            }
            else if(IsHover(tag,i)) FillRound(g,chip,9,peach,Color.Transparent,0);
            Write(g,labels[i],chip,fs,i==active?accentInk:ink,true);
            AddZone(chip,tag,i);
        }
    }
    void Header(Graphics g)
    {
        Divider(g,0,TitleH,LogicalW);
        FillRound(g,R(24,15,32,32),10,accent,Color.Transparent,0);
        DrawPawIcon(g,40,32,Color.White,1.42f);
        Write(g,"PawCursor Studio",R(64,0,176,62),18,ink,true,true);
        var key=R(241,19,57,24);
        FillRound(g,key,6,panel,line,1);
        Write(g,"Alt + P",key,11.5f,muted,true);
        if(current.Legacy)
            Btn(g,R(332,14,275,34),words.OldLive,"legacy",0,true,12);
        else
        {
            Dot(g,355,31,3.7f,current.Paused?accent:green);
            Write(g,(current.Paused?words.Paused:words.Live)+"   "+words.Name(Book.Current),R(367,10,230,42),13,ink,true,true);
        }
        if(Book.HasPrevious && (current.ArtReady || Book.Previous.Kind==0))
            Btn(g,R(611,14,199,34),words.Switch+"  "+words.Name(Book.Previous),"previous",0,false,12);
        Btn(g,R(823,14,91,34),current.Paused?words.Resume:words.Pause,"pause",0,current.Paused,12.5f);
        RectangleF close=R(928,14,34,34);
        if(IsHover("hide",0))FillRound(g,close,9,panel,Color.Transparent,0);
        using(var pen=new Pen(IsHover("hide",0)?warning:muted,1.75f){StartCap=LineCap.Round,EndCap=LineCap.Round})
        {
            g.DrawLine(pen,939,25,951,37);g.DrawLine(pen,939,37,951,25);
        }
        AddZone(close,"hide",0);
    }
    float KittenZoom {get{return Selection.Size==0?1.16f:Selection.Size==1?1.38f:1.56f;}}
    void PaintActors(Graphics g)
    {
        if(previewCat==null)previewCat=new Cat(3);
        if(family==0)
        {
            float u=KittenZoom;
            // Keep true ground motion on the stage. Compress the very last
            // few pixels of travel at the edges, never translate a seated pose.
            float x=Stage.Width*.5f+(float)(64*Math.Tanh((previewKitten.x-Stage.Width*.5)/64));
            float y=Stage.Height*.791f+(float)(8*Math.Tanh((previewKitten.y-Stage.Height*.791)/8));
            g.TranslateTransform(x,y);
            g.ScaleTransform(u,u);
            previewCat.Draw(g,Selection.Id,previewKitten.pose,now);
        }
        else cast.Draw(g,previewCat);
    }
    void PaintStage(Graphics g,bool full)
    {
        var shape=R(24,82,LeftW,377);
        var before=g.Save();
        using(var path=RoundedRect(shape,20))
        {
            g.SetClip(path,CombineMode.Intersect);
            bool cool=family==Partner.Balls;
            using(var wash=new LinearGradientBrush(shape,C(dark?0x373238:cool?0xf2f8ff:0xfff6e9),C(dark?0x3e3028:cool?0xe4ecff:0xffeace),55f))
                g.FillRectangle(wash,shape);
            for(int y=0;y<12;y++)
            {
                int alpha=(int)(32*Math.Sin(y*Math.PI/12));
                using(var brush=new SolidBrush(Color.FromArgb(alpha,dark?Color.White:cool?C(0x7693b6):C(0xc68146))))
                    for(int x=0;x<22;x++)g.FillEllipse(brush,32+17*x,244+y*17,2,2);
            }
            var inner=g.Save();
            g.SetClip(Stage,CombineMode.Intersect);
            g.TranslateTransform(Stage.X,Stage.Y);
            PaintActors(g);
            g.Restore(inner);
            {
                if(full)AddZone(Stage,"stage",0);
                Dot(g,45,105,3,accentInk);
                Write(g,currentActionLabel!=""?currentActionLabel:words.Preview,R(54,91,162,26),12,accentInk,true,true);
                var sound=R(266,91,106,27);
                int level=VolLevels[Book.Levels[family]];
                bool off=Book.Muted || current.Paused || level==0;
                FillRound(g,sound,13,IsHover("audio",0)?soft:Color.FromArgb(dark?32:170,Color.White),Color.Transparent,0);
                float sx=281;
                using(var pen=new Pen(off?muted:green,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                {
                    for(int i=0;i<5;i++)
                    {
                        int height=off?1:i==2?6:Math.Abs(i-2)==1?3:1;
                        g.DrawLine(pen,sx+i*3.35f,104.5f-height,sx+i*3.35f,104.5f+height);
                    }
                    if(off)g.DrawLine(pen,sx,111,sx+14,98);
                }
                Write(g,off?Loc.Mute:level+"%",R(301,91,62,27),12,off?muted:ink,true);
                if(full)AddZone(sound,"audio",0);
                if(!full) {g.Restore(before);return;}
                Write(g,words.Name(Selection),R(39,370,332,36),21,ink,true);
                if(family==1 && Selection.Id==0)
                {
                    string[] text={words.Normal,words.Moves[6],words.Moves[7]};
                    for(int i=0;i<3;i++)
                    {
                        int idx=i==0?10:5+i;
                        var expr=R(77+86*i,413,84,30);
                        bool on=activeExpression==idx;
                        if(IsHover("move",idx)||on)FillRound(g,expr,15,soft,Color.Transparent,0);
                        Write(g,text[i],expr,12,on?ink:muted,on);
                        AddZone(expr,"move",idx);
                    }
                }
                else
                {
                    string label=family==0?words.CatHint:family==3?words.PairTip:Selection.Group?words.GroupTip:words.Help;
                    Write(g,label,R(36,409,338,31),12.5f,muted);
                }
            }
        }
        g.Restore(before);
    }
    void LeftColumn(Graphics g)
    {
        PaintStage(g,true);
        for(int i=0;i<3;i++)
        {
            int id=family==0?(i==2?12:i):i==2?(Selection.Group?4:3):i;
            string tag=family==0?"cat":"move";
            RectangleF box=R(24+i*122,473,118,59);
            bool hover=IsHover(tag,id);
            if(hover) FillRound(g,box,12,peach,Color.Transparent,0);
            if(i>0)using(var p=new Pen(line))g.DrawLine(p,box.X-2,484,box.X-2,521);
            Write(g,family==0?words.Quick+(i+1):words.Keys[i],R(box.X,476,box.Width,20),11.5f,muted);
            Write(g,family==0?Loc.QuickChips[i]:words.Moves[id],R(box.X,496,box.Width,30),14,hover?accentInk:ink,true);
            AddZone(box,tag,id);
        }
        bool pending=!Book.Current.Equals(Selection);
        var apply=R(24,548,LeftW,50);
        FillRound(g,apply,14,IsHover("apply",0)?C(0xc5490d):C(0xdf5813),Color.Transparent,0);
        Write(g,pending?words.Select:words.Close,apply,15,Color.White,true);
        using(var p=new Pen(Color.White,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        {
            g.DrawLine(p,346,573,362,573);g.DrawLine(p,356,567,362,573);g.DrawLine(p,356,579,362,573);
        }
        AddZone(apply,"apply",0);
        string note=!current.Saved?words.SaveError:!current.ArtReady?words.Missing:current.Legacy?words.OldHint:
            !current.HasKey?words.LostKey:current.Paused?words.Paused:pending?words.Pending:words.Applied;
        Write(g,note,R(24,604,LeftW,31),12,!current.Saved || !current.ArtReady?warning:muted);
    }
    public void RenderTo(Graphics g,bool darkMode,bool recordZones)
    {
        recording=recordZones;
        if(recording)zones.Clear();
        if(stageReset)StepPreview(.016);
        Colors(darkMode); SetQuality(g);
        using(var brush=new SolidBrush(paper))g.FillRectangle(brush,0,0,LogicalW,LogicalH);
        Header(g); LeftColumn(g);
        Bar(g,R(Rx,82,Rw,43),new[]{words.Partners,words.Pointer,words.Actions,words.Settings},activeTab,"tab",14);
        switch(activeTab)
        {
            case 0: Gallery(g);break;
            case 1: Toys(g);break;
            case 2: Actions(g);break;
            case 3: Options(g);break;
        }
    }
}
