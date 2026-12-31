using System;
using System.Collections.Generic;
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
                    new FrameInput{press=i==0?1:0,leftHeld=i<55,dragging=drag,grab=drag && showYarn});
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
        static void YarnTravel(int hz,float dpi)
        {
            var t=new Trial(Partner.New(Partner.Cat,0),dpi,hz);
            Vec p=t.At(680,388);
            t.Wait(p,2);
            t.Step(p,new FrameInput{press=1,leftHeld=true,canGrab=true});
            foreach(Vec delta in new[]{new Vec(290,0),new Vec(-460,0),new Vec(0,240)})
            {
                Vec start=t.Here;
                for(int i=1;i<=hz;i++)
                {
                    t.Step(p+delta*(i*dpi/hz),new FrameInput{leftHeld=true,dragging=true,canGrab=true,grab=true});
                    t.Assert(t.Cat.ball && t.Cat.hit==0,"lost yarn on drag");
                }
                p+=delta*dpi;
                Vec movement=(t.Here-start)*(1.0/dpi);
                double facing=t.Cat.pose.yaw;
                t.Assert((movement.X*delta.X+movement.Y*delta.Y)>delta.Length*135,"pushing yarn in place");
                t.Assert((Math.Sin(facing)*delta.X+Math.Cos(facing)*delta.Y)>delta.Length*.65,"pushing yarn backwards");
            }
            for(int i=0;i<hz*1.2;i++)
            {
                t.Step(p);
                t.Assert(!t.Cat.ball && t.Cat.hit==0,"release fired a tap or held yarn");
            }
            t.Assert(t.Clear(p) && (t.Here-p).Length<200*dpi,
                "yarn drop did not return to nearby clear space");
        }
        static void DragYarn(int hz)
        {
            for(int mode=0;mode<7;mode++){
                var t=new Trial(Roles[0],1,hz);
                Vec p=t.At(540,380);
                t.Wait(p,2);
                for(int i=0;i<=hz;i++){
                    bool down=i<hz;
                    t.Step(p+new Vec(i*3,0),new FrameInput{
                        press=i==0?1:0,leftHeld=down,dragging=i>0&&down,canGrab=mode!=1,
                        grab=mode!=1&&i>0&&down,textPointer=mode==2&&i==0,precision=mode==3&&i==0,
                        reduced=mode==4,shapeUnavailable=mode==5,menu=mode==6&&i==0});
                    t.Assert(t.Cat.ball==(mode==0&&i>0&&down) && t.Cat.hit==0,"yarn mode "+mode+" frame "+i);
                }
                t.Wait(p+new Vec(hz*3,0),.65);
                t.Assert(t.Cat.hit==0 && !t.Cat.ball,"release held yarn");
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
                foreach(int hz in new[]{30,60,120})
                {
                    for(int size=0;size<3;size++)Clicks(hz,size,model,sounds);
                    Gestures(hz,false);Gestures(hz,true);
                    DragYarn(hz);
                    YarnTravel(hz,1);YarnTravel(hz,1.5f);
                }
                foreach(Partner role in Roles)
                {
                    if(role.Kind!=Partner.Cat)Friends(role,sounds);
                    Selection(role,false);Selection(role,true);
                }
            }
            Console.WriteLine("PASS  Smart left/right/both impacts, lift, face clearance, wheel, volume, shakes, audio, companions, duet, selection and yarn steering");
        }
    }
}
