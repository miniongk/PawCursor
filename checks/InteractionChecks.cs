using System;
using System.Collections.Generic;
using System.Drawing;
using Pocket;

namespace Pocket
{
    internal static partial class SteadyChecks
    {
        // Feed real desktop steering and the audio decision path. The silent
        // mixer records the exact clips that would be sent to the device.
        static void Clicks(int hz,int size,Cat model,Effects effects)
        {
            Partner pick=Roles[0];pick.Size=size;
            var t=new Trial(pick,size==2?1.5f:1,hz);
            Vec p=t.At(751,401);
            t.Wait(p,2.7);
            int hits=0;
            double left=0,right=0,both=0;
            effects.ResetScene();effects.Tested.Clear();
            for(int i=0;i<5*hz;i++)
            {
                int step=i/hz,k=i%hz;
                bool first=k==0;
                bool down=step==0 && k<hz/10;
                int press=!first?0:step==0?1:step==1?2:step==2?4:0;
                t.Step(p,new FrameInput{press=press,leftHeld=down,menu=step==1 && k>1 && k<hz/3,
                    scroll=step==3 && k<hz/2 && k%3==0?120:0,volume=first && step==4?1:0});
                var cat=t.Cat;Posture pose=cat.pose;
                if(t.Guide.Audible)effects.Step(cat.state,t.Time/(double)hz,false,cat.hit,cat.voice,cat.motionCue);
                if(down)t.Assert(cat.hit==0 && cat.state!="pawLeft","left button fired before release");
                if(cat.state=="pawLeft")left=Math.Max(left,pose.fl.y);
                if(cat.state=="pawRight")right=Math.Max(right,pose.fr.y);
                if(cat.state=="pawBoth")both=Math.Max(both,Math.Min(pose.fl.y,pose.fr.y));
                if(cat.state.StartsWith("paw"))
                    t.Assert(model.PawsClear(pose,false),"paw intersects face during "+cat.state);
                if(cat.hit==0)continue;
                t.Assert(cat.hit==step+1 && cat.hit==hits+1 && t.Guide.Audible,"wrong contact or sound");
                hits++;
                V tip=cat.hit==3?(pose.fl+pose.fr)*.5:pose.Foot(cat.hit-1);
                t.Assert(tip.y<.1 && tip.z>30 && pose.offset.Length<12,"swat did not hit the ground");
            }
            t.Assert(hits==3 && left>34 && right>34 && both>34,
                "missing lift or contact "+hits+" "+left+","+right+","+both);
            foreach(string sound in new[]{"pat","tap","both","roll","meow"})
                t.Assert(effects.Tested.Contains(sound),"missing clip "+sound);
        }

        static void Gestures(int hz,bool hard)
        {
            var t=new Trial(Roles[0],1,hz);
            Vec p=t.At(640,411);
            t.Wait(p,2.4);
            bool triggered=false;
            for(int i=0;i<2*hz;i++)
            {
                double phase=i/(double)hz;
                double x=(hard?68:41)*Math.Sin(phase*Math.PI*(hard?16:4));
                t.Step(p+new Vec(x,0));
                if(t.Cat.state==(hard?"spinFall":"purr360"))triggered=true;
            }
            t.Assert(triggered,"missing "+(hard?"fast":"slow")+" shake");
        }

        static void Friends(Partner role,Effects effects)
        {
            var t=new Trial(role,1.25f,60);
            Vec p=t.At(600,420);
            t.Wait(p,2);
            effects.ResetScene();effects.Tested.Clear();
            var cues=new List<Cue>();
            t.Cast.Sound+=delegate(Cue cue)
            {
                if(!t.Guide.Audible)return;
                if(cue!=Cue.None)cues.Add(cue);
                effects.Doll(cue,t.Time/60.0);
            };
            bool duoPaw=false,duoLove=false;
            for(int i=0;i<4*110;i++)
            {
                int turn=i/110,k=i%110;
                int press=k==0?(turn==0?1:turn==1?2:turn==2?4:0):0;
                t.Step(p,new FrameInput{press=press,scroll=turn==3 && k<37 && k%3==0?-120:0});
                if(!role.Duo)continue;
                Posture pose=t.Cast.Duet.Cat.pose;
                if(turn==0 && Math.Max(pose.fl.y,pose.fr.y)>21)duoPaw=true;
                if(turn==1 && pose.hearts>.3)duoLove=true;
            }
            t.Assert(cues.Count==4 && cues[0]==Cue.Pop && cues[1]==Cue.Love &&
                cues[2]==(role.Group?Cue.Wave:Cue.Cheer) && cues[3]==Cue.Tumble,"wrong smart click sequence");
            if(role.Duo)t.Assert(duoPaw && duoLove,"missing partner swat/heart "+duoPaw+","+duoLove);
            foreach(string sound in new[]{"pop","love","cheer","tumble"})
                t.Assert(effects.Tested.Contains(sound),"missing sound "+sound);
        }

        static void Selection(Partner pick,bool showYarn)
        {
            var t=new Trial(pick,1,60);
            Vec start=t.At(490,360);
            t.Wait(start,2);
            for(int i=0;i<125;i++)
            {
                bool drag=i>5 && i<55;
                t.Step(start+new Vec(6*Math.Max(0,Math.Min(49,i-5)),0),
                    new FrameInput{press=i==0?1:0,leftHeld=i<55,dragging=drag,canGrab=showYarn,grab=drag && showYarn});
                t.Assert(t.Cat.hit==0 && t.Cues==0 && !t.Cat.ball,"drag generated a tap or yarn");
            }
            Vec p=start+new Vec(294,0);
            int hits=0;
            for(int i=0;i<60;i++)
            {
                t.Step(p,new FrameInput{press=i==0?1:0});
                if(t.Cat.hit==1)hits++;
            }
            t.Assert(hits+t.Cues==1,"short click after drag not restored");
        }

        static void SmartYarn(int hz,float dpi,Effects sounds)
        {
            var t=new Trial(Roles[0],dpi,hz);
            Vec p=t.At(725,421);
            t.Wait(p,2.5);
            var up=new FrameInput{canGrab=true};
            // The exact boundary matters. A short press still earns one swat.
            foreach(int frames in new[]{hz/2-1,hz/2})
            {
                bool longPress=frames==hz/2;
                sounds.ResetScene();sounds.Tested.Clear();
                for(int i=0;i<frames;i++)
                {
                    Vec jitter=new Vec(i%2==0?0:2.5*dpi,0);
                    t.Step(p+jitter,new FrameInput{press=i==0?1:0,leftHeld=true,canGrab=true});
                    t.Assert(!t.Cat.ball && t.Cat.hit==0,"action before release");
                }
                int hits=0;
                for(int i=0;i<hz*2;i++)
                {
                    t.Step(p,up);
                    SoundFrame(t,sounds);
                    if(t.Cat.hit!=0)hits++;
                    if(i<hz)t.Assert(t.Cat.ball==longPress,"wrong yarn duration");
                    if(i==hz/2 && longPress)
                        t.Assert(t.Cat.pose.stretch>.42 && t.Clear(p),"ball invisible or covering pointer");
                }
                t.Assert(!t.Cat.ball && hits==(longPress?0:1),"stuck yarn or duplicate impact");
                t.Assert(sounds.Tested.Contains("rub")==longPress && sounds.Tested.Contains("drop")==longPress &&
                    sounds.Tested.Contains("pat")!=longPress,"wrong yarn or swat sounds");
            }

            // Let a sample arrive while the ball is visible. The top half is
            // dense text, the bottom half is empty. Do not sample a real screen.
            for(int i=0;i<hz;i++)
                t.Step(p,new FrameInput{press=i==0?1:0,leftHeld=true,canGrab=true});
            t.Step(p,up);
            t.Assert(t.Cat.ball && t.Guide.Footprint.Bottom<p.Y,"expected yarn above pointer");
            var map=new SpaceMap(LocalContrast.Patch(new Point((int)p.X,(int)p.Y),
                Rectangle.Round(t.Area),dpi,t.Role));
            for(int i=0;i<map.Edges.Length/2;i++)map.Edges[i]=100;
            t.Guide.Nearby=map;
            t.Step(p,up);
            t.Assert(t.Cat.ball,"space sample cancelled yarn");
            int taps=0;
            for(int i=0;i<4*hz;i++)
            {
                t.Step(p,new FrameInput{press=i==0?1:0,canGrab=true});
                t.Assert(!t.Cat.ball,"new click failed to interrupt yarn");
                if(t.Cat.hit==1)taps++;
            }
            t.Assert(taps==1 && t.Guide.Footprint.Top>p.Y,"lost click or blank area");
        }

        // A single unsafe frame cancels even a fully qualified hold. Keep
        // holding for another .8s to catch accidental rearming without a down.
        static void BlockYarn(string reason,FrameInput block,double move=0,bool enabled=true)
        {
            var t=new Trial(Roles[0],1,60);
            Vec p=t.At(700,400);
            t.Wait(p,2);
            for(int i=0;i<150;i++)
            {
                var f=i==40?block:new FrameInput{press=i==0?1:0};
                f.leftHeld=i<90;
                f.canGrab=i!=40 || enabled;
                t.Step(i==40?p+new Vec(move,0):p,f);
                t.Assert(!t.Cat.ball,"yarn after "+reason);
                if(block.dragging || block.grab)t.Assert(t.Cat.hit==0,"tap after "+reason);
            }
        }

        static void YarnGuards()
        {
            BlockYarn("late window drag",new FrameInput{dragging=true,grab=true},40);
            BlockYarn("text selection",new FrameInput{dragging=true,textPointer=true});
            BlockYarn("raw grab",new FrameInput{grab=true});
            BlockYarn("I-beam",new FrameInput{textPointer=true});
            BlockYarn("resize",new FrameInput{precision=true});
            BlockYarn("unknown cursor",new FrameInput{shapeUnavailable=true});
            BlockYarn("reserved area",new FrameInput{obscured=true});
            BlockYarn("busy",new FrameInput{busy=true});
            BlockYarn("menu",new FrameInput{menu=true});
            BlockYarn("hidden pointer",new FrameInput{noPointer=true});
            BlockYarn("reduced motion",new FrameInput{reduced=true});
            BlockYarn("wheel",new FrameInput{scroll=120});
            BlockYarn("volume",new FrameInput{volume=1});
            BlockYarn("right click",new FrameInput{press=2});
            BlockYarn("move and return",new FrameInput(),4);
            BlockYarn("toggle off",new FrameInput(),0,false);

            // A press seen on the first frame may predate startup or a
            // display change. It cannot establish a safe origin.
            var t=new Trial(Roles[0],1,60);
            Vec p=t.At(700,400);
            for(int i=0;i<90;i++)
            {
                t.Step(p,new FrameInput{press=i==0?1:0,leftHeld=i<60,canGrab=true});
                t.Assert(!t.Cat.ball,"reset armed yarn");
            }
        }

        static void Interruptions(Cat model)
        {
            var t=new Trial(Roles[0],1,60);
            Vec p=t.At(720,400);
            t.Wait(p,2);
            t.Step(p,new FrameInput{scroll=120});
            t.Wait(p,.133);
            t.Assert(t.Cat.state=="roll","expected wheel action");
            for(int scenario=0;scenario<2;scenario++)
            {
                if(scenario==1)
                {
                    t.Wait(p,17);
                    t.Assert(t.Cat.state=="sleep","expected idle sleep");
                }
                int hits=0;
                for(int i=0;i<70;i++)
                {
                    t.Step(p,new FrameInput{press=i==0?1:0});
                    if(t.Cat.state.StartsWith("paw"))
                        t.Assert(model.PawsClear(t.Cat.pose,false),"paw overlap on interruption");
                    if(t.Cat.hit==1)hits++;
                }
                t.Assert(hits==1,"missed click on roll or sleep");
            }
            int sequence=0;
            for(int i=0;i<120;i++)
            {
                t.Step(p,new FrameInput{press=i==0?1:i==7?2:i==14?4:0});
                if(t.Cat.hit!=0)sequence=sequence*10+t.Cat.hit;
            }
            t.Assert(sequence==123,"quick click order "+sequence);
            for(int i=0;i<120;i++)
            {
                t.Step(p,new FrameInput{press=i%10==0?1:0,scroll=i%20==0?120:0,reduced=true});
                t.Assert(t.Cat.hit==0 && t.Cat.state!="roll","reduced motion ignored");
            }
        }

        public static void Interactions()
        {
            using(var model=new Cat(2))
            using(var sounds=new Effects(true))
            {
                sounds.SetVolume(35);
                Interruptions(model);
                YarnGuards();
                foreach(int hz in new[]{30,60,120})
                {
                    for(int size=0;size<3;size++)Clicks(hz,size,model,sounds);
                    SmartYarn(hz,1,sounds);SmartYarn(hz,2,sounds);
                    Gestures(hz,false);Gestures(hz,true);
                }
                foreach(Partner role in Roles)
                {
                    if(role.Kind!=Partner.Cat)Friends(role,sounds);
                    Selection(role,false);Selection(role,true);
                }
            }
            Console.WriteLine("PASS  Smart left/right/both impacts, lift, face clearance, wheel, volume, shakes, audio, companions, duet, selection, yarn and blank areas");
        }
    }
}
