using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Drawing.Drawing2D;
using System.Collections.Generic;

partial class DesktopCat : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct CursorState
    {
        public int size, flags; public IntPtr cursor; public Point pos;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public int size, width, height;
        public short planes, depth;
        public int format, length, x, y, used, important;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend
    {
        public byte op, flags, opacity, alpha;
    }
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorState c);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, int mode);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint mode);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr z, int x, int y, int w, int h, uint flags);
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;
            return p;
        }
    }
    protected override bool ShowWithoutActivation
    {
        get
        {
            return true;
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xff)
            ReadWheel(m.LParam);
        if (m.Msg == 0x84)
        {
            m.Result = new IntPtr(-1);
            return;
        }
        base.WndProc(ref m);
    }
    IntPtr dc, dib, previous, monitor;
    Bitmap bitmap;
    int side, selected = 1;
    Rectangle area;
    float scale, dpi = 1;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly EventWaitHandle quit;
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly Icon icon;
    readonly bool test;
    [StructLayout(LayoutKind.Sequential)]
    struct Device
    {
        public ushort page, usage; public uint flags; public IntPtr target;
    }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] dev, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint command, byte[] data, ref uint size, uint header);
    void ReadWheel(IntPtr h)
    {
        uint offset = (uint)(8 + 2 * IntPtr.Size), len = 64;
        byte[] bytes = new byte[64];
        uint read = GetRawInputData(h, 0x10000003, bytes, ref len, offset);
        if (read == UInt32.MaxValue || read < offset + 8 || len > 64 || bytes[0] != 0)
            return;
        int pos = (int)offset + 4;
        if ((BitConverter.ToUInt16(bytes, pos) & 0x400) != 0)
            wheel -= BitConverter.ToInt16(bytes, pos + 2);
    }

    static readonly string[] coats = { "黑猫", "橘猫", "白猫 · 灰色爱心", "三花", "美短 · 银虎斑", "狸花", "暹罗猫" };
    static readonly string[] actions = { "idle", "walk", "run", "pawLeft", "pawRight", "pawBoth", "stretch", "loading", "roll", "meow", "purr360", "spinFall", "sit", "lieDown", "sleep", "wake" };
    static readonly int[] levels = { 0, 15, 35, 65, 100 };
    readonly Effects effects;
    readonly HashSet<string> seen = new HashSet<string>();
    readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCursor", "settings.txt");
    static readonly int TestFrames = 512 + 24 * coats.Length;
    ToolStripMenuItem coatMenu, sizeMenu, soundMenu, pause, yarnMenu, showcase, langMenu, washItem, kneadItem, swatDemoItem, quitItem;
    bool paused, ready, drawing, started, yarn = true;
    int coat, lang, wheel, count, priorButtons, priorVol;
    double last, raise, lastVolume = -1;
    Point anchor;
    bool dragging;
    string demo = "";
    int previewPaw;
    double previewAt;
    class Input
    {
        public Point pointer;
        public int press, scroll, volume;
        public bool grab, busy, reset;
        public string demo;
        public double time, dt;
    }
    class Pose
    {
        public Point origin;
        public string state;
        public int hit;
        public bool voice;
        public PointF? ball;
    }
    static void Check(ToolStripMenuItem parent, int id)
    {
        for (int i = 0; i < parent.DropDownItems.Count; i++)
            ((ToolStripMenuItem)parent.DropDownItems[i]).Checked = i == id;
    }
    ToolStripMenuItem Options(string title, string[] names, Action<int> change)
    {
        var parent = new ToolStripMenuItem(title);
        for (int i = 0; i < names.Length; i++)
        {
            int id = i;
            parent.DropDownItems.Add(names[i], null, delegate
            {
                change(id);
                SaveOptions();
            });
        }
        menu.Items.Add(parent);
        return parent;
    }
    void SaveOptions()
    {
        if (test)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            File.WriteAllText(config, String.Join(",", coat, selected, effects.Volume, yarn ? 1 : 0, lang));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    void LoadOptions()
    {
        int volume = 35;
        lang = Locale.Detect();
        string source = config;
        if (!File.Exists(source))
        {
            string dir = Path.GetDirectoryName(config);
            string prev = Path.Combine(dir, "options-independent.txt");
            string legacy = Path.Combine(dir, "options.txt");
            if (File.Exists(prev))
                source = prev;
            else if (File.Exists(legacy))
                source = legacy;
        }
        if (!test && File.Exists(source))
        {
            try
            {
                int[] values = Array.ConvertAll(File.ReadAllText(source).Split(','), int.Parse);
                if (values.Length >= 4 && values[0] >= 0 && values[0] < coats.Length && values[1] >= 0 && values[1] < 3 && Array.IndexOf(levels, values[2]) >= 0)
                {
                    coat = values[0];
                    selected = values[1];
                    volume = values[2];
                    yarn = values[3] != 0;
                    if (source == config && values.Length >= 5 && values[4] >= 0 && values[4] < Locale.Count)
                        lang = values[4];
                }
            }
            catch (Exception) {/* Invalid or unavailable settings use defaults. */}
        }
        effects.SetVolume(volume);
        Check(coatMenu, coat);
        Check(sizeMenu, selected);
        Check(soundMenu, Array.IndexOf(levels, volume));
        Check(langMenu, lang);
        yarnMenu.Checked = yarn;
        ApplyLanguage();
    }
    void ApplyLanguage()
    {
        Locale t = Locale.Get(lang);
        tray.Text = t.TrayText;
        coatMenu.Text = t.CoatMenu;
        for (int i = 0; i < t.Coats.Length; i++)
            coatMenu.DropDownItems[i].Text = t.Coats[i];
        sizeMenu.Text = t.SizeMenu;
        for (int i = 0; i < t.Sizes.Length; i++)
            sizeMenu.DropDownItems[i].Text = t.Sizes[i];
        soundMenu.Text = t.SoundMenu;
        soundMenu.DropDownItems[0].Text = t.Mute;
        yarnMenu.Text = t.YarnMenu;
        showcase.Text = t.ShowcaseMenu;
        for (int i = 0; i < t.Actions.Length; i++)
            showcase.DropDownItems[i].Text = t.Actions[i];
        washItem.Text = t.Wash;
        kneadItem.Text = t.Knead;
        swatDemoItem.Text = t.DemoThreeSwats;
        langMenu.Text = t.LanguageMenu;
        pause.Text = paused ? t.Resume : t.Pause;
        quitItem.Text = t.Quit;
    }
    DesktopCat(EventWaitHandle stop, bool testing)
    {
        test = testing;
        quit = stop;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-20000, -20000, 1, 1);
        AutoScaleMode = AutoScaleMode.None;
        Text = "PawCursor";
        icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray.Icon = icon;
        tray.Text = "PawCursor  ·  右键设置，双击退出";
        tray.DoubleClick += delegate
        {
            Close();
        };
        tray.ContextMenuStrip = menu;

        effects = new Effects(test);
        Locale def = Locale.Get(0);
        coatMenu = Options(def.CoatMenu, def.Coats, id => { coat = id; Check(coatMenu, id); });
        sizeMenu = Options(def.SizeMenu, def.Sizes, id => { selected = id; ready = false; Check(sizeMenu, id); });
        soundMenu = Options(def.SoundMenu, new[] { def.Mute, "15%", "35%", "65%", "100%" }, id =>
        {
            effects.SetVolume(levels[id]);
            Check(soundMenu, id);
            if (!paused && id != 0)
                demo = "meow";
        });
        yarnMenu = new ToolStripMenuItem(def.YarnMenu);
        yarnMenu.Click += delegate
        {
            yarnMenu.Checked = yarn = !yarn;
            SaveOptions();
        };
        menu.Items.Add(yarnMenu);
        showcase = Options(def.ShowcaseMenu, def.Actions, id => demo = actions[id]);
        showcase.DropDownItems.Add(new ToolStripSeparator());
        washItem = new ToolStripMenuItem(def.Wash, null, delegate { demo = "wash"; });
        kneadItem = new ToolStripMenuItem(def.Knead, null, delegate { demo = "knead"; });
        showcase.DropDownItems.Add(washItem);
        showcase.DropDownItems.Add(kneadItem);
        showcase.DropDownItems.Add(new ToolStripSeparator());
        swatDemoItem = new ToolStripMenuItem(def.DemoThreeSwats, null, delegate
        {
            previewPaw = 1;
            previewAt = clock.Elapsed.TotalSeconds + .45;
        });
        showcase.DropDownItems.Add(swatDemoItem);
        langMenu = Options(def.LanguageMenu, Locale.NativeNames, id =>
        {
            lang = id;
            Check(langMenu, id);
            ApplyLanguage();
        });
        menu.Items.Add(new ToolStripSeparator());
        pause = new ToolStripMenuItem(def.Pause);
        pause.Click += delegate
        {
            paused = !paused;
            ready = false;
            showcase.Enabled = !paused;
            Locale cur = Locale.Get(lang);
            pause.Text = paused ? cur.Resume : cur.Pause;
            if (paused)
            {
                previewPaw = 0;
                Hide();
                effects.Stop();
                wheel = 0;
            }
            timer.Interval = paused ? 160 : 15;
        };
        menu.Items.Add(pause);
        quitItem = new ToolStripMenuItem(def.Quit, null, delegate
        {
            Close();
        });
        menu.Items.Add(quitItem);
        LoadOptions();
        tray.Visible = !test;
        timer.Interval = 15;
        timer.Tick += Tick;
        Shown += Start;
        FormClosed += delegate
        {
            EndRenderer();
        };
    }
    async void Start(object sender, EventArgs args)
    {
        try
        {
            if (!test)
                RegisterRawInputDevices(new[] { new Device { page = 1, usage = 2, flags = 0x100, target = Handle } }, 1, (uint)Marshal.SizeOf(typeof(Device)));
            timer.Start();
            await BeginRenderer();
            started = true;
        }
        catch (Exception ex) { Fail(ex); }
    }
    void Fail(Exception ex)
    {
        if (IsDisposed)
            return;
        timer.Stop();
        count = -1;
        if (test)
            Console.Error.WriteLine(ex);
        else
            MessageBox.Show(ex.Message, "PawCursor");
        Close();
    }
    void Release()
    {
        if (bitmap != null)
        {
            bitmap.Dispose();
            bitmap = null;
        }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, previous);
            DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero;
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            effects.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            Release();
        }
        base.Dispose(disposing);
    }
    void CreateSurface()
    {
        scale = new[] { .7f, 1.16f, 1.54f }[selected];
        int n = Math.Min(960, (int)Math.Ceiling(216 * scale * dpi));
        if (n == side)
            return;
        Release();
        side = n;
        dc = CreateCompatibleDC(IntPtr.Zero);
        var h = new Header { size = 40, width = n, height = -n, planes = 1, depth = 32 };
        IntPtr pixels;
        dib = CreateDIBSection(dc, ref h, 0, out pixels, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
            throw new Win32Exception();
        previous = SelectObject(dc, dib);
        bitmap = new Bitmap(n, n, n * 4, PixelFormat.Format32bppPArgb, pixels);
    }


    static bool Down(int button)
    {
        return GetAsyncKeyState(button) < 0;
    }
    Input Sample(CursorState cursor)
    {
        double now = clock.Elapsed.TotalSeconds;
        var input = new Input { pointer = cursor.pos, time = now, dt = Math.Max(.001, Math.Min(now - last, .06)), demo = demo };
        demo = "";
        last = now;
        if (test)
        {
            input.time = 1 + count * .04;
            input.dt = .04;
            input.pointer = new Point(350 + Math.Min(count, 30) * 10, 410);
            if (count >= 262 && count < 292)
                input.pointer.X = 570 + (int)Math.Round(70 * Math.Sin((count - 262) * 1.05));
            input.press = count == 65 ? 1 : count == 84 ? 2 : count == 105 ? 3 : 0;
            input.scroll = count == 126 ? 120 : 0;
            if (count == 157)
                coat = 1;
            if (count == 330)
                input.demo = "spinFall";
            if (count == 37 || count == 345 || count == 467)
                input.volume = 1;
            input.grab = count >= 437 && count < 463;
            input.busy = count >= 482 && count < 502;
            if (count >= 512)
            {
                int index = count - 512;
                coat = (index / 24) % coats.Length;
                input.reset = index % 24 == 0;
                if (index % 24 == 2)
                    input.demo = "sit";
            }
            return input;
        }
        int buttons = (Down(1) ? 1 : 0) | (Down(2) ? 2 : 0) | (Down(4) ? 4 : 0);
        int edge = buttons & ~priorButtons;
        priorButtons = buttons;
        if ((edge & 1) != 0)
            anchor = cursor.pos;
        if ((buttons & 1) == 0)
            dragging = false;
        else if (Math.Abs(cursor.pos.X - anchor.X) + Math.Abs(cursor.pos.Y - anchor.Y) > 9 * dpi)
            dragging = true;
        if (!menu.Visible)
        {
            input.press = edge >= 3 ? 3 : edge;
            input.grab = dragging && yarn;
            input.scroll = wheel;
        }
        wheel = 0;
        input.busy = cursor.cursor == Cursors.WaitCursor.Handle || cursor.cursor == Cursors.AppStarting.Handle;
        int vol = Down(0xAF) ? 1 : Down(0xAE) ? -1 : Down(0xAD) ? -2 : 0;
        if (vol != 0 && (priorVol != vol || now - lastVolume > .28))
        {
            input.volume = vol;
            lastVolume = now;
        }
        priorVol = vol;
        // Use the animation input only. No synthetic Windows clicks.
        if (previewPaw != 0)
        {
            if (input.press != 0 || input.grab || input.scroll != 0 || input.volume != 0 || input.demo != "" || menu.Visible)
                previewPaw = 0;
            else if (now >= previewAt)
            {
                input.press = previewPaw;
                previewPaw = previewPaw == 3 ? 0 : previewPaw + 1;
                previewAt = now + .95;
            }
        }
        return input;
    }
    void DrawYarn(PointF at, double now)
    {
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float unit = scale * dpi;
            float bound = 13 * unit;
            g.TranslateTransform(Math.Max(bound, Math.Min(side - bound, at.X)), Math.Max(bound, Math.Min(side - bound, at.Y)));
            g.ScaleTransform(unit, unit);
            using (var thread = new Pen(Color.FromArgb(190, 45, 89), 1.7f))
            {
                g.DrawBezier(thread, 0, 7, 10, 16, 13, -1, 23, 10);
                g.RotateTransform((float)now * 136);
                g.FillEllipse(Brushes.White, -12, -12, 24, 24);
                g.FillEllipse(Brushes.HotPink, -10, -10, 20, 20);
                g.DrawEllipse(thread, -10, -10, 20, 20);
                for (int j = -1; j <= 1; j++)
                    g.DrawBezier(thread, -8, j * 4 - 3, -4, j * 4 + 3, 3, j * 4 + 5, 8, j * 4 + 1);
                g.DrawArc(Pens.MistyRose, -7, -8, 10, 15, 100, 150);
            }
        }
    }
    async void Tick(object sender, EventArgs args)
    {
        if (quit.WaitOne(0))
        {
            Close();
            return;
        }
        if (!started)
        {
            if (clock.Elapsed.TotalSeconds > 25)
                Fail(new TimeoutException(Locale.Get(lang).Timeout));
            return;
        }
        if (paused || drawing)
            return;
        drawing = true;
        try
        {
            var cursor = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
            bool visible = GetCursorInfo(ref cursor) && cursor.flags == 1;
            if (!test && !visible)
            {
                if (Visible)
                    Hide();
                ready = false;
                effects.Stop();
                timer.Interval = 80;
                return;
            }
            var input = Sample(cursor);
            var mon = MonitorFromPoint(input.pointer, 2);
            input.reset |= !ready || mon != monitor;
            if (input.reset || count % 100 == 0)
            {
                monitor = mon;
                area = SystemInformation.VirtualScreen;
                uint dx, dy;
                dpi = !test && GetDpiForMonitor(mon, 0, out dx, out dy) == 0 ? dx / 96f : 1;
                CreateSurface();
            }
            ready = true;
            Pose pose = await Render(input);
            if (IsDisposed || paused || !ready)
                return;
            if (pose.ball.HasValue)
                DrawYarn(pose.ball.Value, input.time);
            effects.Step(pose.state, input.time, coat == 1, pose.hit, pose.voice);
            timer.Interval = test ? 1 : pose.state == "sleep" ? 36 : 15;
            if (!test && input.time > raise && !menu.Visible)
            {
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
                raise = input.time + 1.5;
            }
            var size = new Size(side, side);
            var src = Point.Empty;
            var blend = new Blend { opacity = (byte)(test ? 0 : 255), alpha = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref pose.origin, ref size, dc, ref src, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!Visible)
                Show();
            if (test)
                VerifyFrame(pose);
            if (++count == TestFrames && test)
            {
                foreach (string key in actions)
                if (!seen.Contains(key))
                    throw new InvalidDataException("Missing action " + key);
                if (!seen.Contains("yarn"))
                    throw new InvalidDataException("No yarn");
                if (!seen.Contains("queued"))
                    throw new InvalidDataException("Lost a volume event during a fall");
                foreach (string name in Effects.Names)
                if (!effects.Tested.Contains(name))
                    throw new InvalidDataException("Missing cue " + name);
                foreach (int level in levels)
                    effects.SetVolume(level);
                Locale.VerifyAll(coats.Length, actions.Length);
                for (int id = 0; id < Locale.Count; id++)
                {
                    lang = id;
                    ApplyLanguage();
                }
                Close();
            }
        }
        catch (Exception ex) { Fail(ex); }
        finally { drawing = false; }
    }
    void VerifyFrame(Pose pose)
    {
        int expected = count == 69 ? 1 : count == 88 ? 2 : count == 110 ? 3 : 0;
        if (count >= 65 && count < 126 && pose.hit != expected)
            throw new InvalidDataException("Unexpected paw contact at frame " + count + ", got " + pose.hit);
        if (seen.Add(pose.state))
            Console.WriteLine(count + " " + pose.state);
        if (pose.ball.HasValue)
            seen.Add("yarn");
        if (count > 345 && count < 437 && pose.voice)
            seen.Add("queued");
        if (count >= 512 && (count - 512) % 24 == 22)
        {
            int painted = 0;
            for (int x = 0; x < side; x += 3)
            for (int y = 0; y < side; y += 3)
            if (bitmap.GetPixel(x, y).A > 200)
                painted++;
            if (painted < 90)
                throw new InvalidDataException("Empty coat " + coat);
        }
        string dir = Environment.GetEnvironmentVariable("PAWCURSOR_TEST_FRAMES");
        if (!String.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            bitmap.Save(Path.Combine(dir, count.ToString("D3") + ".png"), ImageFormat.Png);
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        bool test = args.Length == 1 && args[0] == "--test";
        try
        {
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
            bool created;
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, test ? null : @"Local\PawCursor.Desktop.Exit", out created))
            {
                if (!created)
                {
                    quit.Set();
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                using (var app = new DesktopCat(quit, test))
                {
                    Application.Run(app);
                    if (test && app.count != TestFrames)
                        return 2;
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (test)
                Console.Error.WriteLine(ex);
            else
                MessageBox.Show(ex.Message, "PawCursor");
            return 1;
        }
    }
}
