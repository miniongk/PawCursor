using System;
using System.Drawing;

namespace Pocket
{
    internal sealed class Scene
    {
        const double Spacing = 77, WaveInterval = .26, GroupBeat = .076;
        readonly Jumper[] cast = new Jumper[5];
        readonly Jumper carrier = new Jumper(0);
        readonly Vec[] offsets = new Vec[5];
        readonly double[] heights = new double[5];
        int count, side;
        Vec goal, cursor, lastInput, baseFoot, velocity;
        RectangleF bounds;
        double unit, elapsed, idleSince, petTime, lastPet, lockedUntil;
        double leftInset, topInset, bottomInset, centerToFoot;
        bool initialized, chasing, pinned, groupAbove;
        public event Action<Cue> Performed;
        public int Selection { get; private set; }
        public int Count { get { return count; } }
        public double Unit { get { return unit; } }
        public Vec Target { get { return goal; } }
        public double Time { get { return elapsed; } }
        public bool OnStage { get; private set; }
        public Jumper Actor(int i) { return cast[i]; }
        public int Model(int i) { return count == 5 ? Wardrobe.FirstBall + i : Selection; }
        public bool Sleeping
        {
            get
            {
                for (int i=0; i<count; i++)
                    if (cast[i].Sleep < .98) return false;
                return initialized;
            }
        }
        public bool Still
        {
            get
            {
                for(int i=0; i<count; i++)
                    if(!cast[i].Quiet) return false;
                return initialized && elapsed-idleSince > .6;
            }
        }
        public Scene()
        {
            for(int i=0; i<cast.Length; i++) cast[i] = new Jumper(i);
        }

        public void Start(int selection, double pixelSize, RectangleF viewport, Vec pointer, bool stage)
        {
            OnStage = stage;
            Selection = selection;
            bounds = viewport;
            count = selection == Wardrobe.Group ? 5 : 1;
            double top = 0, bottom = 0;
            leftInset = 0;
            for (int i=0; i<count; i++)
            {
                double slot = i-2;
                Vec offset = count == 1 ? new Vec() : new Vec(slot*Spacing,8-slot*slot*4.9);
                offsets[i] = offset;
                double w = Wardrobe.Width(Model(i)), h = Wardrobe.Height(Model(i));
                heights[i] = h;
                top = Math.Max(top,h-offset.Y);
                bottom = Math.Max(bottom,offset.Y);
                double radius = count == 1 ? Math.Max(55,.5*Math.Sqrt(w*w+h*h)+4) : 48;
                // Sparks extend beyond the silhouette. The preview has its own
                // border allowance below, while desktop corners need this inset.
                if (!stage) radius = Math.Max(radius,Math.Min(46,.48*w)+34);
                leftInset = Math.Max(leftInset,Math.Abs(offset.X)+radius);
                cast[i].StretchLimit = count == 1 ? 1.22 : Math.Min(1.15,(Spacing-2.5)/Math.Max(w,h));
                cast[i].EyeHeight = h*(count == 1 ? .46 : .55);
            }
            centerToFoot = (top-bottom)*.5;
            topInset = top+(stage ? 25 : 38);
            bottomInset = bottom+15;
            // Fit the actual silhouettes, including room for rotation, reaction
            // effects, and a visible shadow. Tiny virtual monitors retain a scale
            // that still fits their work area. Coordinates may be negative.
            double baseRatio = count == 5 ? .65 : .84;
            double width = 2*(leftInset+(stage ? 24 : 1));
            double height = stage ? (top+60)/baseRatio : topInset+bottomInset+36;
            unit = Math.Max(.001,Math.Min(Math.Max(.22,pixelSize*(count == 5 ? .695 : 1)),
                Math.Min(viewport.Width/width,viewport.Height/height)));
            elapsed = idleSince = petTime = lockedUntil = 0;
            lastPet = -5;
            cursor = lastInput = pointer;
            velocity = new Vec();
            side = -1;
            pinned = chasing = groupAbove = false;
            baseFoot = new Vec(viewport.Left+viewport.Width*.5,viewport.Top+viewport.Height*baseRatio);
            goal = Fit(stage ? baseFoot : Near(pointer,new Vec()));
            carrier.Unit = unit;
            carrier.Reset(goal);
            for(int i=0; i<count; i++)
            {
                offsets[i] = offsets[i]*unit;
                Jumper actor = cast[i];
                actor.Unit = unit;
                actor.Classic = selection == 0 && count == 1;
                actor.MaxRise = 56;
                actor.Ceiling = viewport.Top+(heights[i]+(stage ? 12 : 23))*unit;
                if(count == 1) actor.Reset(goal);
                else actor.Reset(offsets[i],carrier);
            }
            initialized = true;
        }
        Vec Fit(Vec where)
        {
            return new Vec(MathEx.Clamp(where.X,bounds.Left+unit*leftInset,bounds.Right-unit*leftInset),
                           MathEx.Clamp(where.Y,bounds.Top+unit*topInset,bounds.Bottom-unit*bottomInset));
        }
        Vec Near(Vec p, Vec dir)
        {
            if(count == 5)
            {
                // Separate thresholds prevent alternating placements while the
                // pointer moves along the lower edge of the work area.
                double room = (bounds.Bottom-p.Y)/unit;
                if (room < 113) groupAbove = true;
                if (room > 140) groupAbove = false;
                return Fit(new Vec(p.X,p.Y+(groupAbove ? -32 : 101)*unit));
            }
            if (Math.Abs(dir.X) > 42*unit) side = dir.X < 0 ? 1 : -1;
            double wantedX = p.X + side*66*unit;
            if (wantedX < bounds.Left+48*unit || wantedX > bounds.Right-48*unit)
            {
                side = -side;
                wantedX = p.X + side*66*unit;
            }
            return Fit(new Vec(wantedX,p.Y+unit*31));
        }

        // The caller supplies the visual centre, while simulation uses ground
        // contacts. A repeated pin is a no-op, including in the middle of a cue.
        public void Pin(Vec center)
        {
            if (!initialized) return;
            Vec at = Fit(center+new Vec(0,centerToFoot*unit));
            if (pinned && (at-goal).Length < 1e-6) return;
            pinned = true;
            chasing = false;
            goal = at;
            if (count == 1) cast[0].Pin(at);
            else carrier.Pin(at);
        }
        public void Act(Cue act,int direction)
        {
            if (!initialized || act == Cue.None) return;
            carrier.Stimulate();
            // Preserve a requested wave's direction even if the last actor in
            // the preceding gesture is still rolling. Shift all five beats by
            // the same amount instead of letting each wait for its own landing.
            double lead = 0;
            if (act == Cue.Wave && count > 1)
                for (int i=0; i<count; i++)
                    lead = Math.Max(lead,cast[i].ReadyIn-(direction < 0 ? count-1-i : i)*WaveInterval);
            for(int i=0; i<count; i++)
            {
                int order = direction < 0 ? count-1-i : i;
                double after = act == Cue.Nap ? order*.12 : act == Cue.Love ? Math.Abs(i-2)*.079 :
                    order*(act==Cue.Wave ? WaveInterval : GroupBeat);
                cast[i].Trigger(act,direction,count == 1 ? 0 : lead+after);
            }
            if (act == Cue.Nap) lockedUntil = elapsed+.54;
            if (Performed != null) Performed(act);
        }
        public void TryExpression(int expression)
        {
            if (!initialized || Selection != 0 || (expression != 2 && expression != 3)) return;
            Wake();
            petTime = 0;
            lastPet = idleSince = elapsed;
            cast[0].PreviewExpression(expression);
        }
        public void Wake()
        {
            lockedUntil = 0;
            carrier.Stimulate();
            for(int i=0; i<count; i++) cast[i].Stimulate();
        }
        public void SetTarget(Vec p)
        {
            pinned = chasing = false;
            goal = Fit(p);
        }
        public void ResetStage()
        {
            if (OnStage) SetTarget(baseFoot);
        }

        void Follow(Vec pointer,double idle)
        {
            Vec focus = cast[count/2].Foot-offsets[count/2];
            Vec gap = pointer-goal+new Vec(0,unit*32);
            bool far = gap.Length > unit*(count == 5 ? 145 : 100);
            if (pinned)
            {
                pinned = false;
                chasing = true;
            }
            if (idle < .075 && (far || chasing))
            {
                chasing = true;
                Vec bias = velocity.Limit(740*unit)*.045;
                goal = Near(pointer+bias,pointer-focus);
            }
            else if (chasing)
            {
                // Remove predictive lead exactly once after the pointer stops.
                goal = Near(pointer,pointer-focus);
                chasing = false;
            }
        }
        void Pet(Vec pointer,Vec delta,double dt)
        {
            double moved = delta.Length/unit;
            if (moved > 0 && moved < Math.Max(12,660*dt) && elapsed-lastPet > 1.52)
            {
                for (int i=0; i<count; i++)
                {
                    Jumper actor = cast[i];
                    Vec center = actor.Foot-new Vec(0,(heights[i]*.48+actor.Rise)*unit);
                    if ((pointer-center).Length > 37*unit) continue;
                    petTime += moved;
                    if (petTime > 66)
                    {
                        lastPet = elapsed;
                        petTime = 0;
                        Act(Cue.Love,delta.X < 0 ? -1 : 1);
                    }
                    return;
                }
            }
            petTime = Math.Max(0,petTime-dt*72);
        }
        public void Step(double dt, Vec pointer, bool follow)
        {
            if (!initialized || dt <= 0) return;
            dt = Math.Min(dt,.12);
            elapsed += dt;
            Vec delta = pointer-cursor;
            cursor = pointer;
            velocity += (delta*(1/dt)-velocity)*(1-Math.Exp(-16*dt));
            if ((pointer-lastInput).Length >= Math.Max(2,unit*2.8))
            {
                lastInput = pointer;
                idleSince = elapsed;
                if (elapsed > lockedUntil) Wake();
            }
            if (elapsed > lockedUntil)
            {
                if (follow && !OnStage) Follow(pointer,elapsed-idleSince);
                Pet(pointer,delta,dt);
            }
            int steps = (int)Math.Ceiling(dt*120);
            double part = dt/steps;
            for (int step=0; step<steps; step++)
            {
                if (count > 1) carrier.Advance(part,goal,pointer);
                for (int i=0; i<count; i++)
                    cast[i].Advance(part,goal+offsets[i],pointer);
            }
        }
    }
}
