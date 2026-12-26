using System;
using System.IO;

// Exercise the normal desktop rules too. The short --test showcase uses
// fastRest, which intentionally skips hover behavior and autonomous play.
internal static class MotionChecks
{
    static void Require(bool valid, int hz, string message)
    {
        if (!valid)
            throw new InvalidDataException("Motion at " + hz + " Hz: " + message);
    }

    // The cursor stops early in a long chase. Sitting, dozing and the busy
    // cursor pose must all wait for the kitten to arrive and come to rest.
    static void CheckArrival(int hz, bool busy, bool redirect, bool wake)
    {
        var cat = new Kitten();
        // Leave time for the optional grooming animation before sleep.
        int settleFrames = (wake ? 17 : 3) * hz;
        bool ran = false;
        int quiet = 0;
        for (int i = -settleFrames; i < 12 * hz; i++)
        {
            bool turn = redirect && i >= hz;
            var sample = new FrameInput
            {
                time = 1 + (i + settleFrames) / (double)hz, dt = 1.0 / hz,
                reset = i == -settleFrames, width = 3840, height = 2160, unit = 1.16,
                x = i < 0 ? 130 : turn ? 260 : 3580, y = i < 0 ? 130 : 1980,
                busy = busy && i >= 0, demo = ""
            };
            double x = cat.x, y = cat.y;
            if (i == 0)
                Require(cat.state == (wake ? "sleep" : "sit"), hz, "chase must start at rest");
            cat.Step(sample);
            if (i < 0) continue;
            double step = Math.Abs(cat.x - x) + Math.Abs(cat.y - y);
            if (i == 0 || cat.state == "rise" || cat.state == "wake")
                Require(step < .01, hz, "moved before standing up");
            ran |= cat.state == "run";
            bool resting = cat.state == "sit" || cat.state == "loading" ||
                cat.state == "lieDown" || cat.state == "sleep";
            if (resting)
            {
                double gap = Pursuit.Visible(cat.path.cursor - cat.path.center);
                Require(gap < 58 && !cat.path.pivoting, hz, "rested before reaching the pointer");
                Require(step < .01, hz, "sliding at rest");
            }
            quiet = cat.state == (busy ? "loading" : "sit") ? quiet + 1 : 0;
            if (quiet >= hz) break;
        }
        Require(ran && quiet >= hz, hz, "long chase did not finish at rest");
    }

    public static void Verify()
    {
        foreach (int hz in new[] { 30, 60, 120 })
        {
            CheckArrival(hz, false, false, false);
            CheckArrival(hz, true, false, false);
            CheckArrival(hz, false, true, false);
            CheckArrival(hz, false, false, true);
            var cat = new Kitten();
            for (int scenario = 0; scenario < 5; scenario++)
            {
                bool ran = false, sat = false, stroked = false, rolled = false;
                int contacts = 0;
                for (int i = 0; i < 5 * hz; i++)
                {
                    double t = (double)i / hz;
                    var sample = new FrameInput
                    {
                        time = 1 + scenario * 5 + t, dt = 1.0 / hz, reset = i == 0,
                        width = 1920, height = 1080, unit = 1.16, x = 680, y = 410,
                        demo = ""
                    };
                    switch (scenario)
                    {
                        case 0: // Cross the feet and come to rest.
                            sample.x += Math.Round(250 * Math.Min(1, t));
                            break;
                        case 1: // Move up from the paws and stroke the head.
                            sample.x += Math.Round((33 + 28 * Math.Sin(t * 8)) * Math.Min(1, 2 * t));
                            sample.y -= Math.Round(59 * Math.Min(1, 2 * t));
                            break;
                        case 2: // Alternating left, right, both at 10 clicks/s.
                            int spacing = hz / 10;
                            if (i % spacing == 0 && i / spacing < 17)
                                sample.press = 1 + (i / spacing) % 3;
                            break;
                        case 3: // Roll while finishing a turn.
                            sample.x += Math.Round(240 * Math.Min(t, 1.25));
                            if (i == 2 * hz) sample.scroll = 120;
                            break;
                        case 4:
                            if (i % hz == 0 && i >= hz && i <= 3 * hz)
                                sample.press = i / hz;
                            break;
                    }
                    cat.Step(sample);
                    ran |= cat.state == "run";
                    sat |= cat.state == "sit";
                    stroked |= cat.state == "pet";
                    rolled |= cat.state == "roll";
                    Require(!double.IsNaN(cat.x + cat.y + cat.pose.yaw) &&
                        Math.Abs(cat.x) < 2000 && Math.Abs(cat.y) < 1200, hz, "invalid transform");
                    if (cat.hit == 0) continue;
                    Require(cat.hit == 1 + contacts % 3, hz, "contact order");
                    contacts++;
                    if (scenario != 4) continue;
                    double nominal = cat.hit == 3 ? .208 : .168;
                    double elapsed = (i + 1.0) / hz - contacts;
                    Require(elapsed >= nominal - .0001 && elapsed < nominal + 1.0 / hz, hz, "contact timing");
                    Posture p = cat.pose;
                    V tip = cat.hit == 3 ? (p.fl + p.fr) * .5 : p.Foot(cat.hit - 1);
                    V ground = p.offset + (Pursuit.Right(p.yaw) * tip.x +
                        Pursuit.Forward(p.yaw) * (tip.z + 1.8)) / Math.Sqrt(p.scale);
                    double dx = cat.x + ground.x * sample.unit - sample.x;
                    double dy = cat.y + ground.z * sample.unit * Axes.Below - sample.y;
                    Require(dx * dx + dy * dy < 1 && tip.y < .01, hz, "paw missed the pointer");
                }
                if (scenario == 0) Require(ran && sat && !stroked, hz, "false pet while chasing");
                if (scenario == 1) Require(stroked && !ran, hz, "pet gesture");
                if (scenario == 2) Require(contacts == 17, hz, "dropped click in burst");
                if (scenario == 3) Require(rolled && sat && !cat.path.pivoting, hz, "stuck after roll");
                if (scenario == 4) Require(contacts == 3, hz, "lost single click");
            }
        }
    }
}
