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

    void ScheduleFrame(object sender, EventArgs args)
    {
        if (shuttingDown || IsDisposed || drawing) return;
        bool paint = !frameLimit.Enabled || PaintDue(clock.ElapsedTicks, frameLimit.Hz, ref nextPaint);
        // The deterministic test advances its script once per presented frame.
        if (!test || paint) Tick(paint);
        if (!frameLimit.Enabled || shuttingDown || IsDisposed || !started) return;

        // Tick already chooses the cadence for cats, companions and fades.
        // Don't wake the thread pool during a slow interval or a suspended scene.
        if (paused || fullscreen || gameHidden || menuOpen || legacy || PanelOpen)
        {
            nextPaint = 0;
            timer.Start();
            return;
        }
        if (timer.Interval > 10 || reducedMotion || useFormsTimer)
        {
            timer.Start();
            return;
        }
        if (framePacer == null) framePacer = new FramePacer(this);
        // Even at 1 Hz, sample input and advance motion at least every 33 ms
        // during activity. Only due frames rasterize and update the overlays.
        long remaining = nextPaint - clock.ElapsedTicks;
        if (framePacer.Arm(Math.Min(remaining, Stopwatch.Frequency / 30))) timer.Stop();
        else
        {
            // On older systems the Forms timer still observes the paint limit.
            ReleasePacer();
            useFormsTimer = true;
            timer.Start();
        }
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

        readonly DesktopCat owner;
        readonly Action dispatch;
        readonly RegisteredWaitHandle registration;

        internal FramePacer(DesktopCat owner)
        {
            this.owner = owner;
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
            try { owner.BeginInvoke(dispatch); }
            catch (InvalidOperationException) { } // Window closed while the wait completed.
        }

        void Dispatch()
        {
            if (owner.framePacer == this) owner.ScheduleFrame(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && registration != null) registration.Unregister(null);
            base.Dispose(disposing);
        }
    }
}
