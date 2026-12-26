using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace Pocket
{
    // The small picker cells use a baked neutral pose to avoid instantiating 40 animated bodies.
    internal static class Shelf
    {
        public const int AllFive = 40;
        // IDs are stable artwork addresses, including two face plates. Only
        // the gallery order changes, so a saved ball or costume never shifts.
        public const int Count = 41;
        public const int Classic=0, StarEyes=2, ToothSmile=3, SproutCount=23;
        public static bool IsExpression(int id) { return id==StarEyes || id==ToothSmile; }
        public static int Character(int id) { return IsExpression(id) ? Classic : id; }
        public static int IdAt(bool balls,int position)
        {
            if(position<0 || position>=(balls?16:SproutCount)) throw new ArgumentOutOfRangeException("position");
            return balls ? Wardrobe.FirstBall+position : position<2 ? position : position+2;
        }
        public static int IndexOf(int id)
        {
            id=Character(id);
            return id>=Wardrobe.FirstBall ? id-Wardrobe.FirstBall : id<2 ? id : id-2;
        }
        public static readonly string[] Names = {"经典橙卜","蓝色梦想倔强卜","哇卜卜","露齿橙卜","K 歌之卜","约翰蓝龙卜卜","丘比粉龙卜卜","蜂狂世界蜜蜂卜卜","顽固追梦太空卜卜","福气满满卜卜","熊猫","醒狮","冬日出逃驯鹿","奇迹圣诞老人","心动姜至姜饼卜卜","圣诞卜卜树","雪人卜卜","派对帽","绅士礼帽","牛仔棒球帽","庆生蛋糕 · 2026","蛋糕盲盒 · 皇冠橙卜","蛋糕盲盒 · 倔强蓝卜","兔兔与卜卜的纯真拥抱","MOJO 糖葫芦","兽球 · 怪兽","冠球 · 冠佑","信球 · 阿信","玛球 · 玛莎","石球 · 石头","五球怪 · 信球示例","5555 · 石球示例","蓝恐龙","棕恐龙","棒棒棒球","菠萝油","知足球","马不停蹄","白马王子","圣诞夜惊魂","演唱会五球"};
        public static readonly string[] Labels = {"经典橙卜","倔强蓝卜","哇卜卜","露齿橙卜","K 歌之卜","约翰蓝龙","丘比粉龙","蜜蜂","太空","福气满满","熊猫","醒狮","驯鹿","圣诞老人","姜饼","圣诞树","雪人","派对帽","绅士礼帽","棒球帽","庆生蛋糕","皇冠橙卜","倔强蛋糕","纯真拥抱","糖葫芦","兽球","冠球","信球","玛球","石球","五球怪","5555","蓝恐龙","棕恐龙","棒棒棒球","菠萝油","知足球","马不停蹄","白马王子","圣诞夜惊魂","五球同台"};
        static readonly int[] tints = {
            0xf79342,0x8195d9,0xffaa43,0xf39146,0xe48141,0x50a3e0,0xee899d,0xe8ac3e,0x87a4bb,0xe5694b,
            0x80849b,0xe65647,0xa96848,0xeda16c,0xc2864f,0x30a588,0x75a2b7,0xffba58,0x968598,0x609bce,
            0xc87565,0xf7bb50,0x9a99d8,0xc6ae86,0x92ba76,
            0xef8866,0x7db9ed,0xe991b3,0xf1c451,0x8fcfa3,0xea92b1,0x90c8a5,0x8dafdd,0xc28d6e,0xeb895b,
            0xffbc60,0x738bb0,0xb38166,0xfb9aac,0xdb7060,0xc1a7d0
        };
        static Bitmap atlas;
        public static Color Tone(int id) { return PenKit.C(tints[id]); }
        static void Ensure()
        {
            if(atlas!=null) return;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Shelf.png"))
            {
                if(stream==null) throw new InvalidDataException("Missing Shelf.png");
                using(var png=new Bitmap(stream))
                {
                    if(png.Width!=1440 || png.Height!=2304) throw new InvalidDataException("Shelf.png layout");
                    atlas=png.Clone(new Rectangle(0,0,png.Width,png.Height),PixelFormat.Format32bppPArgb);
                }
            }
        }
        public static void Release() { if(atlas!=null) atlas.Dispose(); atlas=null; }
        public static void PaintExpression(Graphics g,int plate,double x,double y)
        {
            Ensure();
            // Crop just the printed face, without another body or a selection checkmark.
            const float size=24;
            var target=new RectangleF((float)x-size/2,(float)y-size/2,size,size);
            float cy=plate==StarEyes?112:102;
            var source=new RectangleF(plate*288+(90-40)*1.6f,(cy-40)*1.6f,128,128);
            var state=g.Save();
            using(var mask=new System.Drawing.Drawing2D.GraphicsPath())
            {
                mask.AddEllipse(target);
                g.SetClip(mask,System.Drawing.Drawing2D.CombineMode.Intersect);
                g.DrawImage(atlas,target,source,GraphicsUnit.Pixel);
            }
            g.Restore(state);
        }
        // scale specifies the extent of one square cell, centered on (x,y).
        public static void Paint(Graphics g,int id,double x,double y,double scale)
        {
            if(id<0 || id>=Count) throw new ArgumentOutOfRangeException("id");
            if(scale<=0) return;
            Ensure();
            if(id==AllFive)
            {
                for(int i=0;i<5;i++)
                    Paint(g,25+i,x+(i-2)*scale*.722,y-(i-2)*(i-2)*scale*.035,scale);
                return;
            }
            RectangleF dest = new RectangleF((float)(x-scale*.5),(float)(y-scale*.5),(float)scale,(float)scale);
            g.DrawImage(atlas,dest,new RectangleF(id%5*288,id/5*288,288,288),GraphicsUnit.Pixel);
        }
    }
}
