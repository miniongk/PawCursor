#if PAW_PACKS
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Collections.Concurrent;
using System.Windows.Forms;

// Keep packaging and update actions in the tray, with optional Studio drag and drop.
partial class DesktopCat
{
    static CompanionLibrary library;
    FileSystemWatcher packWatcher;
    readonly Timer packDelay=new Timer();
    BlockingCollection<Action> packWork;
    // One sleeping worker per desktop process. File readers run in order and
    // marshal results to this form without blocking drag/drop in the STA.
    void BeginPackWork()
    {
        if(packWork!=null)return;
        var queue=new BlockingCollection<Action>();
        var worker=new System.Threading.Thread(delegate(){
            try{foreach(var work in queue.GetConsumingEnumerable())work();}
            finally{queue.Dispose();}
        }){IsBackground=true,Name="PawCursor.Companions"};
        worker.Start();
        packWork=queue;
    }
    void OnCatalogThread<T>(Func<T> read,Action<T> done) where T:class
    {
        if(shuttingDown||IsDisposed||!IsHandleCreated)return;
        BeginPackWork();
        packWork.Add(delegate{
            T result=null;
            try{result=read();}
            catch(Exception e){Trace.WriteLine(e);}
            try{
                BeginInvoke((Action)delegate{
                    if(!shuttingDown&&!IsDisposed)done(result);
                });
            }
            catch(InvalidOperationException){/* Form closed before delivery. */}
        });
    }
    bool packReading,packRerun,importing,openOnImport;
    string previewKey,previousProblem;
    int hideSequence;
    PawCatalog.Snapshot staged;

#if PAW_NATIVE_STUDIO
    static PawCatalog.Snapshot NativeReadPackages()
#else
    static void InitializePackages()
#endif
    {
#if PAW_NATIVE_STUDIO
        string dir=NativeProfile;
#elif PAW_ANIMAL_LAB
        // A self-contained preview: the normal signature checks and live watcher
        // operate on the unpacked folder, away from the installed collection.
        string dir=AppDomain.CurrentDomain.BaseDirectory;
#else
        string appData=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string dir=Path.Combine(appData,Profile);
        // Reuse the installed 2.x profile. Preview packs and their update
        // preferences belong to a separate, opt-in installation.
        Directory.CreateDirectory(dir);
#endif
        library=new CompanionLibrary(Path.Combine(dir,"Companions"));
#if PAW_NATIVE_STUDIO
        library.ReadOnlyScan=NativeWorker;
#endif
#if PAW_RELEASE_CHANNEL
#if PAW_NATIVE_STUDIO
        if(!NativeWorker)
#endif
        library.InstallStarters();
#endif
#if PAW_NATIVE_STUDIO
        try{return library.Scan();}
        catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
        return null;
#else
        try{PawCatalog.Publish(library.Scan());}
        catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
#endif
    }
    void ConnectPackages()
    {
        studio.AllowDrop=true;
        studio.VisibleChanged+=delegate {if(!studio.Visible){hideSequence++;openOnImport=false;}};
        studio.DragEnter+=delegate(object sender,DragEventArgs e){
            e.Effect=!importing && DropFile(e)!=null ? DragDropEffects.Copy:DragDropEffects.None;
        };
        studio.DragDrop+=delegate(object sender,DragEventArgs e){
            var path=DropFile(e);
            if(!importing && path!=null)ImportPackage(path);
        };
        packDelay.Interval=450;
        packDelay.Tick+=ProcessPackages;
        Shown+=delegate {
            if(test)return;
            StartWatching();
#if !PAW_ANIMAL_LAB || PAW_CARD_LAB
            ConnectUpdates();
#endif
        };
    }
    void StartWatching()
    {
        if(shuttingDown || IsDisposed || library==null)return;
        try
        {
            library.Prepare();
            if(packWatcher!=null)packWatcher.Dispose();
            packWatcher=new FileSystemWatcher(library.Folder,"*.paw"){
                NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size,
                IncludeSubdirectories=false,SynchronizingObject=this
            };
            packWatcher.Created+=OnPacksChanged;
            packWatcher.Changed+=OnPacksChanged;
            packWatcher.Deleted+=OnPacksChanged;
            packWatcher.Renamed+=OnPacksChanged;
            packWatcher.Error+=delegate(object sender,ErrorEventArgs e){
                if(!shuttingDown && !IsDisposed && sender==packWatcher)StartWatching();
            };
            packWatcher.EnableRaisingEvents=true;
            ScheduleCatalog(); // closes the small startup-to-watcher gap
        }
        catch(IOException){PackageError();}
        catch(UnauthorizedAccessException){PackageError();}
        catch(ArgumentException){PackageError();}
        catch(InvalidDataException){PackageError();}
    }
    void StopPackages()
    {
        StopUpdates();
        if(packWatcher!=null){packWatcher.Dispose();packWatcher=null;}
        packDelay.Stop();packDelay.Dispose();
        if(packWork!=null){packWork.CompleteAdding();packWork=null;}
    }
    static string DropFile(DragEventArgs e)
    {
        if(e.Data==null||!e.Data.GetDataPresent(DataFormats.FileDrop,false))return null;
        var files=e.Data.GetData(DataFormats.FileDrop,false) as string[];
        if(files==null||files.Length!=1||String.IsNullOrEmpty(files[0]))return null;
        return files[0].EndsWith(".paw",StringComparison.OrdinalIgnoreCase)?files[0]:null;
    }
    void OnPacksChanged(object sender,FileSystemEventArgs args)
    {
        if(!shuttingDown)ScheduleCatalog();
    }
    void ScheduleCatalog()
    {
        if(shuttingDown||IsDisposed)return;
        if(packReading)packRerun=true;
        staged=null;
        packDelay.Stop();
        packDelay.Start();
    }
    void PackNotice(string text,bool warning)
    {
        if(test||shuttingDown||IsDisposed)return;
        if(studio.Visible)studio.PackageMessage(text);
        else tray.ShowBalloonTip(3000,"PawCursor",text,warning?ToolTipIcon.Warning:ToolTipIcon.Info);
    }
    void PackageError(){PackNotice(new Words(lang).PackBroken,true);}
    void AddContentMenu(Words words)
    {
#if PAW_NATIVE_STUDIO
        trayMenu.Items.Add(words.AddPacks,null,delegate{NativeImport(words);}).Enabled=!importing;
        trayMenu.Items.Add(words.MyPacks,null,delegate{NativePacksFolder();});
        trayMenu.Items.Add(new ToolStripSeparator());
        AddUpdateMenu();
    }
    void NativeImport(Words words){
            if(NativeOffline)return;
#else
        trayMenu.Items.Add(words.AddPacks,null,delegate {
#endif
            using(var pick=new OpenFileDialog{Title=words.AddPacks,Filter="PawCursor (*.paw)|*.paw",
                CheckFileExists=true,Multiselect=false,RestoreDirectory=true,
                InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)})
            {
#if PAW_NATIVE_STUDIO
                if(NativePick(owner=>pick.ShowDialog(owner)))ImportPackage(pick.FileName);
#else
                if(pick.ShowDialog(studio.Visible?studio:null)==DialogResult.OK)ImportPackage(pick.FileName);
#endif
            }
#if PAW_NATIVE_STUDIO
    }
    void NativePacksFolder(){
            if(NativeOffline)return;
#else
        }).Enabled=!importing;
        trayMenu.Items.Add(words.MyPacks,null,delegate {
#endif
            try{
                library.Prepare();
                using(var process=Process.Start(new ProcessStartInfo(library.Folder){UseShellExecute=true})){}
            }catch(Exception){PackageError();}
#if !PAW_NATIVE_STUDIO
        });
        trayMenu.Items.Add(new ToolStripSeparator());
        AddUpdateMenu();
#endif
    }
    void ImportPackage(string source)
    {
        if(shuttingDown||importing||library==null)return;
        importing=true;
        bool fromTray=!studio.Visible;
        int hidden=hideSequence;
        OnCatalogThread(()=>library.Import(source),pack=>{
            importing=false;
            if(pack==null){PackageError();return;}
            previewKey=pack.Key;
            openOnImport=fromTray && hidden==hideSequence;
            if(studio.CatalogBusy)PackNotice(new Words(lang).PackWaiting,false);
            ScheduleCatalog();
        });
    }
    void ProcessPackages(object sender,EventArgs e)
    {
        packDelay.Stop();
        if(shuttingDown||IsDisposed||library==null)return;
        if(packReading){packRerun=true;return;}
        if(importing){packDelay.Start();return;}
        if(staged==null)
        {
            packReading=true;
            packRerun=false;
            OnCatalogThread(()=>library.Scan(),catalog=>{
                packReading=false;
                if(packRerun||importing){ScheduleCatalog();return;}
                if(catalog==null){PackageError();return;}
                staged=catalog;
                PublishWhenIdle();
            });
            return;
        }
        PublishWhenIdle();
    }
    void PublishWhenIdle()
    {
        if(staged==null)return;
#if PAW_CARD_LAB
        if(cards!=null){packDelay.Start();return;}
#endif
        if(drawing||menuOpen||studio.CatalogBusy){packDelay.Start();return;}
        var catalog=staged;
        staged=null;
        if(!catalog.Matches(PawCatalog.Current))CommitPackages(catalog);
        if(catalog.Faults>0&&catalog.Diagnostic!=previousProblem)PackageError();
        previousProblem=catalog.Diagnostic;
        if(previewKey==null)return;
        var shown=PawCatalog.Current.Find(previewKey);
        int id=shown!=null && shown.Target>=0?shown.Target:PawCatalog.IdFor(previewKey);
        previewKey=null;
        if(id<0){PackageError();return;}
        if(openOnImport && !studio.Visible && !legacy)ToggleStudio();
        openOnImport=false;
        if(studio.Visible)studio.PreviewPack(id);
        var words=new Words(lang);
        string name=id<Outfits.Figure?Locale.Get(lang).Coats[id]:words.Name(Partner.New(
            id-Outfits.Figure<25?Partner.Bubu:Partner.Balls,id-Outfits.Figure));
        if(shown!=null && shown.Patterns!=null)name=lang<=1?shown.Chinese:shown.English;
        PackNotice(words.PackAdded+"  ·  "+name,false);
    }
    internal void CommitPackages(PawCatalog.Snapshot next)
    {
        string key=roster.SelectedPack;
        int before=roster.Slots[0].Id;
        var old=PawCatalog.Get(before);
        var map=PawCatalog.Publish(next);
        Outfits.RefreshCatalog(map);
#if PAW_CARD_LAB
        if(CardCloset.Live!=null)CardCloset.Live.Refresh();
#endif
        roster.RefreshPacks();
        SyncCoat();
        SyncStudio();
        studio.CatalogChanged(map);
        var live=PawCatalog.Get(roster.Slots[0].Id);
        if(key!=null&&(before!=roster.Slots[0].Id || (old==null?null:old.Digest)!=(live==null?null:live.Digest)))
        {
            if(roster.Active==Partner.Cat){
                // Do not hide an unrelated desktop role or reset its motion.
                ready=false;
                effects.FlushPackAudio();
            }
        }
    }
}

sealed partial class StudioWindow
{
    internal void PackageMessage(string message){if(Visible)Badge(message,2.6);}
}
#endif
