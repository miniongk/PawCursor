using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Pocket;

sealed partial class StudioWindow
{
    internal void TestSounds()
    {
        var db=new Roster();
        var s=new State{Book=db,Lang=0,Dpi=1};
        using(var sound=new Effects(true))
        {
            sound.SetVolume(15);
            PreviewSound+=delegate(Kitten cat,int id) {sound.Step(cat.state,now,id==1,cat.hit,cat.voice,cat.motionCue);};
            FigureSound+=delegate(Cue cue){sound.Doll(cue,now);};
            BeginDraft(s);
            for(int action=0;action<13;action++)
            {
                ResetStage(); StepPreview(.016);
                for(int n=0;n<87;n++)StepPreview(1.0/60);
                sound.ResetScene();sound.Tested.Clear();
                DoCat(action);
                for(int n=0;n<230;n++)StepPreview(1.0/60);
                Verify.Check(sound.Tested.Count>0,"silent cat button "+action);
            }
            foreach(int group in new[]{1,2,3})
            {
                SelectFamily(group);
                foreach(int action in new[]{0,1,2,group==2?4:3,5})
                {
                    ResetStage(); StepPreview(.016);
                    sound.ResetScene();sound.Tested.Clear();
                    DoFigure(action);
                    for(int n=0;n<160;n++)StepPreview(1.0/60);
                    if(action==5)Verify.Check(sound.Tested.Count==0,"noisy nap");
                    else Verify.Check(sound.Tested.Contains(action==0?"pop":action==1?"love":action==2?"tumble":"cheer"),"wrong figure effect "+action);
                }
            }
        }
        Console.WriteLine("PASS  13 cat and 15 figure or duet buttons through Studio, including silent naps");
    }
    internal unsafe void SafeArea()
    {
        var data=new Roster();
        var st=new State{Book=data,Dpi=1,Lang=0};
        BeginDraft(st);
        int samples=0,misses=0,worst=1000;
        using(var b=new Bitmap(480,360,PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(b))
        {
            SetQuality(g);
            foreach(int f in new[]{0,1,2,3})
            {
                SelectFamily(f);
                int[] items=f==1?new[]{0,4,11,18,19,21,24}:f==2?new[]{40,30,32,36,39}:new[]{0};
                foreach(int id in items)
                foreach(int key in f==0?new[]{0,1,2,3,4,5,6,7,8,9,10,11,12}:f==3?new[]{8,0,1,3,2}:new[]{0,1,2,3,4,5})
                {
                    if(id!=40 && key==4 && f!=0) continue;
                    drafts[f].Id=id; drafts[f].Size=2;
                    ResetStage();StepPreview(.016);
                    if(f==0)DoCat(key); else DoFigure(key);
                    int end=f==0?55:f==3 && key==8?146:36;
                    for(int k=0;k<end;k++)
                    {
                        StepPreview(.042);
                        if(k%2==1 && f!=0 && f!=3)continue;
                        samples++;
                        g.Clear(Color.Transparent);
                        var save=g.Save();
                        g.TranslateTransform(60,56);PaintActors(g);
                        g.Restore(save);
                        var bd=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                        int d=1000;
                        for(int y=0;y<360;y++)
                        {
                            var p=(byte*)bd.Scan0+y*bd.Stride;
                            for(int x=0;x<480;x++)
                            {
                                if(p[x*4+3]<90)continue;
                                int dist=Math.Min(Math.Min(x-60,419-x),Math.Min(y-56,(int)(Stage.Height+55)-y));
                                if(dist<d)d=dist;
                            }
                        }
                        b.UnlockBits(bd);
                        worst=Math.Min(worst,d);
                        if(d<0)misses++;
                    }
                }
            }
        }
        Console.WriteLine("Stage: {0} samples, {1} clipped, smallest visible margin {2}px",samples,misses,worst);
        Verify.Check(misses==0,"clipped preview");
    }
}
