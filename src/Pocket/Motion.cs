using System;

namespace Pocket
{
    internal struct Vec
    {
        public readonly double X, Y;
        public Vec(double x, double y) { X = x; Y = y; }
        public double Length { get { return Math.Sqrt(X*X + Y*Y); } }
        public static Vec operator +(Vec a, Vec b) { return new Vec(a.X+b.X,a.Y+b.Y); }
        public static Vec operator -(Vec a, Vec b) { return new Vec(a.X-b.X,a.Y-b.Y); }
        public static Vec operator *(Vec a, double b) { return new Vec(a.X*b,a.Y*b); }
        public Vec Limit(double distance)
        {
            double d = Length;
            return d <= distance || d < 1e-7 ? this : this * (distance/d);
        }
    }

    internal static class MathEx
    {
        public const double Tau = Math.PI * 2;
        public static double Clamp(double x, double a, double b) { return Math.Max(a, Math.Min(b, x)); }
        public static double Sat(double x) { return Clamp(x,0,1); }
        public static double Smooth(double start, double end, double v)
        {
            double t = Sat((v-start)/(end-start));
            return t*t*(3-2*t);
        }
        public static double Lerp(double a, double b, double t) { return a+(b-a)*t; }
        public static double Damp(double a, double b, double rate, double dt)
        { return Lerp(a,b,1-Math.Exp(-rate*dt)); }
        public static double Bell(double a, double peak, double b, double v)
        { return Smooth(a,peak,v)*(1-Smooth(peak,b,v)); }
    }

    // Locations are ground contacts in logical pixels. The renderer adds height above each contact.
    internal enum Cue { None, Pop, Love, Tumble, Cheer, Nap, Wave }
    internal enum Stage { Ground, Gather, Air, Land }
    internal struct Frame
    {
        public Vec Foot;
        public double Time, Height, ScaleX, ScaleY, Tilt, Spin, Bend;
        public double LookX, LookY, Lid, Drowse, Smile, Wow, Blush, Beat;
        public double Dust, DustStrength, Sparks, Hearts, Crown, SleepPuff;
        public double Cheer, Sway, Landing, Wake, Tuck, Awe, Grin;
        // View angles in degrees. Positive yaw faces right and positive pitch looks down.
        public double Yaw, Pitch;
        public int Direction;
        public bool Flying;
    }

    // Movement only changes the ground coordinate during flight. A member of a
    // formation can perform a second, local jump without changing its own slot.
    internal sealed class Jumper
    {
        const double ContactTime = .092, CueHold = .32;
        Vec localFoot;
        Jumper carrier;
        public Vec Foot { get { return carrier == null ? localFoot : localFoot + carrier.Foot; } }
        public Stage Phase { get; private set; }
        public Cue Playing { get; private set; }
        public double Sleep { get; private set; }
        public double Clock { get; private set; }
        public int Landings { get; private set; }
        public bool Quiet
        {
            get
            {
                return Phase == Stage.Ground && Playing == Cue.None && queued == Cue.None
                    && Sleep < .001 && sinceLanding > .3 && sinceWake > .45 && expression == 0 && expressionTo == 0
                    && (carrier == null || carrier.Quiet);
            }
        }
        public bool Dozing { get { return Sleep > .99 && forcedNap; } }
        public bool Airborne { get { return Phase == Stage.Air || (carrier != null && carrier.Airborne); } }
        // A passenger can start its next gesture as soon as the current local
        // arc settles. The shared trajectory places no constraint on that time.
        internal double ReadyIn
        {
            get
            {
                double wait = Playing == Cue.None ? 0 : Math.Max(0,CueHold-actionTime);
                if (Phase == Stage.Gather) return Math.Max(wait,prepare-phaseTime+duration+ContactTime);
                if (Phase == Stage.Air) return Math.Max(wait,duration-phaseTime+ContactTime);
                if (Phase == Stage.Land) return Math.Max(wait,ContactTime-phaseTime);
                return wait;
            }
        }
        public double Unit = 1;
        public double MaxRise = 62;
        internal bool Vault; // one reserved flight over the kitten, never a group cue
        // Position of the highest safe *resting* foot in device coordinates.
        internal double Ceiling = Double.NegativeInfinity;
        internal double StretchLimit = 1.24;
        internal double EyeHeight = 32;
        internal bool Classic;

        readonly double seed, offset;
        Vec target, destination, aim, look;
        double phaseTime, prepare, duration, amplitude, roll, slope, travel, lastPower, flightPower, load;
        double actionTime, quietTime, delay, sinceLanding, sinceWake, wakePower;
        double lean, ear, earSpeed, turn, rest, angle, blinkAt, nextIdle, idleBeat;
        double yawTarget, pitchTarget, yaw, pitch;
        double expression, expressionFrom, expressionTo, expressionAge, expressionHold;
        int sign, queuedSign, blinkCount;
        Cue queued, jumpCue;
        bool forcedNap, wasFlying, blending, doubleBlink;
        Frame previousGesture;

        public Jumper(int index)
        {
            seed = index * 1.648;
            offset = Math.Sin(seed+.37);
            Reset(new Vec());
        }
        public void Reset(Vec at,Jumper transport=null)
        {
            carrier = transport;
            Pin(at);
            aim = localFoot + new Vec(28*Unit,-34*Unit);
            look = new Vec();
            phaseTime = actionTime = quietTime = delay = 0;
            ear = earSpeed = lean = turn = angle = roll = rest = Sleep = Clock = 0;
            yaw = pitch = yawTarget = pitchTarget = 0;
            expression = expressionFrom = expressionTo = expressionAge = expressionHold = 0;
            idleBeat = sinceLanding = sinceWake = 50;
            blinkCount = Landings = 0;
            sign = queuedSign = 1;
            wakePower = lastPower = flightPower = amplitude = 0;
            Vault = false;
            Playing = queued = jumpCue = Cue.None;
            Phase = Stage.Ground;
            forcedNap = wasFlying = blending = doubleBlink = false;
            blinkAt = 2.42 + .93*Math.Sin(seed);
            nextIdle = 4.3 + .61*Math.Sin(seed);
        }

        // Re-anchoring a live figure keeps its expression, cue and vertical motion.
        internal void Pin(Vec at)
        {
            target = destination = localFoot = at;
            slope = 0;
        }
        public void Trigger(Cue cue, int direction, double after)
        {
            if (cue == Cue.None) return;
            if (cue != Cue.Nap) Stimulate();
            if (Classic && expressionTo != 0) Express(0,0);
            queued = cue;
            queuedSign = direction < 0 ? -1 : 1;
            delay = Math.Max(0,after);
        }

        // A single signed channel crosses the neutral print when changing faces.
        // Positive is the open-mouthed cheer, negative is the toothy smile.
        void Express(double value,double hold)
        {
            expressionFrom = expression;
            expressionTo = value;
            expressionAge = 0;
            expressionHold = hold;
            if (value == 0) return;
            idleBeat = 50;
            nextIdle = Math.Max(nextIdle,Clock+hold+.5);
            // Finish a closing eyelid before changing the print. Defer an
            // upcoming blink and omit a second blink that has not started yet.
            if (blinkAt > Clock+.041) blinkAt = Math.Max(blinkAt,Clock+hold+.38);
            else
            {
                if (Clock < blinkAt+.132) doubleBlink = false;
                expressionAge = Math.Min(0,Clock-blinkAt-(doubleBlink ? .248 : .092));
            }
        }
        internal void ClearExpression() { if (Classic) Express(0,0); }
        internal void PreviewExpression(int id)
        {
            if (!Classic || (id != 2 && id != 3)) return;
            if (Playing != Cue.None)
            {
                previousGesture = Read();
                blending = true;
                actionTime = 0;
            }
            Playing = queued = Cue.None;
            Express(id == 2 ? 1 : -1,.94);
        }
        void UpdateExpression(double dt)
        {
            if (expression == 0 && expressionTo == 0) return;
            expressionAge += dt;
            double t = expressionAge;
            if (expressionTo == 0)
                expression = expressionFrom*(1-MathEx.Smooth(0,.09,t));
            else if (t > expressionHold)
            {
                expression = expressionTo*(1-MathEx.Smooth(expressionHold,expressionHold+.26,t));
                if (expression == 0) expressionTo = 0;
            }
            else if (expressionFrom*expressionTo < 0)
                expression = t < .085 ? expressionFrom*(1-MathEx.Smooth(0,.085,t))
                    : expressionTo*MathEx.Smooth(.085,.225,t);
            else expression = MathEx.Lerp(expressionFrom,expressionTo,MathEx.Smooth(0,.14,t));
        }
        public void Stimulate()
        {
            if (Sleep > .22 && sinceWake > .5)
            {
                sinceWake = 0;
                wakePower = Sleep;
                earSpeed -= 105*wakePower;
            }
            forcedNap = false;
            quietTime = 0;
            if (queued == Cue.Nap) queued = Cue.None;
        }
        void Fire()
        {
            // Preserve only the interrupted pose. Never blend a prior position
            // or orientation into a new flight or a fixed desktop placement.
            bool interrupted = Playing != Cue.None;
            if (interrupted) previousGesture = Read();
            blending = interrupted;
            Cue cue = queued;
            queued = Cue.None;
            sign = queuedSign;
            quietTime = actionTime = 0;
            idleBeat = 50;
            forcedNap = cue == Cue.Nap;
            Playing = forcedNap ? Cue.None : cue;
        }
        static double Span(Cue act)
        {
            switch(act)
            {
                case Cue.Love: return 1.36;
                case Cue.Cheer: return 1.52;
                case Cue.Tumble: return .95;
                case Cue.Wave: return .9;
                case Cue.Pop: return .8;
                default: return 0;
            }
        }

        // Scene advances the carrier and all five passengers together. Standalone
        // users get the same maximum integration step even on a stalled UI timer.
        public void Update(double dt, Vec desired, Vec pointer)
        {
            dt = MathEx.Clamp(dt,0,.12);
            int count = (int)Math.Ceiling(dt*120);
            for (int i=0; i<count; i++) Advance(dt/count,desired,pointer);
        }
        internal void Advance(double dt, Vec desired, Vec pointer)
        {
            target = carrier == null ? desired : localFoot;
            aim = carrier == null ? pointer : pointer-carrier.Foot;
            Clock += dt;
            actionTime += dt;
            delay -= dt;
            sinceLanding += dt;
            sinceWake += dt;
            quietTime += dt;
            idleBeat += dt;
            double dist = (target-localFoot).Length/Unit;
            bool travelling = dist > 1.6 || (carrier != null && carrier.Phase != Stage.Ground);
            if (travelling)
            {
                quietTime = 0;
                if (forcedNap) Stimulate();
            }
            if (Playing != Cue.None && actionTime >= Span(Playing)) Playing = Cue.None;
            if (Clock >= blinkAt+.35)
            {
                blinkCount++;
                doubleBlink = blinkCount%4 == 2;
                blinkAt = Clock + 2.2 + .87*Math.Sin(seed+blinkCount*4.61) + .48*Math.Cos(blinkCount*1.3);
                if (Classic && expressionTo != 0)
                    blinkAt = Math.Max(blinkAt,Clock+expressionHold-expressionAge+.38);
            }
            if (Clock >= nextIdle && Phase == Stage.Ground && Playing == Cue.None && !travelling)
            {
                idleBeat = 0;
                nextIdle = Clock + 4.8 + 1.64*Math.Cos(Clock+seed);
            }
            bool sleepy = forcedNap || quietTime > 16;
            Sleep = MathEx.Damp(Sleep,sleepy ? 1 : 0,sleepy ? (forcedNap ? 4.4 : 2.9) : 11,dt);
            if (Sleep < .00005) Sleep = 0;

            Move(dt,travelling);

            // One impact for a real contact. A local landing during a shared
            // flight cannot throw dust or compress the figure against empty air.
            bool flying = Airborne;
            if (flying)
            {
                double power = Phase == Stage.Air ? amplitude/47 : 0;
                if (carrier != null && carrier.Phase == Stage.Air)
                    power = Math.Max(power,carrier.amplitude/47);
                if (!wasFlying)
                {
                    flightPower = 0;
                    earSpeed -= 152*power;
                }
                flightPower = Math.Max(flightPower,MathEx.Clamp(power,.24,1));
            }
            else if (wasFlying)
            {
                Landings++;
                sinceLanding = 0;
                lastPower = flightPower;
                earSpeed += 240*lastPower;
            }
            wasFlying = flying;
            if (Classic) UpdateExpression(dt);
            Pose(dt);
        }

        void Begin(Vec delta, Cue cue)
        {
            double dist = delta.Length / Unit;
            bool linking = sinceLanding < .18;
            Phase = Stage.Gather;
            phaseTime = 0;
            jumpCue = cue;
            bool trick = cue == Cue.Tumble || cue == Cue.Cheer || cue == Cue.Pop || cue == Cue.Wave;
            prepare = trick ? (cue == Cue.Tumble ? .126 : .098) : linking ? .036 : .068;
            // In a sequence the recoil from one contact primes the next leap.
            // Only add a small amount of extra squash when the two overlap.
            load = trick ? .166 : linking ? .042 : .114;
            double flight = Math.Sqrt(MathEx.Sat(dist/660));
            duration = .149 + .17*flight;
            amplitude = 6.5 + 35.5*flight;
            if (trick)
            {
                amplitude = cue == Cue.Tumble ? 54 : cue == Cue.Cheer ? 46 : cue == Cue.Wave ? 30 : 34;
                duration = cue == Cue.Tumble ? .52 : cue == Cue.Cheer ? .415 : .337;
            }
            if (Vault) { duration = .59; amplitude = 131; prepare = .114; load = .19; }
            if (cue == Cue.None && dist > 2) sign = delta.X < 0 ? -1 : 1;
            slope = MathEx.Clamp(delta.X/(Unit*104),-1,1);
        }

        // The horizontal speed falls to zero at touchdown. Each remaining arc
        // has a finite range, including when the pointer reverses in mid-air.
        static double Progress(double t)
        {
            return t*t*(3-2*t);
        }
        void Fly(double dt)
        {
            double before = MathEx.Sat(phaseTime/duration);
            double t = MathEx.Sat((phaseTime+dt)/duration);
            double q = Progress(before), p = Progress(t);
            double remain = Math.Max(0,1-q);
            Vec intended = localFoot + (target-localFoot).Limit(travel*remain);
            double steer = (1-.75*MathEx.Smooth(.48,.93,before))*(1-MathEx.Smooth(.88,.97,before));
            destination += (intended-destination).Limit(5.4*travel*steer*Math.Sqrt(remain)*dt/duration);
            if (remain > 1e-10)
                localFoot += (destination-localFoot) * MathEx.Sat((p-q)/remain);
            if (jumpCue == Cue.None && remain > .15)
            {
                double direction = (destination.X-localFoot.X)/(Unit*104*remain);
                slope = MathEx.Damp(slope,MathEx.Clamp(direction,-1,1),22,dt);
            }
            if (jumpCue == Cue.Tumble)
                roll = sign*360*MathEx.Smooth(.022,.974,t);
        }

        // Consume fractional phase boundaries instead of dropping time at every
        // take-off and landing. Linked hops keep their timing at 24 to 144 Hz.
        void Move(double dt, bool travelling)
        {
            while (dt > 1e-9)
            {
                Vec delta = target-localFoot;
                if (Phase == Stage.Ground)
                {
                    bool fired = delay <= 1e-9 && queued != Cue.None && (Playing == Cue.None || actionTime > CueHold)
                        && !(queued == Cue.Nap && travelling);
                    if (fired) Fire();
                    if (delta.Length <= 1.6*Unit && (!fired || Playing == Cue.None || Playing == Cue.Love)) return;
                    Begin(delta,fired ? Playing : Cue.None);
                }
                double span = Phase == Stage.Gather ? prepare : Phase == Stage.Air ? duration :
                              delta.Length > 20*Unit ? .042 : ContactTime;
                double step = Math.Min(dt,Math.Max(0,span-phaseTime));
                if (Phase == Stage.Air) Fly(step);
                dt -= step;
                phaseTime += step;
                if (phaseTime+1e-9 < span) return;
                phaseTime = 0;
                if (Phase == Stage.Gather)
                {
                    double speed = MathEx.Lerp(740,2360,MathEx.Smooth(4,380,delta.Length/Unit));
                    travel = duration*speed*Unit;
                    destination = localFoot + delta.Limit(travel);
                    Phase = Stage.Air;
                    if (Classic && jumpCue == Cue.Cheer && Playing == Cue.Cheer && queued == Cue.None)
                        Express(1,.79);
                }
                else if (Phase == Stage.Air)
                {
                    localFoot = destination;
                    roll = 0;
                    Phase = Stage.Land;
                    if (Classic && jumpCue == Cue.Pop && Playing == Cue.Pop && queued == Cue.None)
                        Express(-1,.43);
                }
                else Phase = Stage.Ground;
            }
        }

        double TravelTilt()
        {
            switch (Phase)
            {
                case Stage.Gather: return -5*slope*MathEx.Smooth(0,prepare,phaseTime);
                case Stage.Air: return slope*(10-17*MathEx.Smooth(.55,.95,phaseTime/duration));
                case Stage.Land: return -6*slope;
                default: return 0;
            }
        }
        void Pose(double dt)
        {
            double desiredLean = TravelTilt();
            if (carrier != null) desiredLean += carrier.TravelTilt()*(.9+.1*offset);
            double wantTurn = 0;
            if (Playing == Cue.Love) wantTurn = -11*sign*MathEx.Bell(0,.29,1.15,actionTime);
            if (Playing == Cue.Cheer) wantTurn = 13*CheerSway;
            if (Playing == Cue.Wave || Playing == Cue.Pop)
                wantTurn = 12*sign*Math.Sin(actionTime*8.5)*MathEx.Bell(0,.29,.8,actionTime);
            if (idleBeat < 1.4 && Playing == Cue.None)
                wantTurn += 8*Math.Cos(seed+Clock*.25)*MathEx.Bell(.02,.4,1.35,idleBeat);
            wantTurn += WakePulse*4.8;
            turn = MathEx.Damp(turn,wantTurn,19,dt);
            lean = MathEx.Damp(lean,desiredLean,19,dt);
            Vec sight = (aim-localFoot)*(1/Unit) + new Vec(0,EyeHeight+Rise);
            Vec focus = (sight*(1.0/57)).Limit(1);
            look += (focus-look)*(1-Math.Exp(-dt*22));
            TurnHead(sight,dt);
            rest = MathEx.Damp(rest,MathEx.Smooth(5,10,quietTime),2,dt);
            double leanGoal = (lean+turn+look.X*2)*(1-Sleep) - Sleep*10;
            double oldAngle = angle;
            angle = MathEx.Damp(angle,leanGoal,30,dt);
            // Underdamped attachment driven by head rotation and contact impulses.
            // Integrate velocity in degrees/second, independent of the render rate.
            earSpeed += (-205*ear - 14*earSpeed)*dt - 5.4*(angle-oldAngle);
            ear = MathEx.Clamp(ear+earSpeed*dt,-30,30);
        }

        void TurnHead(Vec sight,double dt)
        {
            // Each member uses its own eye-to-pointer vector. A cursor between
            // neighbours makes them turn toward each other, even during pursuit.
            double x = sight.X, y = sight.Y;
            double distance = 103+(carrier == null ? 0 : 4*offset);
            double horizontal = 50*x/Math.Sqrt(x*x+.18*y*y+distance*distance);
            double vertical = 13*y/Math.Sqrt(y*y+.055*x*x+74*74);
            horizontal *= 1-Sleep;
            vertical = MathEx.Lerp(vertical,10.5,Sleep)-3.1*WakePulse;

            // The eye filter has only one stage. The two head filters make the
            // neck follow a little later and come to rest without overshooting.
            double response = 15.4+(carrier == null ? 0 : 1.1*offset);
            response *= 1+.27*MathEx.Smooth(40,97,Math.Abs(horizontal-yaw));
            yawTarget = MathEx.Damp(yawTarget,horizontal,response*1.48,dt);
            pitchTarget = MathEx.Damp(pitchTarget,MathEx.Clamp(vertical,-13,13),20,dt);
            double oldYaw = yaw;
            yaw = MathEx.Damp(yaw,yawTarget,response,dt);
            pitch = MathEx.Damp(pitch,pitchTarget,response*.90,dt);
            earSpeed -= .72*(yaw-oldYaw);
        }

        double CheerSway
        {
            get
            {
                return Playing == Cue.Cheer ? sign*Math.Sin((actionTime-.28)*MathEx.Tau*2.38)
                    *MathEx.Bell(.14,.45,1.46,actionTime) : 0;
            }
        }
        double WakePulse { get { return wakePower*MathEx.Bell(.022,.175,.415,sinceWake); } }

        double HeightAt(double shift)
        {
            if (Phase != Stage.Air) return 0;
            double t = phaseTime/duration;
            // The apex can vary by performer. All five still leave and touch the
            // floor together so their feet never translate on the ground.
            t += shift*4*t*(1-t);
            return Math.Min(MaxRise,amplitude)*4*t*(1-t);
        }
        internal double Rise
        {
            get
            {
                double rise = HeightAt(0);
                if (carrier != null)
                {
                    double shared = carrier.HeightAt(.047*offset)*(.956+.044*offset);
                    rise += shared*(1-rise/56);
                }
                // Headroom follows the current foot, never a remote destination
                // that may suddenly change. This monotone curve also softens the
                // apex near a ceiling without a hard clamp or a flat-topped arc.
                double available = Math.Max(0,(Foot.Y-Ceiling)/Unit);
                double u = MathEx.Sat((68-available)/24);
                double ratio = available < 44 ? available/56 : 1-u*u*(12.0/56);
                return Math.Min(MaxRise,rise)*ratio;
            }
        }
        double FlightShape()
        {
            if (Phase == Stage.Gather)
            {
                double t = phaseTime/prepare;
                return load*(MathEx.Smooth(0,.72,t)-.42*MathEx.Smooth(.72,1,t));
            }
            if (Phase != Stage.Air) return 0;
            double u = phaseTime/duration;
            return load*.58*(1-MathEx.Smooth(0,.112,u))
                - .092*MathEx.Bell(.012,.167,.41,u) - .054*MathEx.Bell(.68,.89,1,u);
        }
        public Frame Read()
        {
            double love = Playing == Cue.Love ? MathEx.Bell(.03,.24,1.31,actionTime) : 0;
            double cheer = Playing == Cue.Cheer ? MathEx.Bell(.08,.33,1.46,actionTime) : 0;
            double pop = Playing == Cue.Pop ? MathEx.Bell(.07,.21,.72,actionTime) : 0;
            double wave = Playing == Cue.Wave ? MathEx.Bell(.07,.24,.8,actionTime) : 0;
            double blink = MathEx.Bell(-.041,.021,.092,Clock-blinkAt);
            if (doubleBlink) blink += MathEx.Bell(.132,.178,.248,Clock-blinkAt);
            double slow = MathEx.Bell(.35,.62,.99,idleBeat)*rest*.87;
            double cycle = Clock*2.77 + seed;
            double puff = Math.Sin(cycle)*.012 + Math.Sin(cycle*.46)*.007;
            double beat = Math.Sin((actionTime-.11)*15);
            double tuck = Phase == Stage.Air && jumpCue == Cue.Tumble ?
                MathEx.Bell(.055,.42,.91,phaseTime/duration) : 0;
            double compress = FlightShape();
            if (carrier != null)
            {
                double shared = carrier.FlightShape()*(.92+.08*offset);
                compress += shared*(1-Math.Min(.85,Math.Abs(compress)*4));
            }
            double contact = sinceLanding/(1+.085*offset);
            double impact = lastPower*MathEx.Bell(0,.047,.131,contact);
            if (contact < .31)
                compress += .17*impact + lastPower*(-.054*MathEx.Bell(.079,.15,.232,contact)
                    +.018*MathEx.Bell(.165,.217,.31,contact));
            double wake = WakePulse;
            double gain = 1 + puff + .038*cheer*beat - Sleep*(.217+.025*Math.Sin(Clock*1.93))
                - compress - .063*love + .092*wake - .047*tuck;
            gain = MathEx.Clamp(gain,.637,StretchLimit);
            double rise = Rise;
            double stride = MathEx.Sat(rise/24);
            double swing = carrier == null ? slope : carrier.slope;
            double surprise = Math.Max(wake*.84,Math.Max(Playing == Cue.Tumble ? MathEx.Bell(.09,.27,.59,actionTime)
                : 0, Math.Min(stride,Math.Abs(swing))*.38));
            double smile = MathEx.Sat(pop + wave + cheer*(.82+.18*beat) + love*.73);
            double eyes = MathEx.Sat(Math.Max(Math.Max(blink,slow),Math.Max(MathEx.Smooth(.27,.75,Sleep),
                Math.Max(love*1.3,wave*.9))));
            Frame frame = new Frame {
                Time = Clock, Foot = Foot, Height = rise,
                ScaleX = Math.Min(StretchLimit,1/Math.Pow(gain,.65)), ScaleY = gain,
                Tilt = angle, Spin = roll, Bend = ear + Math.Sin(cycle*1.18)*2.45 + 3*cheer*beat,
                LookX = look.X*(1-Sleep), LookY = look.Y*(1-Sleep), Lid = eyes,
                Yaw = yaw, Pitch = pitch,
                Drowse = Sleep, Smile = smile, Wow = surprise*(1-smile), Blush = MathEx.Sat(love + cheer*.32 + wave*.5),
                Beat = Math.Max(cheer*(.75+.25*beat),Math.Max(pop,Math.Max(wave,love))),
                Cheer = cheer, Sway = CheerSway, Landing = impact, Wake = wake, Tuck = tuck,
                Dust = sinceLanding/.302, DustStrength = lastPower*(1-MathEx.Smooth(0,7,rise)), Direction = sign,
                Sparks = Playing == Cue.Cheer ? (actionTime-.32)/1.16 : Playing == Cue.Pop ? (actionTime-.16)/.62 : 2,
                Hearts = Playing == Cue.Love ? (actionTime-.13)/1.22 : 2,
                Crown = (Playing == Cue.Wave || Playing == Cue.Tumble) ? (actionTime-.23)/.66 : 2,
                SleepPuff = (Clock*.54+seed)%1, Flying = Airborne
            };
            if (blending && actionTime < .095)
            {
                double mix = MathEx.Smooth(0,.095,actionTime);
                double body = MathEx.Smooth(0,.056,actionTime);
                frame.ScaleX = MathEx.Lerp(previousGesture.ScaleX,frame.ScaleX,body);
                frame.ScaleY = MathEx.Lerp(previousGesture.ScaleY,frame.ScaleY,body);
                frame.Bend = MathEx.Lerp(previousGesture.Bend,frame.Bend,body);
                frame.Lid = MathEx.Lerp(previousGesture.Lid,frame.Lid,mix);
                frame.Smile = MathEx.Lerp(previousGesture.Smile,frame.Smile,mix);
                frame.Blush = MathEx.Lerp(previousGesture.Blush,frame.Blush,mix);
                frame.Wow = MathEx.Lerp(previousGesture.Wow,frame.Wow,mix);
                frame.Cheer = MathEx.Lerp(previousGesture.Cheer,frame.Cheer,mix);
                frame.Beat = MathEx.Lerp(previousGesture.Beat,frame.Beat,mix);
                frame.Sway = MathEx.Lerp(previousGesture.Sway,frame.Sway,mix);
            }
            double visible = (1-MathEx.Smooth(.12,.67,frame.Lid))*(1-MathEx.Smooth(.09,.4,Sleep));
            frame.Awe = Math.Max(0,expression)*visible;
            frame.Grin = Math.Max(0,-expression)*visible;
            return frame;
        }
    }
}
