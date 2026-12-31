#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Pocket;

// Reuse the click-through, non-activating partner layer. The layer exists
// only for the lifetime of a visible line, never when the feature is off.
internal sealed class TalkBubble : IDisposable
{
    readonly Overlay layer=new Overlay();
    readonly string line;
    Size size;
    Point position;
    float dpi;
    byte opacity;

    internal TalkBubble(string text){line=text;layer.Text="PawCursor Talk";}

    internal static Point Place(Rectangle work,Size need,Point head,Point pointer,int margin){
        int left=work.Left+4, top=work.Top+4;
        int right=Math.Max(left,work.Right-4-need.Width);
        int bottom=Math.Max(top,work.Bottom-4-need.Height);
        int x=Math.Max(left,Math.Min(right,head.X-need.Width/2));
        int y=head.Y-margin-need.Height;
        if(y<top)y=head.Y+margin*8;
        y=Math.Max(top,Math.Min(bottom,y));
        var safe=new Rectangle(x,y,need.Width,need.Height);
        safe.Inflate(margin,margin);
        if(safe.Contains(pointer)){
            int before=pointer.X-need.Width-margin*2,after=pointer.X+margin*2;
            if(before>=left)x=before;
            else if(after<=right)x=after;
            else if(pointer.Y-need.Height-margin*2>=top)y=pointer.Y-need.Height-margin*2;
            else y=Math.Min(bottom,pointer.Y+margin*2);
        }
        return new Point(x,y);
    }

    internal bool ShowAt(Point head,Point pointer,Rectangle work,float scale,byte alpha,bool exclude){
        bool fresh=dpi!=scale;
        if(fresh){
            dpi=scale;
            using(var font=Font())
            using(var bmp=new Bitmap(1,1))
            using(var g=Graphics.FromImage(bmp)){
                SizeF text=g.MeasureString(line,font,(int)Math.Round(268*dpi));
                size=new Size((int)Math.Ceiling(Math.Max(72*dpi,text.Width+30*dpi)),
                              (int)Math.Ceiling(Math.Max(38*dpi,text.Height+20*dpi)));
            }
            layer.SetCapture(exclude);
            if(exclude&&!layer.Excluded)return false;
        }
        Point at=Place(work,size,head,pointer,(int)Math.Round(10*dpi));
        if(fresh||position!=at||opacity!=alpha){
            layer.PlaceTalk(at,size,alpha,fresh?(Action<Graphics>)Paint:null);
            position=at;opacity=alpha;
        }
        return !exclude||layer.Excluded;
    }

    Font Font(){return new Font("Microsoft YaHei UI",13f*dpi,FontStyle.Bold,GraphicsUnit.Pixel);}
    void Paint(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        float pad=dpi;
        var box=new RectangleF(pad,pad,size.Width-2*pad,size.Height-2*pad);
        using(var path=Round(box,14*dpi))
        using(var fill=new SolidBrush(Color.FromArgb(250,255,250,241)))
        using(var pen=new Pen(Color.FromArgb(207,222,183,146),dpi))
        using(var font=Font())
        using(var text=new SolidBrush(Color.FromArgb(61,45,34)))
        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
            g.FillPath(fill,path);
            g.DrawPath(pen,path);
            g.DrawString(line,font,text,box,format);
        }
    }
    static GraphicsPath Round(RectangleF r,float radius){
        var path=new GraphicsPath();
        float d=radius*2;
        path.AddArc(r.X,r.Y,d,d,180,90);
        path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    public void Dispose(){layer.Dispose();}
}
#endif
