using System;
using System.Drawing;
using Pocket;

// The cat has its own ground contact and gait. Only Bubu ever receives the
// cursor destination. Its projected jump height drives the gaze, never the root.
internal sealed partial class Kitten
{
    double pairLook, pairTilt, pairLift, pairReact, pairDelay;
    V pairVelocity;
    public void StartTogether(double groundX, double groundY, int side)
    {
        V root = new V(groundX, 0, groundY / Axes.Below);
        Reset(root, new V(), 0);
        path.LandAt(root, side * .88, new V());
        path.cursor = root + Pursuit.Forward(path.yaw) * 116;
        x = groundX; y = groundY;
        pairVelocity = new V();
        pairLook = pairTilt = pairLift = pairReact = 0;
        pairDelay = .13;
        pose.yaw = path.yaw;
        restRight = side < 0;
    }

    public void FollowFriend(double dt, Vec target, Vec foot, int side, bool holdPosition,
                             double rise, double tick, Cue cue, bool asleep)
    {
        dt = Math.Min(.06, dt);
        step += dt;
        V here = path.center;
        V goal = new V(target.X, 0, target.Y / Axes.Below);
        V ray = goal - here;
        double gap = ray.Length;
        bool crouched = action == "sit" || action == "sleep" || action == "lieDown";
        bool needStep = !holdPosition && gap > (crouched ? 13 : 2.1);
        if (needStep && crouched)
        {
            Change("idle", .29);
            pairDelay = .21;
        }
        if (!needStep && path.speed < 4 && Math.Abs(Ease.Delta(side * .88 - path.yaw)) < .05) pairDelay = .075;
        pairDelay -= dt;
        bool stop = holdPosition || pairDelay > 0 || !needStep;
        // Look first. Never drag a resting pose, even for one frame. Let the
        // braking distance shrink as soon as the leader changes its direction.
        double cap = Math.Min(985, Math.Min(gap * 8.9, Math.Sqrt(gap * 4420)));
        if (ray.x*side < 0 && gap<125) cap=Math.Min(cap,96);
        V desired = stop ? new V() : ray.Unit(V.Z) * cap;
        double accel = desired.Dot(pairVelocity) < 0 ? 26 : 16;
        pairVelocity = V.Mix(pairVelocity, desired, Ease.Follow(accel, dt));
        if (stop || pairVelocity.Dot(ray) <= 0) pairVelocity = new V();
        double ds = pairVelocity.Length * dt;
        if (ds > gap * .61) pairVelocity *= gap * .61 / ds;
        if (pairVelocity.Length > 0) path.center += pairVelocity * dt;
        path.travel = (path.center - here) / dt;
        double actualSpeed = path.travel.Length;
        bool strideNeeded = actualSpeed > 1;
        bool backing = path.travel.x * side < -1 && Math.Abs(path.travel.x) > .65 * actualSpeed && gap < 125;
        double face = side * .88;
        if (actualSpeed > 18 && !backing)
        {
            double running = Math.Atan2(path.travel.x, path.travel.z);
            face = face + Ease.Delta(running - face) * Ease.Ramp(actualSpeed, 18, 100);
        }
        double rotation = Ease.Delta(face - path.yaw);
        if (crouched && Math.Abs(rotation) > .08)
        {
            Change("idle", .18);
            pairDelay = .14;
        }
        double turn = (action=="sit" || action=="sleep" || action=="lieDown" || pairDelay > 0) ? 0 :
            Ease.Bound(rotation * Ease.Follow(13,dt), -9*dt, 9*dt);
        path.yaw = Ease.Delta(path.yaw + turn);
        path.turnRate = turn / dt;
        path.pivoting = Math.Abs(rotation) > .05;
        path.speed = Ease.Mix(path.speed, actualSpeed, Ease.Follow(24,dt));
        path.curb = Math.Max(path.speed, 14*Math.Abs(path.turnRate));
        path.screenSpeed = path.curb;
        path.cursor = new V(foot.X,0,foot.Y / Axes.Below);
        if (strideNeeded || needStep || path.pivoting || path.speed > 2 || holdPosition)
        {
            rest = 0;
            TrackGait(dt);
            if ((strideNeeded || path.pivoting) && action=="idle") Change("walk",.12);
        }
        else
        {
            rest += dt;
            if (rest > .62 || asleep)
            {
                if (!OrientedRest(action)) restRight = side < 0;
                if (asleep) Change("sleep",.9);
                else Change("sit", .43);
            }
            else Change("idle", .18);
        }

        age += dt;
        Posture targetBody = BasePose(dt);
        if (restRight && OrientedRest(action)) targetBody = targetBody.Mirror();
        body = blend > 0 && age < blend ? Posture.Mix(previous,targetBody,Ease.Smooth(age/blend)) : targetBody;
        Posture p = body;
        double affection = cue==Cue.Love ? Ease.Window(tick,.095,.36,.93,1.48) : 0;
        double focus = cue==Cue.Cheer ? Ease.Window(tick,.05,.29,.63,1.22) : 0;
        bool safePat = cue==Cue.Pop && rest>.01 && !asleep && !path.pivoting;
        double beat = safePat ? Ease.Window(tick,.27,.39,.65,.86) : 0;
        double gaze = Ease.Bound((foot.X - x) / 72, -1, 1);
        pairLook = Ease.Mix(pairLook,gaze,Ease.Follow(15,dt));
        pairLift = Ease.Mix(pairLift,Ease.Limit((rise + y - foot.Y)/104),Ease.Follow(16,dt));
        pairTilt = Ease.Mix(pairTilt,.27*affection*side-.13*focus*side,Ease.Follow(16,dt));
        pairReact = Ease.Mix(pairReact,affection,Ease.Follow(17,dt));
        double engaged = (1 - p.snooze) * (1 - .62*Ease.Ramp(path.speed,55,220));
        if (beat>0) Moves.Swat(ref p,side>0?1:2,Ease.Limit((tick-.25)/.56),path.yaw,beat*.74);
        p.look.x += engaged*.38*pairLook;
        p.look.y -= engaged*(.28*pairLift+.13*focus);
        p.look.z += engaged*pairTilt;
        p.gazeX += engaged*.76*pairLook;
        p.gazeY += engaged*(.32+.58*pairLift);
        p.happy += pairReact*engaged;
        p.hearts += pairReact*.92*engaged;
        p.blush += pairReact*.81*engaged;
        p.spark += focus*engaged;
        p.earL += .15*pairLift; p.earR += .18*pairLift;
        p.head.y += engaged*(2.6*focus+2.2*pairLift);
        p.tailRise += .18*pairLift;
        path.Sway(ref p,dt,engaged*.64);
        Enliven(ref p,dt);
        feet.Plant(ref p,path,dt,beat>0?(side>0?1:2):0,!strideNeeded,asleep,0);
        p.yaw += path.yaw;
        pose = p;
        state = action;
        x = path.center.x;
        y = path.center.z * Axes.Below;
    }
}

internal sealed class Together
{
    public readonly Kitten Cat = new Kitten();
    public bool Crossing { get { return vault; } }
    public int Lane { get { return lane; } }
    public Vec CatFoot { get { return new Vec(Cat.x * unit, Cat.y * unit); } }
    const double Gap = 121, Stand = 128;
    double unit, left, right, top, bottom, elapsed, cueTime, lastVault, rehearsal;
    Vec wanted, lastInput, fixedPass, restPoint;
    int lane;
    bool vault, preparing, stage, resting;
    Cue cue;
    Scene scene;
    public void Start(Scene actors, RectangleF bounds, Vec pointer, bool demo)
    {
        scene = actors; unit = actors.Unit; stage = demo;
        left = bounds.Left / unit; right = bounds.Right / unit;
        top = bounds.Top / unit; bottom = bounds.Bottom / unit;
        elapsed = cueTime = rehearsal = 0;
        lastVault = -2;
        cue = Cue.None;
        vault = preparing = resting = false;
        double mid = (left + right) * .5;
        lane = !stage && pointer.X / unit < left + 240 ? -1 : 1;
        double cx = stage ? mid-55 : pointer.X / unit - lane*181;
        cx = Ease.Bound(cx,left+(lane<0?201:83),right-(lane>0?201:83));
        double cy = stage ? top+(bottom-top)*.78 : Ease.Bound(pointer.Y/unit+47,top+138,bottom-22);
        Cat.StartTogether(cx,cy,lane);
        wanted = new Vec(cx+lane*Gap,cy-7);
        Jumper a=scene.Actor(0);
        a.Reset(wanted*unit);
        a.MaxRise=132;
        scene.SetTarget(wanted*unit);
        lastInput = pointer;
    }
    public void React(Cue reaction)
    {
        cue = reaction;
        cueTime = 0;
        if (reaction!=Cue.Nap) resting=false;
    }
    public void Chase()
    {
        rehearsal = .001;
        resting = false;
        scene.Wake();
        scene.Act(Cue.Pop,lane);
    }
    public void Settle()
    {
        rehearsal = 0;
        restPoint = new Vec((left+right)*.5+lane*57,top+(bottom-top)*.78-7);
        resting = true;
    }
    public void Guide(double dt,Vec pointer,bool input)
    {
        elapsed+=dt; cueTime+=dt;
        Jumper a=scene.Actor(0);
        Vec b=a.Foot*(1/unit);
        double cx=Cat.x,cy=Cat.y;
        if (vault)
        {
            if (a.Landings > landCount)
            {
                lane=-lane; lastVault=elapsed;
                vault=a.Vault=preparing=false;
                // Keep the user's touchdown after the reserved crossing. The
                // cursor may have stopped while the hop was in the air.
                if(!stage && input)
                {
                    wanted=new Vec(pointer.X/unit-lane*61,pointer.Y/unit+37);
                    lastInput=pointer;
                }
            }
            else { scene.SetTarget(fixedPass*unit); return; }
        }
        if (stage && rehearsal>0)
        {
            rehearsal+=dt;
            double t=rehearsal;
            double mid=(left+right)*.5;
            double run = (right-left)*.5-79;
            if(t<1.27) wanted=new Vec(mid+run,top+(bottom-top)*.765);
            else if(t<3.65) wanted=new Vec(mid-run,top+(bottom-top)*.775);
            else if(t<5.88) wanted=new Vec(mid+run,top+(bottom-top)*.74);
            else {rehearsal=0; Settle();}
            lastInput=pointer;
        }
        else if (input && (pointer-lastInput).Length > 4*unit)
        {
            resting=false;
            lastInput=pointer;
            double destX = pointer.X/unit, destY=pointer.Y/unit;
            // Keep the pointer free, avoiding a side change for a small hover.
            if(!stage) destX-=lane*61;
            wanted = new Vec(destX,stage ? top+(bottom-top)*.77 : destY+37);
        }
        if(resting)wanted=restPoint;
        double aimX = Ease.Bound(wanted.X,left+77,right-77);
        double aimY = Ease.Bound(wanted.Y,top+130,bottom-30);
        bool hasSpace = lane>0 ? cx>=left+205 : cx<=right-205;
        bool reverse = (aimX-cx)*lane < (stage?-49:-90);
        if(!preparing && reverse && hasSpace && elapsed-lastVault>.7 && !resting)
        {
            preparing = true;
            // A deliberate vault has an empty landing spot and guaranteed
            // headroom. Lock it until contact, even on a second reversal.
            passY=Ease.Bound(cy-7,top+256,bottom-30);
        }
        if(preparing)
        {
            Vec start=new Vec(cx+lane*Stand,passY);
            if((start-b).Length<2 && a.Phase==Stage.Ground && Math.Abs(Cat.y-passY-7)<4)
            {
                a.Vault=vault=true;
                fixedPass=new Vec(cx-lane*Stand,passY);
                landCount=a.Landings;
                scene.SetTarget(fixedPass*unit);
            }
            else scene.SetTarget(start*unit);
            return;
        }
        double extra=stage?0:18*Ease.Ramp(Math.Abs(aimX-b.X),90,430);
        double safe=cx+lane*(Gap+extra);
        if ((aimX-safe)*lane<0) aimX=safe;
        scene.SetTarget(new Vec(aimX,aimY)*unit);
    }
    int landCount;
    double passY;
    public void Step(double dt)
    {
        Jumper a=scene.Actor(0);
        Vec b=a.Foot*(1/unit);
        double aimX=b.X-lane*Gap;
        // For a small reversal give the cat a short backward step first.
        // The sprout may only land in space the cat has actually vacated.
        double want=wanted.X-lane*Gap;
        double behind=(Cat.x-want)*lane;
        bool noPass = lane>0?Cat.x<left+205:Cat.x>right-205;
        if(!preparing && !vault && behind>12 && (resting || noPass || behind<(stage?170:211)) && (b.X-Cat.x)*lane<139)
            aimX=Cat.x-lane*Math.Min(behind,60);
        if(preparing||vault)aimX=Cat.x;
        // Reserve enough room for a full turn, a raised tail and each paw.
        aimX=Ease.Bound(aimX,left+(lane<0?202:82),right-(lane>0?202:82));
        double aimY=Ease.Bound((preparing?passY:b.Y)+7,top+109,bottom-22);
        Cat.FollowFriend(dt,new Vec(aimX,aimY),b,lane,vault,a.Rise,cueTime,cue,a.Sleep>.65);
    }
}
