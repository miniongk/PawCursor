#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

internal sealed partial class Cat
{
    V cubFleckA,cubFleckB;

    // A pair of motes lift from actual animated jewels or plume tips.
    // The solid model keeps its visual priority over the translucent pass.
    void CubAura(Graphics g)
    {
        if(CardReduced || look.CardAura!=0 || cubWake<.2 || p.spinner+p.call+p.snooze>.15)return;
        for(int i=0;i<2;i++){
            double u=Ease.Fraction(cubTime*(myth==CardMyths.Phoenix?.72:.51)+.48*i);
            double fade=cubWake*Ease.Window(u,0,.29,.55,1);
            if(fade<.04)continue;
            V q=i==0?cubFleckA:cubFleckB;
            q+=Axes.Camera.up*(5+13*u)+V.X*((i==0?1:-1)*(2.7+2.95*Math.Sin(u*6.6)));
            int x=(int)((q.x+X0)*samples),y=(int)((q.y+Y0)*samples);
            if(x<0||y<0||x>=Width*samples||y>=Height*samples)continue;
            x-=cropLeft;y-=cropTop;
            if((uint)x<(uint)w&&(uint)y<(uint)h&&parts[y*w+x]!=0)continue;
            float cx=(float)q.x,cy=(float)q.y;
            float r=(float)(1.32+1.88*fade);
            int rgb=myth==CardMyths.Fox?0xef749e:myth==CardMyths.Qilin?0x19b78c:
                myth==CardMyths.Dragon?0x2dd6ec:myth==CardMyths.Phoenix?0xff9135:
                myth==CardMyths.Tiger?0x50c1ff:myth==CardMyths.Tortoise?0x2bc8b1:
                myth==CardMyths.Pegasus?(i==0?0x41c6d9:0xe27db6):
                myth==CardMyths.Baku?0xab85fa:myth==CardMyths.Baize?0x24be9b:
                myth==CardMyths.SunCrow?0xff7645:myth==CardMyths.CloudWhale?0x5ca7ff:
                myth==CardMyths.Blossom?0xff6b9c:myth==CardMyths.Griffin?0x1fb394:
                myth==CardMyths.Mushroom?0xffcf32:myth==CardMyths.Snail?0x3bcfbe:
                myth==CardMyths.FrostDeer?0x4dcaff:myth==CardMyths.Sapling?0x41bc5d:
                myth==CardMyths.Magma?0xff6629:myth==CardMyths.Crane?0xe25f8b:
                myth==CardMyths.Teapot?0x49b6bd:myth==CardMyths.Merling?(i==0?0x58e8e1:0xe98fe5):
                myth==CardMyths.KunPeng&&cubShow<.47?0x52e9d8:
                myth==CardMyths.LionDance&&i==1?0xf74326:
                myth==CardMyths.Yeti?0x78c8ec:myth==CardMyths.Genie?(i==0?0xffcf4f:0x4ac6de):
                myth==CardMyths.Ember?(i==0?0xff8425:0xff4b31):
                myth==CardMyths.Kappa?0x43c0dc:myth==CardMyths.Opera?(i==1?0xe13552:0x24bbaf):0xffbc34;
            Color ink=Color.FromArgb((int)(222*fade),Color.FromArgb(RGB(rgb)));
            using(var halo=new SolidBrush(Color.FromArgb((int)(46*fade),ink)))
                g.FillEllipse(halo,cx-r*1.67f,cy-r*1.67f,r*3.34f,r*3.34f);
            using(var b=new SolidBrush(ink)){
                if(myth==CardMyths.Tiger||myth==CardMyths.FrostDeer||myth==CardMyths.Yeti){
                    // One path keeps all three strokes equally translucent
                    // where they meet, even beside the top of the screen.
                    using(var edge=new Pen(ink,1.12f))
                    using(var crystal=new GraphicsPath()){
                        for(int k=0;k<3;k++){
                            double angle=k*Math.PI/3+u*2.35;
                            float dx=(float)Math.Cos(angle)*r*1.29f,dy=(float)Math.Sin(angle)*r*1.29f;
                            crystal.StartFigure();
                            crystal.AddLine(cx-dx,cy-dy,cx+dx,cy+dy);
                        }
                        g.DrawPath(edge,crystal);
                    }
                }else if(myth==CardMyths.Dragon||myth==CardMyths.Tortoise||myth==CardMyths.CloudWhale||myth==CardMyths.Snail||
                    myth==CardMyths.Merling||myth==CardMyths.Kappa||myth==CardMyths.KunPeng&&cubShow<.47){
                    using(var edge=new Pen(ink,1.08f))g.DrawEllipse(edge,cx-r,cy-r,r*2,r*2);
                    g.FillEllipse(b,cx-r*.52f,cy-r*.51f,r*.73f,r*.73f);
                }else if(myth==CardMyths.Fox||myth==CardMyths.Qilin||myth==CardMyths.Phoenix||
                    myth==CardMyths.Ember||myth==CardMyths.SunCrow||myth==CardMyths.Blossom){
                    var state=g.Save();
                    g.TranslateTransform(cx,cy);
                    g.RotateTransform((float)(myth==CardMyths.Phoenix?11:-83+u*155+i*94));
                    g.FillEllipse(b,-r*.54f,-r*1.19f,r*1.08f,r*2.17f);
                    if(myth==CardMyths.Fox)g.FillEllipse(b,-r*.93f,-r*.58f,r*1.25f,r*1.47f);
                    g.Restore(state);
                }else{
                    g.FillPolygon(b,new[]{new PointF(cx,cy-r*1.58f),new PointF(cx+.33f*r,cy-.31f*r),
                        new PointF(cx+r*1.22f,cy),new PointF(cx+r*.33f,cy+.31f*r),
                        new PointF(cx,cy+r*1.58f),new PointF(cx-.33f*r,cy+.31f*r),
                        new PointF(cx-r*1.22f,cy),new PointF(cx-.33f*r,cy-.31f*r)});
                }
            }
        }
    }
}
#endif
