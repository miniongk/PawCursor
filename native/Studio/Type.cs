using System;
using SkiaSharp;
using System.IO;
using System.Text;
namespace System.Drawing
{
    internal enum FontStyle { Regular=0,Bold=1,Italic=2 }
    internal sealed class Font:IDisposable
    {
        // Only Studio and the delivery notification use type on the UI
        // thread. Do not keep the embedded typeface alive on the desktop.
        static SKTypeface standard,emoji;
        static bool triedEmoji;
        static SKTypeface Face(bool symbol){
            if(symbol){
                if(!triedEmoji){emoji=SKFontManager.Default.MatchCharacter(0x1f436);triedEmoji=true;}
                if(emoji!=null)return emoji;
            }
            return standard??=StudioFace();
        }
        internal static void ReleaseFaces(){
            if(standard==null&&!triedEmoji)return;
            standard?.Dispose();standard=null;
            emoji?.Dispose();emoji=null;triedEmoji=false;
            SKGraphics.PurgeFontCache();
        }
        static SKTypeface StudioFace(){
            using var src=typeof(Font).Assembly.GetManifestResourceStream("Studio.UI.ttf")??throw new InvalidDataException("Studio UI typeface missing");
            using var data=SKData.Create(src);
            return SKTypeface.FromData(data)??throw new InvalidDataException("Studio typeface");
        }
        internal readonly SKFont Native;
        SKFont fallback;
        internal SKFont Select(string text){
            if(Native.ContainsGlyphs(text))return Native;
            if(fallback!=null&&fallback.ContainsGlyphs(text))return fallback;
            foreach(var c in text.EnumerateRunes()){
                if(Native.GetGlyph(c.Value)!=0||c.Value==0xfe0f)continue;
                using var face=SKFontManager.Default.MatchCharacter(c.Value);
                if(face!=null){
                    fallback?.Dispose();fallback=Make(face,Size,Bold);
                    return fallback;
                }
                break;
            }
            return Native;
        }
        static SKFont Make(SKTypeface face,float size,bool bold)=>new(face,size){
            Edging=SKFontEdging.Antialias,Subpixel=true,Embolden=bold,Hinting=SKFontHinting.Slight
        };
        internal string Name{get;}
        internal float Size{get;}
        internal bool Bold{get;}
        internal Font(string name,float size,GraphicsUnit unit):this(name,size,FontStyle.Regular,unit){}
        internal Font(string name,float size,FontStyle style,GraphicsUnit unit){
            Name=name;Size=size;Bold=(style&FontStyle.Bold)!=0;
            Native=Make(Face(name=="Segoe UI Emoji"),size,Bold);
        }
        public void Dispose(){Native.Dispose();fallback?.Dispose();}
    }
    internal sealed partial class Graphics
    {
        internal SizeF MeasureString(string text,Font type,int unused,StringFormat fmt){
            var face=type.Select(text);
            return new SizeF(face.MeasureText(text),face.Spacing);
        }
        internal void DrawString(string text,Font type,Brush brush,PointF p,StringFormat format)=>
            DrawString(text,type,brush,new RectangleF(p,SizeF.Empty),format);
        internal void DrawString(string text,Font type,Brush brush,RectangleF box,StringFormat fmt){
            if(string.IsNullOrEmpty(text))return;
            var font=type.Select(text);
            if(box.Width>0&&fmt.Trimming==StringTrimming.EllipsisCharacter&&font.MeasureText(text)>box.Width){
                var i=text.Length;
                do{
                    i--;
                    if(i>0&&char.IsLowSurrogate(text[i]))i--;
                }while(i>0&&font.MeasureText(text[..i]+"…")>box.Width);
                text=text[..i]+"…";
            }
            var x=box.X+box.Width*(int)fmt.Alignment/2;
            var y=box.Y+box.Height*(int)fmt.LineAlignment/2;
            // CJK glyphs have tall font-wide metrics. Center the actual em
            // square so ideographs and Latin numerals align on narrow rows.
            float offset=fmt.LineAlignment switch {
                StringAlignment.Center=>type.Size*.37f,
                StringAlignment.Far=>-type.Size*.11f,_=>type.Size*.89f
            };
            Canvas.DrawText(text,x,y+offset,fmt.Alignment switch{
                StringAlignment.Center=>SKTextAlign.Center,
                StringAlignment.Far=>SKTextAlign.Right,_=>SKTextAlign.Left
            },font,brush.Paint);
        }
    }
    internal enum StringAlignment{Near,Center,Far}
    internal enum StringTrimming{None,EllipsisCharacter,Character}
    [Flags] internal enum StringFormatFlags{NoWrap=1,NoClip=2,MeasureTrailingSpaces=4}
    internal sealed class StringFormat:IDisposable
    {
        internal static readonly StringFormat GenericTypographic=new();
        internal StringAlignment Alignment,LineAlignment;
        internal StringTrimming Trimming;
        internal StringFormatFlags FormatFlags;
        internal StringFormat(){}
        internal StringFormat(StringFormat s){
            Alignment=s.Alignment;LineAlignment=s.LineAlignment;Trimming=s.Trimming;FormatFlags=s.FormatFlags;
        }
        public void Dispose(){}
    }
}
