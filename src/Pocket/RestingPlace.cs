using System;
using System.Drawing;

namespace Pocket
{
    // A bounded set of edge counts. Never pass actual screen pixels to the
    // animation loop. An absent or inconclusive map leaves geometry in charge.
    internal sealed class SpaceMap
    {
        public const int Columns=40, Rows=28, Tile=8;
        public const int Width=Columns*Tile, Height=Rows*Tile;
#if PAW_NATIVE_SCENE
        // The single-threaded native scene may replace the previous
        // sample once it has received a complete new table of scores.
        internal Rectangle Region;
#else
        public readonly Rectangle Region;
#endif
        public readonly byte[] Edges=new byte[Columns*Rows];
        public SpaceMap(Rectangle region){Region=region;}

        public double Cost(RectangleF box)
        {
            float dx=(float)Columns/Region.Width,dy=(float)Rows/Region.Height;
            int x0=(int)Math.Floor((box.Left-Region.Left)*dx);
            int x1=(int)Math.Ceiling((box.Right-Region.Left)*dx);
            int y0=(int)Math.Floor((box.Top-Region.Top)*dy);
            int y1=(int)Math.Ceiling((box.Bottom-Region.Top)*dy);
            int cells=Math.Max(1,(x1-x0)*(y1-y0)),sum=0,inside=0;
            for(int y=Math.Max(0,y0);y<Math.Min(Rows,y1);y++)
                for(int x=Math.Max(0,x0);x<Math.Min(Columns,x1);x++)
                {
                    inside++;
                    byte value=Edges[y*Columns+x];
                    // Unknown cells have no edge evidence.
                    if(value==255)continue;
                    sum+=value;
                }
            // A candidate outside the sampled patch is not evidence of
            // empty space. Missing coverage cannot outrank a known busy area.
            return (sum/100.0+cells-inside)/cells;
        }
    }

    // A goal is a ground contact, except for the duet whose handle is 44
    // model units above the ground. These bounds include ears and shadows.
    internal struct RestingPlace
    {
        readonly RectangleF work,caret;
        readonly Vec pointer,last;
        readonly double scale,half,head,sole,offset,inset,ceiling,floor,gap;
        readonly bool hasLast,menu,preferAbove,preferLeft;
        readonly SpaceMap map;
        double best,geometry,texture;
        Vec winner,nearest;

        public RestingPlace(Partner role, RectangleF work, Vec mouse, Vec last, bool hasLast,
            double scale, double u, int distance, bool preferAbove, bool menu, RectangleF caret, SpaceMap map)
        {
            this.work=work;this.pointer=mouse;this.last=last;this.hasLast=hasLast;
            this.scale=scale;this.preferAbove=preferAbove;
            this.menu=menu;this.caret=caret;this.map=map;
            bool cat=role.Kind==Partner.Cat, duo=role.Duo;
            preferLeft=cat && hasLast && last.X<mouse.X;
            half=(cat?64:duo?127:Wardrobe.Width(role.ArtId)*.5+7)*u;
            head=(cat?96:duo?105:Wardrobe.Height(role.ArtId)+6)*u;
            sole=(cat?13:duo?10:role.Group?14:7)*u;
            offset=duo?44*u:0;
            inset=Math.Max(half,(cat?94:duo?146:0)*u);
            ceiling=Math.Max(head+8*u,(duo?138:cat?113:role.Group?116:head/u+34)*u);
            floor=Math.Max(sole+6*u,(cat?34:duo?30:role.Group?24:15)*u);
            double margin=distance==2?105:distance==1?59:role.Size==2?31:27;
            // Near a top corner leave room for a toolbar or drop-down until
            // we have evidence of a free patch.
            if(map==null && mouse.Y<work.Top+74*scale &&
                Math.Min(mouse.X-work.Left,work.Right-mouse.X)<90*scale)margin=Math.Max(108,margin);
            gap=margin*scale;
            best=geometry=texture=double.PositiveInfinity;
            winner=nearest=mouse;
        }

        static double Fit(double x,double lo,double hi)
        {return lo>hi?(lo+hi)*.5:MathEx.Clamp(x,lo,hi);}

        public RectangleF Body(Vec handle)
        {
            return new RectangleF((float)(handle.X-half),(float)(handle.Y+offset-head),
                (float)(half*2),(float)(head+sole));
        }

        void Offer(double x,double y,double bias)
        {
            Vec p=new Vec(Fit(x,work.Left+inset,work.Right-inset),
                Fit(y,work.Top+ceiling,work.Bottom-floor)-offset);
            RectangleF b=Body(p);
            double dx=Math.Max(0,Math.Max(pointer.X-b.Right,b.Left-pointer.X));
            double dy=Math.Max(0,Math.Max(pointer.Y-b.Bottom,b.Top-pointer.Y));
            double edge=Math.Sqrt(dx*dx+dy*dy);
            double cost=bias+Math.Abs(edge-gap)/scale*.30;
            if(edge<gap-1)cost+=(gap-edge)/scale*3;
            if(edge<18*scale)cost+=1200;
            if(dy<18*scale && dx<190*scale)cost+=135;
            if(preferAbove!=(b.Bottom<=pointer.Y))cost+=9;
            if(menu && dx<237*scale && b.Bottom>pointer.Y-4*scale && b.Top<pointer.Y+217*scale)
                cost+=750;
            if(caret.Height>0 && b.Right>caret.Left-212*scale && b.Left<caret.Right+156*scale &&
                b.Bottom>caret.Top-19*scale && b.Top<caret.Bottom+84*scale)cost+=610;
            if(hasLast)
            {
                double walk=(p-last).Length/scale;
                cost+=Math.Min(10,walk*.025);
                if(map!=null && walk<15)cost-=10;
            }
            if(cost<geometry){geometry=cost;nearest=p;}
            double density=0;
            if(map!=null)
            {
                b.Inflate((float)(5*scale),(float)(5*scale));
                density=map.Cost(b);
                cost+=density*285;
            }
            if(cost<best){best=cost;winner=p;texture=density;}
        }

        public Vec Find()
        {
            // Keep the face just to one side, leaving the line under the
            // pointer legible. Favour a short step over changing sides.
            // When both sides are free, approach from the near side. That
            // leaves the pointer in front of the paws after a running jump.
            double lean=Math.Min(half*.60,51*scale)*(preferLeft?-1:1);
            for(int i=0;i<2;i++)
            {
                bool high=i==0;
                double y=pointer.Y+(high?-gap-sole:gap+head);
                Offer(pointer.X+lean,y,0);
                Offer(pointer.X-lean,y,3);
                if(map==null && caret.Height==0)continue;
                for(int side=-1;side<=1;side+=2)
                {
                    Offer(pointer.X+side*(half+9*scale),y,5);
                    Offer(pointer.X+side*(half+66*scale),y,8);
                    Offer(pointer.X+side*lean,y+(high?-1:1)*54*scale,12);
                }
                Offer(pointer.X,y,2);
            }
            // If a menu, caret or a small screen leaves no clear vertical
            // space, the sides are still preferable to the click target.
            for(int s=-1;s<=1;s+=2)
                Offer(pointer.X+s*(half+258*scale),pointer.Y+head*.45,20);
            if(hasLast && map!=null)Offer(last.X,last.Y+offset,1);
            // Textured photos and full spreadsheets often have no clear
            // spot. Stay near the pointer instead of chasing random patches.
            return texture>.45?nearest:winner;
        }
    }
}
