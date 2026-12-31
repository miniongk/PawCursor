#if PAW_NATIVE_STUDIO
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Pocket;

partial class DesktopCat
{
    // A tray click does not need a renderer, package watcher, sound bank or
    // Studio tree. Read just the persisted menu state. A command that needs
    // the editor continues into the normal authenticated startup below.
    sealed class NativeQuickMenu
    {
        readonly Roster book=new Roster();
        int language,code=-1;
        string selected="",earlier;
        bool previous;
        UpdatePreferences preferences;
        CompanionPacks packs;
        PackDayClock day;
        readonly Stopwatch elapsed=Stopwatch.StartNew();
        long sample=400;
        internal static int Open(){
            var presenter=new NativeQuickMenu();
            try{
                if(!presenter.Load())return -1;
            }catch(IOException){return -1;}
            catch(UnauthorizedAccessException){return -1;}
            catch(FormatException){return -1;}
            catch(InvalidDataException){return -1;}
            try{return presenter.Show();}
            finally{if(presenter.packs!=null)presenter.packs.Stop();}
        }
        bool Load(){
            var settings=Path.Combine(NativeProfile,"settings.txt");
            // Use full migration on the first opening rather than persisting
            // a quick-menu default over preferences from a classic install.
            if(NativeOptionsSource(settings)!=settings)return false;
            language=Locale.Detect();
            if(File.Exists(settings)){
                if(new FileInfo(settings).Length>65536)return false;
                string row;
                using(var reader=new StreamReader(settings))row=reader.ReadLine();
                if(row==null)return false;
                var fields=row.Split(',');
                if(fields.Length<5)return false;
                var n=new int[5];
                for(int i=0;i<Math.Min(fields.Length,20);i++){
                    int value;
                    if(!int.TryParse(fields[i],out value))return false;
                    if(i<5)n[i]=value;
                }
                if(n[0]<0||n[0]>=Cat.CoatCount||n[1]<0||n[1]>2||Array.IndexOf(levels,n[2])<0||
                    n[4]<0||n[4]>=Locale.Count)return false;
                language=n[4];
            }
            var roles=Path.Combine(NativeProfile,"partners.txt");
            if(File.Exists(roles)){
                if(new FileInfo(roles).Length>1024)return false;
                string text=File.ReadAllText(roles);
                // External slot IDs are valid only after package verification.
                if(text.IndexOf('@')>=0||!book.Parse(text))return false;
            }
            if(File.Exists(Path.Combine(NativeProfile,"closet.v2"))){
                Outfits.Load(NativeProfile);
                CardCloset.Live=new CardCloset(NativeProfile);
                earlier=CardCloset.PreviousName(book.Current);
            }
            if(earlier==null&&book.HasPrevious&&(book.Previous.Kind==Partner.Cat||HasArtwork()))
                earlier=new Words(language).Name(book.Previous);
            previous=!NativeOffline&&CheckPredecessors(predecessors,false);
            if(NativeUpdatesAllowed())preferences=new UpdatePreferences(NativeProfile);
            return true;
        }
        void Add(ContextMenuStrip menu,string text,string command){
            menu.Items.Add(text,null,delegate{selected=command;});
        }
        void Populate(ContextMenuStrip menu){
            var words=new Words(language);
            Add(menu,words.Show,"studio");
            Add(menu,"伙伴卡册","album");
            if(earlier!=null)Add(menu,words.Switch+"  "+earlier,"previous");
            menu.Items.Add(new ToolStripSeparator());
            if(previous)menu.Items.Add(words.OldLive,null,delegate{CheckPredecessors(predecessors,true);});
            menu.Items.Add(NativePaused?words.Resume:words.Pause,null,delegate{FlipPause();});
            Add(menu,book.Muted?words.SoundOn:words.MuteAll,"mute");
            menu.Items.Add(new ToolStripSeparator());
            Add(menu,words.AddPacks,"pick-pack");
            Add(menu,words.MyPacks,"open-packs");
            menu.Items.Add(new ToolStripSeparator());
            if(preferences!=null)NativeUpdateItems(menu,preferences,
                (s,t,e)=>language==0?s:language==1?t:e,
                companions=>selected=companions?"pack-updates":"updates",
                delegate(bool automatic,int source){
                    preferences.Automatic=automatic;preferences.Source=source;
                    NativeSavePreferences(preferences);
                    if(!preferences.Saved)code=68;
                });
            menu.Items.Add(Locale.Get(language).Quit,null,delegate{code=20;});
        }
        void FlipPause(){
            NativePaused=!NativePaused;
            NativePublishPause(NativePaused);
            if(NativePaused&&packs!=null)packs.Stop();
            sample=0;
        }
        void Pulse(){
            long now=elapsed.ElapsedMilliseconds;
            if(now<sample)return;
            if(packs==null){
                packs=new CompanionPacks(NativeProfile);
                day=new PackDayClock(elapsed,UpdatePreferences.RegionalSource()==UpdateFeed.Gitee);
            }
            bool active=!NativePaused&&!previous;
            bool offline;
            var time=NativeRewardDate(day,now,active,false,out offline);
            if(packs.Pulse(time,now,PackIdleTime(),active,false,offline)>0&&!packs.Prompts)
                packs.AcknowledgeOffer();
            sample=now+1000;
        }
        int Show(){
            using(var menu=new ContextMenuStrip())
            using(var context=new ApplicationContext())
            using(var tick=new Timer{Interval=64})
            using(var exit=NativeEvent("Exit"))
            using(var toggle=NativeEvent("Toggle"))
            using(var pause=NativeEvent("Pause"))
            using(var again=NativeEvent("Menu"))
            using(var visible=NativeEvent("Visible",true)){
                visible.Reset();
                menu.SuspendLayout();
                Populate(menu);
                menu.ResumeLayout(false);
                Point point=nativeMenuPoint??Cursor.Position;
                nativeMenuPoint=null;
#if PAW_NATIVE_STUDIO_CHECKS
                menu.Opacity=0;
#endif
                menu.Show(Screen.FromPoint(point).Bounds.Contains(point)?point:Cursor.Position);
                if(!menu.Visible)return -1;
#if PAW_NATIVE_STUDIO_CHECKS
                NativeMenuTiming(menu,"quick");
                File.WriteAllText(Path.Combine(NativeProfile,"check.ready"),"menu");
#else
                SetForegroundWindow(menu.Handle);
#endif
                tick.Tick+=delegate{
                    if(nativeParent.HasExited||exit.WaitOne(0)){selected="";context.ExitThread();return;}
                    if(pause.WaitOne(0)&&!previous)FlipPause();
                    if(toggle.WaitOne(0))selected="studio";
                    if(!menu.Visible||selected!=""||again.WaitOne(0)){context.ExitThread();return;}
                    Pulse();
                };
                tick.Start();
                Application.Run(context);
            }
            if(code>=0)return code;
            if(selected=="")return NativePaused?10:0;
            NativeAction=selected;
            return -1;
        }
    }
}
#endif
