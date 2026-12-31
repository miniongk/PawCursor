using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

internal struct FrameLimit
{
    internal const int Min = 1, Max = 200, Default = 160;
    readonly int hz;
    internal readonly bool Enabled;
    internal int Hz { get { return hz == 0 ? Default : hz; } }

    internal FrameLimit(int rate, bool enabled)
    {
        hz = Math.Max(Min, Math.Min(Max, rate));
        Enabled = enabled;
    }

    internal static FrameLimit Read(int[] values)
    {
        // The previous switch stored only the enabled bit (fixed at 160 Hz).
        int rate = values.Length > 21 ? values[21] : Default;
        if (rate < Min || rate > Max || (values.Length > 20 && values[20] != 0 && values[20] != 1))
            return new FrameLimit();
        return new FrameLimit(rate, values.Length > 20 && values[20] == 1);
    }
}

partial class DesktopCat
{
    FrameLimit frameLimit;
    long nextPaint;
    FramePacer framePacer;
    bool useFormsTimer;

    void ReleasePacer()
    {
        nextPaint = 0;
        if (framePacer == null) return;
        framePacer.Dispose();
        framePacer = null;
    }

    // Keep deadlines on the original time line. If the desktop stalls, skip
    // missed slots instead of replaying each one or accumulating timer drift.
    internal static bool PaintDue(long now, int hz, ref long deadline)
    {
        if (now < deadline) return false;
        long step = Stopwatch.Frequency / hz;
        if (deadline == 0) deadline = now;
        deadline += ((now - deadline) / step + 1) * step;
        return true;
    }

    // dmSize and dmDisplayFrequency in the 220-byte DEVMODEW. The API
    // takes the display device name (not the adapter or primary frequency).
    [StructLayout(LayoutKind.Explicit, Size=220)]
    struct CurrentMode
    {
        [FieldOffset(68)] public ushort size;
        [FieldOffset(184)] public int hz;
    }
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern bool EnumDisplaySettingsW(string device,int mode,ref CurrentMode data);

    // Automatic animation uses a whole divisor on very fast panels.
    // A manual limit is always authoritative, including rates below 30 Hz.
    internal static int MonitorRate(int hz)
    {
        if(hz<24 || hz>1000)return 60;
        return hz/((hz+143)/144);
    }
    internal static int DisplayRate(string device)
    {
        var mode=new CurrentMode{size=220};
        return EnumDisplaySettingsW(device,-1,ref mode)?MonitorRate(mode.hz):60;
    }

    int autoHz=60;
    long motionUntil;
    bool wakePending;
    bool SessionAtRest {get{
#if PAW_CARD_LAB
        return packSleep||packLocked;
#else
        return false;
#endif
    }}
    bool SuspendedFrame {get{return paused || fullscreen || gameHidden || menuOpen || legacy || SessionAtRest || PanelOpen;}}
    bool asleep;
    long lastHiddenMove;

    // The hidden companion has no pixels to advance. Poll slowly only after
    // motion stops. Raw input wakes it immediately on the next movement. If
    // raw input is unavailable, keep the original polling latency.
    int HiddenInterval(long now)
    {
        return rawListening && now-lastHiddenMove>Stopwatch.Frequency/3?112:36;
    }
    int ParkInterval()
    {
        if(SessionAtRest)return 1000;
        if(menuOpen)return 64;
        if(legacy)return 180;
        if(paused)return 500;
        if(PanelOpen){
#if PAW_CARD_LAB
            // Align with the real reward deadline, independent of the
            // Studio's animation timer. Keep pending sync requests responsive.
            if(companionPacks!=null)
                return (int)Math.Max(16,Math.Min(500,packTick-clock.ElapsedMilliseconds));
#endif
            return 250;
        }
        if(fullscreen)return (int)Math.Max(16,Math.Min(240,Math.Ceiling((checkScreenAt-clock.Elapsed.TotalSeconds)*1000)));
        return timer.Interval; // hidden game pointer has its own restore cadence
    }
    void WakeForInput(bool action)
    {
        // Keep clicks and wheel deltas in the existing input accumulator.
        // Coalesce motion reports, which can arrive thousands of times/s.
        if(test || shuttingDown || !started || (!action && roster.Current.Fixed))return;
        if(SuspendedFrame)return;
        if(guide.Alpha==0){
            lastHiddenMove=clock.ElapsedTicks;
            if(!action && timer.Interval<=36)return;
        }
        if(!reducedMotion && !useFormsTimer)
            motionUntil=clock.ElapsedTicks+Stopwatch.Frequency/12;
        if(timer.Interval<=12 || !timer.Enabled || wakePending)return;
        // Without the deadline pacer, raw reports must never become a paint
        // loop. Switch to the existing fast timer just once per idle period.
        if(reducedMotion || useFormsTimer){timer.Interval=10;return;}
        wakePending=true;
        BeginInvoke((Action)DispatchInputWake);
    }
    void DispatchInputWake()
    {
        wakePending=false;
        if(shuttingDown || IsDisposed || !timer.Enabled || SuspendedFrame)return;
        timer.Interval=10;
        ScheduleFrame(this,EventArgs.Empty);
    }

    bool ActiveCadence(long now)
    {
        return timer.Interval<=12 || (now<motionUntil && guide.Alpha!=0);
    }

    void ScheduleFrame(object sender, EventArgs args)
    {
        if (shuttingDown || IsDisposed || drawing) return;
        long now=clock.ElapsedTicks;
        bool automatic=!test && !frameLimit.Enabled && !reducedMotion && !useFormsTimer;
        int hz=frameLimit.Enabled?frameLimit.Hz:automatic && ActiveCadence(now)?autoHz:0;
        bool paint=hz==0 || PaintDue(now,hz,ref nextPaint);
        // Low manual caps still need pointer, animation and visibility updates.
        // An early wake at normal rates can simply re-arm for the deadline.
        if(paint || (!test && hz<30))Tick(paint);
        if(shuttingDown || IsDisposed || !started)return;
        if (SuspendedFrame)
        {
            motionUntil=nextPaint=0;
            if(!test){
                ParkPointer(CanParkPointer);
                timer.Interval=ParkInterval();
            }
            timer.Start();
            return;
        }
        if(!test && guide.Alpha==0
#if PAW_CARD_LAB
            && giving==null && packDrop==null
#endif
        ){
            timer.Interval=HiddenInterval(now);
            motionUntil=0;
        }
        if ((!automatic && !frameLimit.Enabled) || reducedMotion || useFormsTimer || !ActiveCadence(now))
        {
            if(!frameLimit.Enabled)nextPaint=0;
            timer.Start();
            return;
        }
        // A first input, display change or slow-to-active transition can
        // select a new clock while Tick is running. Count this frame once.
        if(automatic && (hz!=autoHz || nextPaint==0))
            nextPaint=now+Stopwatch.Frequency/autoHz;
        if (framePacer == null) framePacer = new FramePacer(this);
        long remaining = nextPaint - clock.ElapsedTicks;
        if (framePacer.Arm(Math.Min(remaining, Stopwatch.Frequency / 30))) timer.Stop();
        else
        {
            // Older Windows builds might not support high-resolution timers.
            ReleasePacer();
            useFormsTimer = true;
            timer.Start();
        }
    }

    // One posted notification per one-shot. BeginInvoke allocates an async
    // result and an invocation record on every active frame.
    const int FrameReadyMessage=0x8000+0x51;
    protected override void OnHandleDestroyed(EventArgs e)
    {
        // A notification queued to a retired HWND cannot wake its replacement.
        if(!shuttingDown && framePacer!=null)
        {
            ReleasePacer();
            if(started)timer.Start();
        }
        base.OnHandleDestroyed(e);
    }

    // A one-shot is armed only after the UI finishes a frame. At most one
    // callback is pending, even if the UI stalls. No timeBeginPeriod or spinning.
    sealed class FramePacer : WaitHandle
    {
        const uint HighResolution = 2, SynchronizeAndModify = 0x100002;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attrs, string name, uint flags, uint access);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(SafeWaitHandle handle, ref long due, int period,
            IntPtr callback, IntPtr arg, bool resume);

        [DllImport("user32.dll", ExactSpelling=true)]
        static extern bool PostMessageW(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        readonly IntPtr target;
        int waiting;
        readonly DesktopCat owner;
        readonly Action dispatch;
        readonly RegisteredWaitHandle registration;

        internal FramePacer(DesktopCat owner)
        {
            this.owner = owner;
            target=owner.Handle;
            dispatch = Dispatch;
            SafeWaitHandle = CreateWaitableTimerEx(IntPtr.Zero, null, HighResolution, SynchronizeAndModify);
            if (!SafeWaitHandle.IsInvalid)
                registration = ThreadPool.RegisterWaitForSingleObject(this, Wake, null, Timeout.Infinite, false);
        }

        internal bool Arm(long ticks)
        {
            if (registration == null) return false;
            long due = -Math.Max(1L, ticks * 10000000L / Stopwatch.Frequency);
            return SetWaitableTimer(SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false);
        }

        void Wake(object state, bool timedOut)
        {
            Interlocked.Exchange(ref waiting,1);
            if(PostMessageW(target,FrameReadyMessage,IntPtr.Zero,IntPtr.Zero))return;
            try { owner.BeginInvoke(dispatch); }
            catch (InvalidOperationException) { } // Window closed while the wait completed.
        }

        internal void Dispatch()
        {
            if (owner.framePacer==this && Interlocked.Exchange(ref waiting,0)!=0)
                owner.ScheduleFrame(this,EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && registration != null) registration.Unregister(null);
            base.Dispose(disposing);
        }
    }
}
