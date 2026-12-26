using System;
using System.Drawing;
using Pocket;

static class FormationChecks
{
    static bool Ensemble(int hz)
    {
        // A carrier-only leap must produce individual poses as well as translation.
        var scene=new Scene();
        Vec p=new Vec(392,416);
        scene.Start(Wardrobe.Group,1.25,new RectangleF(0,0,1920,1080),p,false);
        double dt=1.0/hz;
        scene.SetTarget(scene.Target+new Vec(490,0)*scene.Unit);
        var impact=new double[5];
        var high=new double[5];
        var lean=new double[5];
        var recovery=new double[5];
        double variation=0;
        for(int tick=0;tick<hz;tick++)
        {
            scene.Step(dt,p,false);
            double min=Double.MaxValue,max=0;
            for(int k=0;k<5;k++)
            {
                var actor=scene.Actor(k);
                Frame f=actor.Read();
                if(!f.Flying && f.Height!=0) return false;
                if(f.Flying && f.Landing>.001) return false;
                min=Math.Min(min,f.Height);
                max=Math.Max(max,f.Height);
                high[k]=Math.Max(high[k],f.Height);
                lean[k]=Math.Max(lean[k],Math.Abs(f.Tilt));
                impact[k]=Math.Max(impact[k],f.Landing);
                if(actor.Landings>0) recovery[k]=Math.Max(recovery[k],f.ScaleY);
            }
            variation=Math.Max(variation,max-min);
        }
        if(variation<1.5) return false;
        for(int k=0;k<5;k++)
            if(impact[k]<.42 || high[k]<29 || lean[k]<3 || recovery[k]<1.006 ||
               scene.Actor(k).Landings!=1) return false;

        // All eyes must converge on a pointer between two different slots.
        Vec point=scene.Actor(2).Foot+new Vec(38.5,-32)*scene.Unit;
        for(int tick=0;tick<hz;tick++) scene.Step(dt,point,false);
        for(int k=0;k<5;k++)
        {
            Frame f=scene.Actor(k).Read();
            if(f.Yaw*(point.X-f.Foot.X)<=0 || f.LookX*(point.X-f.Foot.X)<=0) return false;
        }
        foreach(int direction in new[]{1,-1})
        {
            // Reverse the wave while a left-to-right roll is still playing.
            if(direction<0)
            {
                scene.Act(Cue.Tumble,1);
                for(int tick=0;tick<.36*hz;tick++) scene.Step(dt,point,false);
            }
            scene.Act(Cue.Wave,direction);
            int order=0;
            double previous=0;
            var lifted=new bool[5];
            for(int tick=0;tick<2*hz;tick++)
            {
                scene.Step(dt,point,false);
                for(int i=0;i<5;i++)
                {
                    if(lifted[i] || scene.Actor(i).Playing!=Cue.Wave || !scene.Actor(i).Airborne) continue;
                    if(i!=(direction>0?order:4-order)) return false;
                    if(order>0 && Math.Abs(tick*dt-previous-.26)>dt+.009) return false;
                    previous=tick*dt;
                    lifted[i]=true;
                    order++;
                }
            }
            if(order!=5) return false;
        }
        return true;
    }

    public static int Main()
    {
        double min=Double.PositiveInfinity, max=0, clearance=Double.PositiveInfinity;
        int reversed=0, stationarySlide=0, samples=0, missedStop=0;
        foreach(int hz in new []{24,30,60,90,120,144})
            if(!Ensemble(hz))
            {
                Console.Error.WriteLine("Formation contact, gaze or wave failed at "+hz+" Hz");
                return 1;
            }
        foreach(int hz in new []{24,30,60,90,120,144})
        foreach(double density in new []{.72,1,1.25,1.5,2,3})
        {
            Scene sim=new Scene();
            var start=new Vec(230,260);
            sim.Start(Wardrobe.Group,density,new RectangleF(0,0,1920,1080),start,false);
            Vec[] previous=new Vec[5];
            bool[] flying=new bool[5];
            for(int i=0;i<5;i++) previous[i]=sim.Actor(i).Foot;
            int actions=0;
            Vec target=start;
            for(int tick=0; tick<hz*12; tick++)
            {
                double t=(double)tick/hz;
                if(t<7.5) target=new Vec(950+827*Math.Sin(4.5*t),535+450*Math.Cos(2.2*t));
                else target=new Vec(1660,666);
                if(t<7.3 && t>.1+.47*actions)
                {
                    sim.Act(new[]{ Cue.Wave,Cue.Pop,Cue.Tumble,Cue.Love,Cue.Cheer }[actions%5],(actions%2==0)?1:-1);
                    actions++;
                }
                sim.Step(1.0/hz,target,true);
                double lastRadius=0;
                for(int k=0; k<5; k++)
                {
                    var a=sim.Actor(k);
                    Frame f=a.Read();
                    double radius=Wardrobe.Width(sim.Model(k))*.5*Math.Max(f.ScaleX,f.ScaleY);
                    double delta=(a.Foot-previous[k]).Length/sim.Unit;
                    if(!flying[k] && !a.Airborne && delta>.00001) stationarySlide++;
                    if(k>0)
                    {
                        double spacing=(a.Foot.X-sim.Actor(k-1).Foot.X)/sim.Unit;
                        min=Math.Min(min,spacing);
                        max=Math.Max(max,spacing);
                        clearance=Math.Min(clearance,spacing-lastRadius-radius);
                        if(spacing<0) reversed++;
                    }
                    lastRadius=radius;
                    if(t>11 && delta>.00001) missedStop++;
                    previous[k]=a.Foot;
                    flying[k]=a.Airborne;
                    samples++;
                }
            }
        }
        Console.WriteLine("samples {0}, spacing {1:F3} to {2:F3}, reversals {3}, ground slips {4}, missed stops {5}, minimum scale-adjusted gap {6:F2}",
            samples,min,max,reversed,stationarySlide,missedStop,clearance);
        return (min<76.99 || max>77.01 || clearance<2.49 || reversed>0 || stationarySlide>0 || missedStop>0)?1:0;
    }
}
