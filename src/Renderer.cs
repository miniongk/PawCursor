using System;
using System.Drawing;
using System.Threading.Tasks;

partial class DesktopCat
{
    Task BeginRenderer()
    {
        return Task.FromResult(0);
    }
    void EndRenderer()
    {
    }
    Point old;
    int travel, direction;
    bool flip, below, pendingMeow;
    double x, y, activity, reversed = -10, energy, nextShake, until, start;
    string trick = "";
    float phase, gait, rest, sit;
    static float Unit(double value)
    {
        return (float)Math.Max(0, Math.Min(1, value));
    }
    void Act(string name, double t)
    {
        trick = name;
        start = t;
        double duration = .8;
        switch (name)
        {
            case "pawLeft":
            case "pawRight":
            case "pawBoth":
                duration = .29;
                break;
            case "roll":
                duration = .56;
                break;
            case "meow":
                duration = .77;
                break;
            case "spinFall":
                duration = 1.65;
                break;
            case "purr360":
                duration = 1.48;
                break;
            case "sleep":
                duration = 5;
                break;
            case "walk":
            case "run":
            case "loading":
            case "sit":
            case "stretch":
                duration = 2.3;
                break;
        }
        until = t + duration;
        activity = t;
    }
    Task<Pose> Render(Input input)
    {
        Point p = input.pointer;
        double t = input.time, dt = input.dt;
        float unit = scale * dpi * .86f;
        if (input.reset)
        {
            old = p;
            activity = t;
            flip = false;
            below = false;
            gait = sit = rest = 0;
            trick = "";
            travel = direction = 0;
            energy = 0;
        }
        int dx = p.X - old.X, dy = p.Y - old.Y;
        bool moved = old != p;
        old = p;
        if (t >= until || moved && (trick == "sleep" || trick == "sit" || trick == "lieDown"))
            trick = "";
        if (moved || input.press != 0 || input.grab || input.busy || input.scroll != 0)
            activity = t;
        energy *= Math.Exp(-dt * 2.5);
        if (Math.Abs(dx) > 5 * dpi && Math.Abs(dx) > Math.Abs(dy) && t > nextShake)
        {
            if (direction == -Math.Sign(dx) && t - reversed < .27)
            {
                energy += Math.Min(1.7, Math.Abs(dx) / (35 * dpi));
                if (energy > 4.35)
                {
                    Act("spinFall", t);
                    nextShake = t + 1.8;
                    energy = 0;
                }
                else if (energy > 1.55 && trick != "purr360")
                    Act("purr360", t);
            }
            direction = Math.Sign(dx);
            reversed = t;
        }
        if (input.scroll != 0 && trick != "roll")
            Act("roll", t);
        if (input.press > 0)
            Act(actions[2 + input.press], t);
        if (input.volume != 0)
            pendingMeow = true;
        bool vocal = pendingMeow && trick != "spinFall";
        if (vocal)
        {
            Act("meow", t);
            pendingMeow = false;
        }
        if (input.demo != "")
            Act(input.demo, t);
        if (dx != 0)
            travel = Math.Sign(travel) == Math.Sign(dx) ? travel + dx : dx;
        if (Math.Abs(travel) > 66 * unit)
        {
            flip = travel > 0;
            travel = 0;
        }
        if (p.X > area.Right - 132 * unit)
            flip = true;
        if (p.X < area.Left + 132 * unit)
            flip = false;
        if (p.Y < area.Top + 110 * unit)
            below = true;
        if (p.Y > area.Top + 160 * unit)
            below = false;
        double tx = p.X - (flip ? 127 : 17) * unit, ty = p.Y - (below ? -13 : 101) * unit;
        double vx = tx - x, vy = ty - y, dist = Math.Sqrt(vx * vx + vy * vy);
        if (input.reset || dist > 900 * dpi)
        {
            x = tx;
            y = ty;
            dist = 0;
        }
        double gain = 1 - Math.Exp(-dt * (input.grab ? 32 : 16));
        if (dist > 0)
        {
            x += vx * gain;
            y += vy * gain;
        }
        gait += (Unit(dist / (48 * unit)) - gait) * (float)(1 - Math.Exp(-dt * 14));
        double idle = t - activity;
        string state = idle > 4.72 ? "sleep" : idle > 4.15 ? "lieDown" : idle > 2 ? "sit" :
            gait > .68f ? "run" : gait > .04f ? "walk" : "idle";
        if (trick != "")
            state = trick;
        if (input.busy)
            state = "loading";
        if (input.grab)
            state = "stretch";
        if (rest > .1f && moved && state != "stretch")
            state = "wake";
        if (input.demo == "wake")
            rest = 1;
        bool down = state == "sleep" || state == "lieDown";
        rest = Unit(rest + (down ? 1.9 : -4.8) * dt);
        sit = Unit(sit + (state == "sit" ? 3 : -4) * dt);
        float run = state == "run" ? 1 : state == "walk" ? .57f : 0;
        phase += (float)dt * run * 22;
        float age = (float)(t - start);
        float cycle = Unit(age / (until - start + 1e-8));
        float spin = state == "roll" ? cycle : state == "spinFall" ? Unit(age / .86) * 2 : 0;
        float nap = state == "spinFall" ? Unit((age - .72) * 5) * Unit((1.65 - age) * 4) * .95f : rest;
        float love = state == "purr360" ? 1 - cycle : 0;
        float voice = state == "meow" ? (float)Math.Sin(Math.PI * cycle) : 0;
        int hit = state == "pawLeft" ? 1 : state == "pawRight" ? 2 : state == "pawBoth" ? 3 : 0;
        float paw = Cat.PawAmount(age, false);
        bool grab = state == "stretch";
        bool faceRight = flip;
        if (love > 0)
        {
            faceRight ^= cycle > .26 && cycle < .75;
            phase += (float)dt * 16;
            run = .52f;
        }
        int pad = (int)((side - 144 * unit) * .5f);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.TranslateTransform(pad, pad);
            g.ScaleTransform(unit, unit);
            if (faceRight)
            {
                g.TranslateTransform(144, 0);
                g.ScaleTransform(-1, 1);
            }
            if (love > 0)
                g.TranslateTransform(12 * (float)Math.Sin(cycle * Math.PI * 2), 0);
            new Cat(g, coat).Body(t, phase, run, nap, (hit & 1) != 0 ? paw : grab ? .8f : 0,
                (hit & 2) != 0 ? paw : 0, spin, love, sit, voice, grab ? 1 : 0, state == "loading", state == "spinFall");
        }
        var pose = new Pose
        {
            origin = new Point((int)Math.Round(x) - pad, (int)Math.Round(y) - pad),
            state = state,
            hit = age < dt + .001 ? hit : 0,
            voice = vocal
        };
        if (grab)
            pose.ball = new PointF(pad + (flip ? 126 : 18) * unit, pad + 100 * unit);
        return Task.FromResult(pose);
    }
}
