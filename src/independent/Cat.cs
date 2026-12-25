using System;
using System.Drawing;
using System.Drawing.Drawing2D;

sealed partial class Cat
{
    public sealed class Motion
    {
        public double windup, strike, burst;
        public double yaw, look, time, phase, speed, sit, nap, turn, tumble, reach, voice, joy, dazed;
        public int paw;
        public bool loading, yarn, sleeping;
    }
    public const double Target = 44;
    static readonly int[] coats = { 0x08080a, 0xf19437, 0xfffef9, 0xfff3d8, 0xb8c4cf, 0xb98554 };
    static readonly int[] marks = { 0x08080a, 0xbf5a19, 0x868994, 0x28232a, 0x465061, 0x503128 };
    static readonly int[] eyes = { 0xf2bd39, 0xfff6db, 0x50a8a7, 0xf3c247, 0xb2d758, 0xb7d765 };
    static readonly int[] inner = { 0x38383b, 0xa94e12, 0x95929a, 0x835c42, 0x626e7c, 0x714a32 };
    static int RGB(int color)
    {
        return color | unchecked((int)0xff000000);
    }
    static double S(double t)
    {
        return Math.Sin(t);
    }
    static double C(double t)
    {
        return Math.Cos(t);
    }
    static double Blend(double a, double b, double f)
    {
        return a + (b - a) * f;
    }
    int coat, fur, stripe, iris, border, seam;
    Basis body, face;
    V hips, shoulder, head, pivot;
    double blink;
    Motion motion;
    public V Contact
    {
        get; private set;
    }

    int Pigment(V point, int id)
    {
        if (id == Head)
            return Mask(face.Local(point - head));
        if (coat == 0 || coat == 2)
            return fur;
        if (id == Ear)
            return coat == 3 ? (V.Dot(point - head, face.right) < 0 ? stripe : RGB(0xee8738)) : fur;
        if (id >= FirstTailSegment)
        {
            int segment = id - FirstTailSegment;
            if (coat == 3)
                return segment < 8 ? fur : segment < 17 ? RGB(0xee8738) : stripe;
            return segment > 20 || (segment + 2) % 5 < 2 ? stripe : fur;
        }
        V p = body.Local(point - hips);
        if (id == Foot)
            return coat == 4 ? RGB(0xf3f5f6) : coat == 5 ? RGB(0xf4d293) : fur;
        if (id == Leg)
        {
            if (coat == 3)
                return p.x > 0 && p.y > 0 ? RGB(0xed8b35) : fur;
            return p.y < -4 && Math.Abs(p.y + 12) % 7 < 2 ? stripe : fur;
        }
        V spine = body.Local(shoulder - hips);
        double length = Math.Max(1, Math.Sqrt(V.Dot(spine, spine)));
        double u = V.Dot(p, spine) / length;
        double v = (p.y * spine.z - p.z * spine.y) / length;
        if (coat == 3)
        {
            if (u < 8 + 3 * S(.2 * v) && v > -.38 * p.x - 3)
                return stripe;
            if (u > length * .48 + 2 * C(v * .32) && v > .26 * p.x - 3 && u < length + 8)
                return RGB(0xef8832);
            if ((u - 6) * (u - 6) + (v + 9) * (v + 9) < 34 && p.x < 0)
                return RGB(0xec8434);
            return fur;
        }
        if (coat == 4 && Math.Abs(p.x) > 9 && u < 11)
        {
            double r = (u - 1) * (u - 1) + (v - 1) * (v - 1);
            if (r < 18 || (r > 55 && r < 127))
                return stripe;
            if (r < 166)
                return fur;
        }
        if (v < -6 || u > length + 4)
            return fur;
        double spacing = coat == 4 ? 10 : 7.5;
        double s = (u + 2.5 * S(v * .15) + 1.6) / spacing;
        return Math.Abs(s - Math.Round(s)) < Math.Min(.23, (v + 6) * .013) ? stripe : fur;
    }
    int Mask(V p)
    {
        double ax = Math.Abs(p.x), y = p.y, z = p.z;
        if (coat == 3)
        {
            double divide = 3 * S(z * .15) + y * .12;
            if (p.x < divide - 2 && y > 5 + .01 * z * z - .3 * ax)
                return Eyes(p, stripe);
            if (p.x > divide + 1 && y > 4 + .012 * z * z - .26 * ax)
                return Eyes(p, RGB(0xee8a37));
        }
        if (coat == 2 && z > 0 && y > 0)
        {
            double u = ax / 9.1, down = z * .72 - y * .70;
            if (u < 1 && down > -1.7 - 5.8 * Math.Sqrt(4 * u * (1 - u)) && down < 9 - 10.7 * u * Math.Sqrt(u))
                return stripe;
        }
        int tone = fur;
        if ((coat == 1 || coat >= 4) && z > 5)
        {
            if (y > 5 && (ax < (y - 5) * .17 || Math.Abs(ax - 4.7 - .22 * y) < (y - 6) * .15))
                tone = stripe;
            if (ax > 15 && Math.Abs(Math.Abs(y + .25 * (ax - 15) + 3.5) - 2.2) < 1.2)
                tone = stripe;
            if (coat >= 4 && y < -3 && ax * ax / 91 + (y + 9) * (y + 9) / 22 < 1)
                tone = coat == 4 ? RGB(0xf0f3f4) : RGB(0xf9dbab);
        }
        return Eyes(p, tone);
    }
    int Eyes(V p, int tone)
    {
        if (p.z < 6)
            return tone;
        double u = Math.Abs(p.x) - 8.85, v = p.y + 1.25;
        if (Math.Abs(u) < 5.6 && Math.Abs(v) < 6)
        {
            if (motion.dazed > .05)
            {
                double a = Math.Atan2(v, u), r = Math.Sqrt(u * u + v * v);
                if (r < 5.5 && Math.Cos(3.1 * r - a) > .04)
                    return coat == 0 ? iris : RGB(0x261821);
            }
            else if (blink > .82)
            {
                double line = (motion.nap > .45 ? -1 : 1) * (1.8 - .15 * u * u);
                if (Math.Abs(v - line) < 1.05 && Math.Abs(u) < 4.65)
                    return coat == 0 ? iris : RGB(0x341b17);
            }
            else
            {
                double f = v / (1 - blink), r = u * u * 1.09 + f * f * .91;
                if (r < 22.8)
                    return r > 10.8 ? iris : RGB(coat == 0 ? 0x08080a : 0x231617);
            }
        }
        if (motion.voice > .08 && p.y < -4)
        {
            double t = (p.y + 9) / motion.voice;
            if (p.x * p.x + t * t < 22)
                return t < -1 ? RGB(0xf88688) : RGB(0x881c2c);
        }
        return tone;
    }
    void Limb(V start, V joint, V end, float a, float b, int id)
    {
        for (int i = 0; i <= 10; i++)
        {
            double f = i * .1;
            Ball(V.Curve(start, joint, end, f), (float)Blend(a, b, f), id);
        }
    }
    void PoseLeg(int sign, bool front, Motion m)
    {
        double cycle = m.phase + (sign < 0 ? Math.PI : 0) + (front ? 0 : Math.PI * .88);
        double stride = 16 * m.speed * (.83 + .17 * m.speed);
        double rise = Math.Max(0, C(cycle)) * 9 * m.speed;
        double length = (front ? 16 : -15) + stride * S(cycle);
        double spread = front ? 8.3 : 9.4;
        double crouch = m.sit;
        spread -= crouch * (front ? .25 : .4);
        if (!front)
            length = Blend(length, -1, crouch);
        else
            length = Blend(length, 10, crouch);
        length = Blend(length, front ? 20 : -2, m.nap);
        double lift = 4.7 + rise - (front ? 0 : 1.5 * crouch);
        bool active = front && (m.paw == 3 || (sign > 0 ? m.paw == 1 : m.paw == 2));
        if (m.yarn && active)
        {
            spread = 10;
            length += 16;
            lift += 7;
        }
        V end = pivot + body.At(sign * spread, lift, length);
        if (active && !m.yarn)
        {
            // Lead with the wrist. The elbow follows below it as the arm fans out.
            V raised = shoulder + new V(sign * 36, -14, 11);
            V target = pivot + body.At(m.paw == 3 ? sign * 5.2 : 0, 4.6, Target);
            end += (raised - end) * m.windup + (target - end) * m.strike;
            end += new V(sign * 15, 18, 26) * (m.windup * m.strike);
        }
        V baseJoint = (front ? shoulder : hips) + body.At(sign * 8, -1, 0);
        if (!front && crouch > .01)
            Oval(baseJoint + body.At(0, 0, 3), body, 8 + 2 * crouch, 9 + 4 * crouch, 9 + 3 * crouch, Leg);
        V mid = V.Mix(baseJoint, end, .48) + body.At(0, -3, front ? -6 : 6);
        if (active && !m.yarn)
            mid += new V(sign * 4, 6, 14) * m.windup + body.At(0, -2, 6) * m.strike;
        Limb(baseJoint, mid, end, front ? 7.8f : 8.5f, 5.1f, Leg);
        Oval(end, body, 5.25, 4.9, 6.4, Foot);
        if (active)
            Contact = m.paw == 3 && !m.yarn ? pivot + body.At(0, 4.6, Target) : end;
    }
    void TailCurve(Motion m)
    {
        double flat = Math.Max(m.sit, m.nap);
        double wag = S(m.time * 2.7 - .7) * .7 + S(m.time * 1.3) * .3;
        double side = 12 * wag + 9;
        double curl = -Math.Tanh(S(m.yaw) * 5 - 1.25);
        V root = hips + body.At(0, 1, -7);
        V a = root + body.At(2, Blend(0, -10, flat), -11);
        V b = pivot + body.At(Blend(side, 28 * curl, flat), Blend(53 - 32 * m.speed, 2, flat), Blend(-43 - 9 * m.speed, -17, flat));
        V tip = pivot + body.At(Blend(side + 7 * S(m.time * 3.8), (46 + 4 * wag) * curl, flat),
            Blend(66 - 49 * m.speed + 5 * wag, 3 + wag, flat), Blend(-34 - 32 * m.speed, -20 + 4 * wag, flat));
        tip += new V((m.paw == 2 ? 10 : -18) * m.windup, -6 * m.strike, 0);
        for (int i = 0; i <= 24; i++)
        {
            double k = i / 24.0;
            V p = V.Mix(V.Curve(root, a, b, k), V.Curve(a, b, tip, k), k);
            Ball(p, (float)(4.6 - 2.22 * k), FirstTailSegment + i);
        }
    }
    void Build(Motion m)
    {
        motion = m;
        double speed = m.speed, slump = m.nap, sit = m.sit * (1 - slump);
        double breath = S(m.time * 3.1) * .83;
        double lift = speed * (1 - C(2 * m.phase)) * 1.65;
        double yaw = m.yaw + m.turn;
        double tilt = m.tumble;
        body = new Basis(yaw, 0, tilt);
        pivot = new Basis(0, 0, 0).At(0, 26 * (1 - C(tilt)), 0);
        double lounge = Math.Max(slump, m.reach * .58);
        double side = m.paw == 1 ? 1 : m.paw == 2 ? -1 : 0;
        double raise = m.windup * (m.paw == 3 ? 11 : 5);
        V lean = new V(-side * 2 * m.windup, -raise, 0) + body.At(0, -12, 5) * m.strike;
        hips = pivot + body.At(0, Blend(24 + lift - 11 * sit, 13, slump), -13);
        shoulder = pivot + body.At(0, Blend(26 + lift + breath + 6 * sit, 11 + breath, lounge), 12 - 9 * sit);
        shoulder += lean;
        double pitch = Blend(.17 + .07 * S(m.phase) * speed + .27 * m.voice, .18, slump);
        double roll = .035 * S(m.time * 2.4) + .08 * speed * S(m.phase) - .17 * slump;
        face = new Basis(m.look * (1 - .65 * m.windup) + m.turn, pitch - .15 * m.strike, tilt + roll + side * .11 * m.windup);
        head = pivot + body.At(0, Blend(47 + lift + breath - 8 * speed + 5 * sit + 4 * m.voice, 18 + breath, lounge),
            21 - 9 * sit + speed * 6 + 3 * m.reach);
        head += lean + body.At(0, -4, 1) * m.strike;
        double k = Math.Abs(m.time % 3.8 - 2.3);
        blink = Math.Max(slump, Math.Max(0, 1 - k / .125));
        blink = Math.Max(blink, Math.Max(m.voice, m.joy));
        blink *= 1 - Math.Max(m.windup, m.strike);
        TailCurve(m);
        Limb(hips, V.Mix(hips, shoulder, .5) + body.At(0, 4, 0), shoulder, (float)(15.8 + 3 * sit), (float)(15 + 2 * sit), Body);
        Limb(shoulder, V.Mix(shoulder, head, .5), head, 14, 11, Body);
        Contact = pivot + body.At(0, 5, 15);
        for (int s = -1; s <= 1; s += 2)
        {
            PoseLeg(s, false, m);
            PoseLeg(s, true, m);
        }
        Oval(head, face, 21.3, 19, 18.3, Head);
        for (int s = -1; s <= 1; s += 2)
        {
            double flick = Math.Pow(Math.Max(0, C(3 * m.time + s * 1.7)), 18);
            V root = head + face.At(s * 9.7, 10, 0);
            V tip = head + face.At(s * (11.8 + 1.5 * flick + 3 * slump), 30 - 3 * flick - 6 * slump, -1);
            for (int j = 0; j <= 15; j++)
            {
                double f = j / 15.0;
                Oval(V.Mix(root, tip, f), face, 10.9 - 8.2 * f * (.38 + .62 * f), 8 - 5.3 * f, 8 - 5.9 * f, Ear);
            }
        }
    }
    public void Draw(Graphics g, int id, Motion m)
    {
        coat = id;
        fur = RGB(coats[id]);
        stripe = RGB(marks[id]);
        iris = RGB(eyes[id]);
        seam = RGB(inner[id]);
        border = RGB(id == 2 ? 0x84828e : id == 3 ? 0x8c6b5c : 0xfaf9f5);
        Clear();
        Build(m);
        Shadow(g, m);
        Paint(g);
        Accents(g, m);
    }
}
