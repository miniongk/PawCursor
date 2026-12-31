// Adapted from the earlier MIT-licensed PawCursor desktop window. See LICENSE for this release.
using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Pocket
{
    internal static class Native
    {
        [DllImport("user32.dll")] internal static extern bool SetWindowDisplayAffinity(IntPtr handle,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr handle,out uint flags);
        public static bool CaptureExclusion(IntPtr handle, bool exclude)
        {
            if (!SetWindowDisplayAffinity(handle,exclude ? 0x11u : 0) || !exclude) return false;
            uint flags;
            if (GetWindowDisplayAffinity(handle,out flags) && flags == 0x11) return true;
            // Avoid leaving a black rectangle on systems supporting only WDA_MONITOR.
            SetWindowDisplayAffinity(handle,0);
            return false;
        }
    }

    internal sealed class Overlay : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public int size, width, height;
            public short planes, depth;
            public int format, length, x, y, used, important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend { public byte op, flags, opacity, alpha; }

        [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header info,uint usage,out IntPtr pixels,IntPtr file,int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr target,ref Point topLeft,ref Size size,IntPtr dc,ref Point source,uint key,ref Blend blend,uint mode);

        IntPtr dc, dib, previous;
        Bitmap bitmap;
        Graphics graphics;
        Size surface;
        bool privateMode;
        public bool Excluded { get; private set; }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp=base.CreateParams;
                // WS_EX_LAYERED, TRANSPARENT, TOOLWINDOW, NOACTIVATE
                cp.ExStyle |= 0x80000|0x20|0x80|0x08000000;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message message)
        {
            if(message.Msg == 0x84) { message.Result = new IntPtr(-1); return; }
            base.WndProc(ref message);
        }
        public Overlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-20000,-20000,1,1);
            Text = "PawCursor · Partners";
        }
        internal void DropIdleBuffer(){if(!Visible)ReleaseSurface();}
        void ReleaseSurface()
        {
            if(graphics != null) graphics.Dispose();
            if(bitmap != null) bitmap.Dispose();
            graphics=null; bitmap=null;
            if(dc != IntPtr.Zero)
            {
                if(previous != IntPtr.Zero) SelectObject(dc,previous);
                if(dib != IntPtr.Zero) DeleteObject(dib);
                DeleteDC(dc);
            }
            dc = dib = previous = IntPtr.Zero;
            surface = Size.Empty;
        }
        void Allocate(int w,int h)
        {
            if (surface.Width == w && surface.Height == h) return;
            ReleaseSurface();
            if(w<=0 || h<=0) throw new ArgumentOutOfRangeException("surface");
            IntPtr data;
            dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero) throw new Win32Exception();
            var header=new Header {size=40,width=w,height=-h,planes=1,depth=32};
            dib=CreateDIBSection(dc,ref header,0,out data,IntPtr.Zero,0);
            if(dib == IntPtr.Zero || data == IntPtr.Zero) throw new Win32Exception();
            previous=SelectObject(dc,dib);
            if(previous == IntPtr.Zero) throw new Win32Exception();
            bitmap = new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,data);
            graphics=Graphics.FromImage(bitmap);
            PenKit.Quality(graphics);
            surface=new Size(w,h);
        }
        public void SetCapture(bool value)
        {
            privateMode = value;
            Excluded = Native.CaptureExclusion(Handle,value);
        }
        internal static Rectangle SceneBounds(Scene scene)
        {
            Vec foot = scene.Actor(0).Foot;
            double left=foot.X, right=foot.X, top=foot.Y, bottom=foot.Y;
            for(int i=1; i<scene.Count; i++)
            {
                foot = scene.Actor(i).Foot;
                left = Math.Min(left,foot.X);
                right = Math.Max(right,foot.X);
                top = Math.Min(top,foot.Y);
                bottom = Math.Max(bottom,foot.Y);
            }
            // Full reach of the character and its particles, plus a filter border.
            // Round spans independently so fractional translation reuses the same DIB.
            double u = scene.Unit;
            double reach = scene.Actor(0).MaxRise > 80 ? 285 : 205;
            const int margin = 3;
            return new Rectangle((int)Math.Floor(left-98*u)-margin,(int)Math.Floor(top-reach*u)-margin,
                (int)Math.Ceiling(right-left+196*u+1e-6)+2*margin+1,
                (int)Math.Ceiling(bottom-top+(reach+32)*u+1e-6)+2*margin+1);
        }
#if PAW_CARD_LAB
        // A line is fixed for several seconds. Move the cached surface with
        // the character without shaping text or allocating a new bitmap.
        internal void PlaceTalk(Point origin,Size size,byte alpha,Action<Graphics> repaint)
        {
            if(repaint!=null){
                Allocate(size.Width,size.Height);
                graphics.Clear(Color.Transparent);
                repaint(graphics);
            }
            Present(origin,alpha);
        }
        internal void PlaceGift(Rectangle box,PackGift gift)
        {
            Allocate(box.Width,box.Height);
            graphics.Clear(Color.Transparent);
            var state=graphics.Save();
            try{
                graphics.TranslateTransform(-box.Left,-box.Top);
                gift.Draw(graphics);
            }finally{graphics.Restore(state);}
            Present(box.Location,255);
        }
#endif
        public void PlaceScene(Scene scene,byte opacity,DesktopGuide guide=null)
        {
            Rectangle box = SceneBounds(scene);
            Allocate(box.Width,box.Height);
            graphics.Clear(Color.Transparent);
            for(int i=0; i<scene.Count; i++)
            {
                Frame f = scene.Actor(i).Read();
                Art.Draw(graphics,scene.Model(i),f,f.Foot.X-box.X,f.Foot.Y-box.Y,scene.Unit);
            }
            if(guide!=null)guide.Mark(graphics,box.X,box.Y);
            Present(box.Location,opacity);
        }
        void Present(Point origin,byte opacity)
        {
            graphics.Flush(FlushIntention.Sync);
            var src = Point.Empty;
            var blend=new Blend { opacity=opacity, alpha=1 };
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref origin,ref surface,dc,ref src,0,ref blend,2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if(!Visible) { Show(); SetCapture(privateMode); }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) { ReleaseSurface(); }
            base.Dispose(disposing);
        }
    }
}
