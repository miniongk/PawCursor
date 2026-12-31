using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Pocket;

sealed partial class StudioWindow
{
    public void Comfort()
    {
        CheckFrameLimits();
        var state=new State {Book=new Roster(), Dpi=1f, Yarn=true, HasPause=true};
        state.Book.Select(Partner.New(Partner.Pair,0));
        state.Book.HasPrevious=false;
        string path=Environment.GetEnvironmentVariable("PAWCURSOR_UX_VIEWS");
        for(int lang=0;lang<5;lang++)
        {
            state.Lang=lang;
            BeginDraft(state);
            for(int i=0;i<4;i++)
            {
                Dispatch("family",i);
                Dispatch("place",0);
                using(var frame=Frame(1,false))
                {
                    int modes=0;
                    foreach(var z in zones)if(z.Tag=="spot")modes++;
                    Verify.Check(modes==7 && places,"placement choices "+i);
                    Verify.Check(AccessibilityObject.GetChildCount()==10,"placement keyboard controls");
                }
                Dispatch("spot",Partner.Classic);
                Verify.Check(Selection.Spot==Partner.Classic,"classic follow");
                Dispatch("spot",Partner.Playful);
                Verify.Check(Selection.Spot==Partner.Playful,"close play");
                Dispatch("spot",Partner.Smart);
                Verify.Check(Selection.Spot==Partner.Smart,"smart");
                Locate(new Point(-1440,576));
                Verify.Check(Selection.Fixed && Selection.Spot==4,"pin "+i);
                Verify.Check(state.Book.Current.Spot==-1,"draft escaped");
                Dispatch("spot",Partner.Smart);
            }
            for(int view=0;view<11;view++)
            {
                activeTab=(view>=2 && view<=4) || view>=6?3:0;
                settingsTab=view==10?3:view>=6?2:view==3?1:0;
                current.Distance=view==8?2:0;
                current.FindSpace=view>=7;
                current.Cooling=view==8;current.SampleFailed=view==9;
                current.SampleCount=24;current.SampleMs=9.478;
                places=view==1;
                current.HasPause=view!=3 || lang==0;
                current.Paused=view==4;
                state.Book.Muted=view==5;
                using(var bmp=Frame(1,view==3 || view==5 || view==8))
                {
                    if(!String.IsNullOrEmpty(path) && Directory.Exists(path))
                        bmp.Save(Path.Combine(path,"comfort-"+lang+"-"+view+".png"),ImageFormat.Png);
                    for(int n=0;n<zones.Count;n++)
                    {
                        var z=zones[n];
                        Verify.Check(z.Rect.Left>=0 && z.Rect.Right<=LogicalW && z.Rect.Bottom<=LogicalH && z.Rect.Top>=0,"bounds "+z.Tag);
                        if(z.Tag!="stage" && z.Tag!="none")Verify.Check(z.Label.Length>0,"label "+z.Tag);
                    }
                    if(view==10)
                    {
                        int fields=0,choices=0;
                        foreach(var z in zones)
                        {
                            if(z.Tag=="overText")choices++;
                            if(z.Tag=="keepClear" || z.Tag=="dragGuard" || z.Tag=="markClick")fields++;
                        }
                        Verify.Check(choices==3 && fields==3,"pointer guard controls");
                    }
                    focus=-1;
                    int count=AccessibilityObject.GetChildCount();
                    for(int i=0;i<count;i++)
                    {
                        FocusNext(1);
                        Verify.Check(CanFocusZone(focus),"keyboard path");
                        var item=AccessibilityObject.GetChild(i);
                        Verify.Check(item!=null && item.Name==zones[focus].Label,"accessible order");
                    }
                }
                state.Book.Muted=current.Paused=false;
            }
        }
        Console.WriteLine("PASS  shared placement controls, all languages, drafts, keyboard focus and accessibility names");
    }
}
