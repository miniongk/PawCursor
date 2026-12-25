using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;

partial class DesktopCat
{
    Cat model;
    int density;
    Task BeginRenderer()
    {
        return Task.FromResult(0);
    }
    void EndRenderer()
    {
        if (model != null)
            model.Dispose();
    }
    Point old;
    int direction;
    bool pendingMeow;
    bool hitPlayed;
    int queuedPaw;
    static bool IsPat(string name)
    {
        return name == "pawLeft" || name == "pawRight" || name == "pawBoth";
    }
    double x, y, activity, reversed = -10, energy, nextShake, until, start;
    double phase, gait, rest, sit, yaw, look, heading, facing;
    string trick = "";
    const double Circle = 2 * Math.PI;
    static double Limit(double value)
    {
        return Math.Max(0, Math.Min(1, value));
    }
    static double Ease(double x)
    {
        x = Limit(x);
        return x * x * (3 - 2 * x);
    }
    static double Delta(double angle)
    {
        return Math.IEEERemainder(angle, Circle);
    }
    static double Approach(double current, double goal, double factor)
    {
        return current + (goal - current) * factor;
    }
    void Act(string name, double t)
    {
        hitPlayed = false;
        queuedPaw = 0;
        trick = name;
        start = t;
        double duration = .8;
        switch (name)
        {
            case "pawLeft":
            case "pawRight":
            case "pawBoth":
                duration = name == "pawBoth" ? .42 : .36;
                break;
            case "roll":
                duration = .64;
                break;
            case "meow":
                duration = .77;
                break;
            case "spinFall":
                duration = 2.45;
                break;
            case "purr360":
                duration = 2.12;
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
        float unit = scale * dpi;
        if (input.reset)
        {
            old = p;
            activity = t;
            gait = sit = rest = phase = 0;
            trick = "";
            energy = 0;
            direction = 0;
            pendingMeow = false;
            queuedPaw = 0;
            facing = -1;
            yaw = heading = -.72;
            look = -.46;
            x = p.X;
            y = p.Y;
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
        // A second click must not rewind the paw just before the first impact.
        if (input.grab && IsPat(trick))
        {
            trick = "";
            queuedPaw = 0;
        }
        if (input.press > 0 && !input.grab)
            queuedPaw = input.press;
        if (queuedPaw > 0 && (!IsPat(trick) || hitPlayed))
            Act(actions[2 + queuedPaw], t);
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

        // Follow the contact point rather than the centre of a rectangular sprite.
        // The head changes direction first. Angular damping takes the shortest arc.
        double vx = (p.X - x) / unit, vy = (p.Y - y) / unit;
        double distance = Math.Sqrt(vx * vx + vy * vy);
        if (distance > 780)
        {
            x = p.X;
            y = p.Y;
            distance = 0;
        }
        double speed = distance * (1 - Math.Exp(-dt * 13)) / dt;
        double lastMove = t - activity;
        if (distance > 3 && lastMove < .22)
        {
            heading = Math.Atan2(vx, vy);
            if (Math.Abs(vx) > 4)
                facing = Math.Sign(vx);
        }
        else if (lastMove > .36 || input.press != 0 || input.volume != 0)
        {
            heading = facing * .69;
        }
        if (p.X < area.Left + 45 * unit)
            heading = -1.05;
        if (p.X > area.Right - 45 * unit)
            heading = 1.05;
        if (p.Y < area.Top + 55 * unit && distance > 2)
            heading = Math.PI;
        if (input.grab)
            heading = facing * .66;
        // Keep the near eye readable in profile without flattening a rear view.
        double neck = heading - .26 * Math.Sin(heading);
        if (lastMove > .34 || input.press != 0 || input.grab || trick == "meow")
            neck = facing * .45;
        yaw += Delta(heading - yaw) * (1 - Math.Exp(-dt * 10));
        look += Delta(neck - look) * (1 - Math.Exp(-dt * 18));
        look = yaw + Math.Max(-.84, Math.Min(.84, Delta(look - yaw)));
        double follow = 1 - Math.Exp(-dt * (input.grab || input.press > 0 ? 38 : 13));
        x = Approach(x, p.X, follow);
        y = Approach(y, p.Y, follow);
        gait = Approach(gait, Limit(speed / 302), 1 - Math.Exp(-dt * 16));
        string state = lastMove > 5.2 ? "sleep" : lastMove > 4.08 ? "lieDown" : lastMove > 1.9 ? "sit" :
            gait > .63 ? "run" : gait > .035 ? "walk" : "idle";
        if (trick != "")
            state = trick;
        if (input.busy && !IsPat(trick))
            state = "loading";
        if (input.grab)
            state = "stretch";
        if (rest > .08 && moved && state != "stretch" && !IsPat(state))
            state = "wake";
        if (input.demo == "wake")
            rest = 1;
        bool down = state == "sleep" || state == "lieDown";
        rest = Limit(rest + (down ? 1.12 : -3.68) * dt);
        sit = Limit(sit + (state == "sit" || down ? 2.45 : -3.3) * dt);
        double age = t - start, cycle = Limit(age / Math.Max(.001, until - start));
        int hit = state == "pawLeft" ? 1 : state == "pawRight" ? 2 : state == "pawBoth" ? 3 : 0;
        // The two-paw lift takes longer. Sound and ink rays start at contact.
        double impact = hit == 3 ? .198 : .158;
        bool landed = hit != 0 && !hitPlayed && age >= impact;
        if (landed)
            hitPlayed = true;
        double strike = Ease((age - impact + .07) / .07);
        double up = hit == 0 ? 0 : Ease(age / (impact - .088)) * (1 - strike);
        double downstroke = hit == 0 ? 0 : strike * (1 - Ease((age - impact - .046) / .144));
        bool grab = state == "stretch", fall = state == "spinFall", rolling = state == "roll", happy = state == "purr360";
        double running = state == "run" ? Math.Max(.8, gait) : state == "walk" ? Math.Max(.22, gait) : 0;
        if (happy)
            running = .45;
        double crouch = Ease(rest);
        if (fall)
            crouch = Ease((age - .84) / .32) * Ease((2.45 - age) / .4);
        if (rolling)
            crouch = .88 * Math.Sin(cycle * Math.PI);
        phase = (phase + dt * (8 + 17 * running) * (running > 0 ? 1 : 0)) % Circle;
        var m = new Cat.Motion
        {
            time = t,
            phase = phase,
            yaw = yaw,
            look = look,
            speed = running,
            sit = Ease(sit),
            nap = crouch,
            sleeping = state == "sleep",
            turn = happy ? Circle * Ease(cycle) : fall ? 2 * Circle * Ease(age / 1.07) : 0,
            tumble = rolling ? Circle * Ease(cycle) : fall ? 1.04 * crouch : 0,
            joy = happy ? Math.Sin(Math.PI * cycle) : 0,
            voice = state == "meow" ? Math.Sin(Math.PI * cycle) : 0,
            dazed = fall ? crouch : 0,
            loading = state == "loading",
            paw = grab ? 3 : hit,
            yarn = grab,
            reach = grab ? 1 : 0,
            windup = up,
            strike = downstroke,
            burst = hit != 0 && age >= impact ? Limit(1 - (age - impact) / .106) : 0
        };
        int need = unit > 1.85 ? 3 : 2;
        if (model == null || need != density)
        {
            if (model != null)
                model.Dispose();
            model = new Cat(need);
            density = need;
        }
        float ox = side * .5f, oy = side * .68f;
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.TranslateTransform(ox, oy);
            g.ScaleTransform(unit, unit);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            model.Draw(g, coat, m);
        }
        double anchor = grab ? 37 : Cat.Target;
        double cx = x - unit * anchor * Math.Sin(yaw), cy = y - unit * (anchor * .36 * Math.Cos(yaw) + 3);
        if (p.Y < area.Top + 105 * unit)
            cy += Math.Max(0, area.Top + 105 * unit - p.Y);
        var pose = new Pose
        {
            origin = new Point((int)Math.Round(cx - ox), (int)Math.Round(cy - oy)),
            state = state,
            hit = landed ? hit : 0,
            voice = vocal
        };
        if (grab)
            pose.ball = new PointF(ox + unit * (model.Contact.x - (float)Math.Cos(yaw) * 10), oy + unit * (model.Contact.y + 6));
        return Task.FromResult(pose);
    }
}
