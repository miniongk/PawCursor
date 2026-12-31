#if PAW_PACKS
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// Tests only. Actual installed profile, shortcut, pointer, tray and audio device
// are never used. All package bytes pass the same RSA and Rust gates as in the app.
static class RuntimeChecks
{
    internal const string Key="paw.fennec-dune";
    internal static int count;
    internal static void Need(bool value,string message)
    {
        count++;
        if(!value)throw new InvalidDataException(message);
    }
    internal static void Until(Func<bool> done,string name)
    {
        var timer=Stopwatch.StartNew();
        while(!done()){
            if(timer.ElapsedMilliseconds>10000)throw new TimeoutException(name);
            Application.DoEvents();Thread.Sleep(6);
        }
        Console.WriteLine("PASS {0} ({1} ms)",name,timer.ElapsedMilliseconds);
    }
    internal static void Reject(Action action,string message)
    {
        try{action();}catch(InvalidDataException){count++;return;}
        throw new InvalidOperationException("Should reject "+message);
    }
    internal static string v1,v2,moon,folder,fixtures;
    static string Case(string name){return Path.Combine(fixtures,"cases",name+".paw");}
    static void CheckDisk()
    {
        var lib=new CompanionLibrary(Path.Combine(folder,"file-check"));
        var bytes=CompanionPack.ReadFile(v1);
        var pack=CompanionPack.Parse(bytes);
        Need(pack.Key==Key&&pack.Scale<1&&pack.Model.Ear==31&&pack.Revision==1&&pack.Call.Length>1000,"Unpacked shape, key & call");
        Need(pack.Family=="paw.fennec"&&pack.Model.Label=="耳廓狐·沙丘","Name");
        foreach(int pos in new[]{0,15,19,bytes.Length/2,bytes.Length-385,bytes.Length-1}){
            byte[] tampered=(byte[])bytes.Clone();
            tampered[pos]^=1;
            Reject(delegate{CompanionPack.Parse(tampered);},"modified bytes");
        }
        Reject(delegate{CompanionPack.Parse(new byte[400]);},"short");
        Reject(delegate{CompanionPack.Parse(new byte[CompanionPack.MaxFile+1]);},"oversize");
        var copy=Path.Combine(folder,"custom-name.paw");
        File.Copy(v1,copy);
        lib.Import(copy);
        string live=Path.Combine(lib.Folder,Key+".paw");
        Need(File.Exists(live)&&lib.Scan().Faults==0,"Canonical filename");
        Need(lib.Import(v1).Digest==pack.Digest&&lib.Scan().Extras.Length==1,"duplicate import");
        var cached=lib.Scan().Find(Key);
        Need(Object.ReferenceEquals(cached,lib.Scan().Find(Key)),"reuse unchanged model metadata");
        var copyForMixer=cached.MixerCopy();
        copyForMixer[45]^=1;
        Need(CompanionLibrary.VoiceHash(cached.Call)==cached.VoiceDigest,"mixing does not mutate library voice");
        DateTime stamp=File.GetLastWriteTimeUtc(live);
        var modified=(byte[])bytes.Clone();
        modified[modified.Length-1]^=1;
        File.WriteAllBytes(live,modified);
        File.SetLastWriteTimeUtc(live,stamp);
        var fallback=lib.Scan();
        Need(fallback.Faults==1&&fallback.Find(Key).Digest==pack.Digest,
             "same length and mtime, changed signature must still be rejected");
        File.WriteAllBytes(live,bytes);
        Need(lib.Scan().Faults==0,"recover unchanged live file");
        if(File.Exists(Case("invalid"))){
            foreach(string c in new[]{"invalid","wrong","broken","conflict"}){
                string item=Case(c);
                Reject(delegate{lib.Import(item);},c);
            }
            lib.Import(Case("apricot"));
            Need(lib.Scan().Extras[0].Key=="paw.apricot","Stable sort");
        }
        lib.Import(moon);
        var rev=lib.Import(v2);
        Need(rev.Key==Key&&rev.Revision==2&&rev.Digest!=pack.Digest,"New revision");
        Need(lib.Scan().Faults==0,"post-import scan");
        Reject(delegate{lib.Import(v1);},"downgrade");
        File.Copy(moon,live,true);
        var snapshot=lib.Scan();
        Need(snapshot.Faults==1 && snapshot.Extras[snapshot.Ids[Key]-PawCatalog.BuiltInCount].Revision==2,"mismatched identity fallback");
        File.WriteAllBytes(live,new byte[10]);
        var restart=new CompanionLibrary(lib.Folder).Scan();
        Need(restart.Faults==1&&restart.Matches(snapshot),"last good persists across process boundary");
        File.Delete(live);
        Need(!lib.Scan().Ids.ContainsKey(Key),"explicit removal beats cache");
        File.WriteAllBytes(live,new byte[CompanionPack.MaxFile+1]);
        Reject(delegate{CompanionPack.ReadFile(live);},"oversize disk file");
        File.Delete(live);
        Console.WriteLine("PASS signed packages, canonical install, identity, sound, size and version checks");
    }
    [STAThread] static int Main(string[] args)
    {
        try{
            if(args.Length!=1)throw new ArgumentException("RuntimeChecks.exe <fixture root>");
            fixtures=Path.GetFullPath(args[0]);
            folder=Path.Combine(fixtures,"runtime-check-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Console.WriteLine("Output "+folder);
            v1=Path.Combine(fixtures,"packs",Key+".paw");
            moon=Path.Combine(fixtures,"packs","paw.moon-fox.paw");
            v2=Path.Combine(fixtures,"packs-v2",Key+".paw");
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MediaStore.VerifyAll();
            CheckDisk();
#if PAW_RELEASE_CHANNEL
            var stock=new CompanionLibrary(Path.Combine(folder,"bundled"));
            stock.InstallStarters();
            var bundled=stock.Scan();
            Need(bundled.Extras.Length==36&&bundled.Faults==0,"read all signed starters");
            foreach(var item in bundled.Extras){
                byte[] sample=item.MixerCopy();
                Need(sample!=null&&CompanionLibrary.VoiceHash(sample)==item.VoiceDigest,"exact original call "+item.Key);
                sample[44]^=1;
                Need(CompanionLibrary.VoiceHash(item.MixerCopy())==item.VoiceDigest,"isolated gain "+item.Key);
            }
#endif
            DesktopCat.CheckLivePacks(folder);
            Console.WriteLine("PASS {0} assertions",count);return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
sealed partial class Effects
{
    internal string CheckLiveBank(int id)
    {
        SetVolume(70);
        ChooseVoice(Partner.Cat,id);
        return CompanionLibrary.VoiceHash(players["@reply"]);
    }
}
sealed partial class StudioWindow
{
    protected override bool ShowWithoutActivation {get{return true;}}
    internal void TestEnter()
    {
        Message m=new Message();
        RuntimeChecks.Need(ProcessCmdKey(ref m,Keys.Enter),"Enter");
    }
    internal void TestOpen(State s)
    {
        Console.WriteLine("Init test view");
        BeginDraft(s);
        if(previewCat==null)previewCat=new Cat(3);
        dpi=1;
        StartPosition=FormStartPosition.Manual;
        TopMost=ShowInTaskbar=false;
        Opacity=0;
        Bounds=new Rectangle(-30000,-30000,(int)LogicalW,(int)LogicalH);
        now=1;StepPreview(.016);
        Console.WriteLine("Show test view");
        Show();
        Console.WriteLine("Ready");
    }
    internal void CaptureModel(string file)
    {
        now=1;
        stagePointer=new PointF(192,172);
        for(int i=0;i<62;i++)StepPreview(1.0/60);
        using(var image=Frame(1,false))image.Save(Path.Combine(RuntimeChecks.folder,file+".png"),ImageFormat.Png);
    }
    internal void PickPack(string file)
    {
        Console.WriteLine("Drop file");
        var data=new DataObject(DataFormats.FileDrop,new[]{file});
        var arg=new DragEventArgs(data,0,0,0,DragDropEffects.Copy,DragDropEffects.None);
        OnDragEnter(arg);
        RuntimeChecks.Need(arg.Effect==DragDropEffects.Copy,"accepted drop");
        Console.WriteLine("File accepted");
        OnDragDrop(arg);
        Console.WriteLine("Imported asynchronously");
    }
#if PAW_CARD_LAB
    internal void ReturnToDesktopPet(){
        RuntimeChecks.Need(CatalogBusy&&Selection.Id!=Book.Current.Id,"pending selection required");
        ChooseId(Book.Current.Id);
        RuntimeChecks.Need(!CatalogBusy&&Selection.Equals(Book.Current),"return to active companion");
    }
#endif
    internal void Hold(bool value){choosingColour=value;}
}
partial class DesktopCat
{
    internal static void CheckLivePacks(string output,Action<DesktopCat> scenario=null)
    {
        library=new CompanionLibrary(Path.Combine(output,"Companions"));
        PawCatalog.Publish(library.Scan());
        Outfits.Load(output);
        using(var a=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var b=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var desktop=new DesktopCat(a,b,true))
        {
            // Keep the real Windows Forms synchronization context installed while
            // awaiting import completions. Running only DoEvents() would detach it
            // as soon as the last visible tool window was hidden.
            Exception failure=null;
            IntPtr root=desktop.Handle;
            EventHandler once=null;
            once=delegate{
                Application.Idle-=once;
                desktop.BeginInvoke((Action)delegate {
                try{
                    if(scenario==null)desktop.RunLiveChecks(output);
                    else scenario(desktop);
                }
                catch(Exception e){failure=e;}
                finally{Application.ExitThread();}
                });
            };
            Application.Idle+=once;
            Application.Run();
            if(failure!=null)throw new InvalidOperationException("Live package test",failure);
        }
    }
    void RunLiveChecks(string output)
    {
        const string key=RuntimeChecks.Key;
        Action<bool,string> check=RuntimeChecks.Need;
        Action<Func<bool>,string> wait=RuntimeChecks.Until;
        IntPtr hwnd=Handle;
        lang=0;
        int pid=Process.GetCurrentProcess().Id;
        Console.WriteLine("Monitor profile");
        ConnectPackages();
        StartWatching();
        check(hwnd!=IntPtr.Zero&&packWatcher!=null,"monitor setup");
        check(Cat.CoatCount==PawCatalog.BuiltInCount,"unexpected initial extras");
        int original=roster.Current.Id;
        Console.WriteLine("Test UI and data validation");
        studio.TestOpen(BuildStudioState(1));
        studio.PickPack(RuntimeChecks.v1);
        wait(()=>PawCatalog.IdFor(key)>=0&&studio.Selection.Id==PawCatalog.IdFor(key),"drag and preview v1");
        int id=PawCatalog.IdFor(key);
        check(roster.Current.Id==original&&studio.Visible&&studio.Selection.Id==id,"preview should not auto-apply");
        check(Cat.CoatCount==90&&AnimalBook.For(id)!=AnimalBook.For(16),"new family");
        for(int l=0;l<Locale.Count;l++)check(Locale.Get(l).Coats.Length==90,"label table");
        studio.CaptureModel("dune");
        studio.TestEnter();
        check(!studio.Visible&&roster.Current.Id==id&&roster.SelectedPack==key,"Enter commit");
        string first=effects.CheckLiveBank(id);
        check(first!=effects.CheckLiveBank(16)&&first!=effects.CheckLiveBank(0),"distinct voice");
        check(effects.CheckLiveBank(id)==first,"reliable audio");
        string live=Path.Combine(library.Folder,key+".paw");
        string saved=roster.Serialize();
        check(saved.Contains("@"+key)&&!saved.Contains("\n0,89,"),"temporary index leaked");
        var looks=(PetLook[])Outfits.Saved.Clone();
        looks[id].Hat=HatType.Beret;
        check(Outfits.Save(looks),"save customized outfit");
        string earlier=Path.Combine(RuntimeChecks.fixtures,"cases","apricot.paw");
        if(File.Exists(earlier)){
            string path=Path.Combine(library.Folder,"paw.apricot.paw");
            drawing=true;
            File.Copy(earlier,path);
            wait(()=>staged!=null,"new file staged while frame is busy");
            check(roster.Current.Id==id&&PawCatalog.IdFor("paw.apricot")==-1,"no mid-frame mutation");
            drawing=false;
            wait(()=>PawCatalog.IdFor(key)==id+1,"change index after drawing");
            check(roster.Current.Id==id+1&&roster.Serialize()==saved&&Outfits.Saved[id+1].Hat==HatType.Beret,"reorder binding");
            check(effects.CheckLiveBank(id+1)==first,"reorder audio hash");
            File.Delete(path);
            wait(()=>PawCatalog.IdFor(key)==id,"remove unrelated model");
        }
        studio.TestOpen(BuildStudioState(1));
        studio.Hold(true);
        File.Copy(RuntimeChecks.v2,live,true);
        wait(()=>staged!=null,"v2 retained while editing");
        check(PawCatalog.Get(id).Revision==1,"overwrote draft");
        studio.Hold(false);
        wait(()=>PawCatalog.Get(id).Revision==2,"replace v1 with v2 without restart");
        string second=effects.CheckLiveBank(id);
        check(second!=first&&Outfits.Saved[id].Hat==HatType.Beret,"stale bank or lost outfit");
        check(roster.SelectedPack==key&&roster.Current.Id==id,"active model continuity");
        check(studio.PreviewPack(id),"preview v2");
        studio.CaptureModel("dusk-custom");
        studio.HidePanel();
        int generation=PawCatalog.Generation;
        File.WriteAllBytes(live,new byte[]{1,2,3,4});
        wait(()=>previousProblem!=null,"corrupt replacement isolated");
        check(PawCatalog.Generation==generation&&effects.CheckLiveBank(id)==second,"damaged package affected live state");
        File.Copy(RuntimeChecks.v2,live,true);
        wait(()=>previousProblem==null,"valid file repaired");
        SelectRole(Partner.New(Partner.Cat,0));
        check(roster.HasPrevious&&roster.Previous.Id==id,"history");
        File.Delete(live);
        wait(()=>PawCatalog.IdFor(key)<0,"remove previous partner");
        check(!roster.HasPrevious,"previous points at a missing animal");
        var history=new Roster();
        check(history.Parse(roster.Serialize())&&!history.HasPrevious,"offline history");
        check(roster.Parse(saved)&&roster.Current.Id==0&&roster.SelectedPack==key,"missing partner fallback");
        Outfits.Load(output);
        File.Copy(RuntimeChecks.v2,live);
        wait(()=>roster.Current.Id==id,"restore from key and reapply outfit");
        history.RefreshPacks();
        check(Outfits.Saved[id].Hat==HatType.Beret&&history.HasPrevious&&history.Previous.Id==id,"restore previous and customized partner");
        studio.TestOpen(BuildStudioState(1));
        check(SynchronizationContext.Current is WindowsFormsSynchronizationContext,"UI thread context");
        studio.PickPack(RuntimeChecks.moon);
        studio.HidePanel();
        wait(()=>PawCatalog.IdFor("paw.moon-fox")>=0&&previewKey==null,"second pack and close during import");
        check(!studio.Visible&&!openOnImport&&roster.Current.Id==id,"reopened or hijacked existing selection");
        File.Delete(live);
        wait(()=>roster.Current.Id==0,"active removal and safe fallback");
        check(roster.SelectedPack==key&&PawCatalog.IdFor("paw.moon-fox")==id,"no substitution on slot reuse");
        File.Copy(RuntimeChecks.v2,live);
        wait(()=>roster.Current.Id==id,"active key restored on return");
        check(effects.CheckLiveBank(id)==second,"restored voice");
        var stock=Path.Combine(RuntimeChecks.fixtures,"stock");
        int total=Cat.CoatCount;
        var originalCat=Outfits.Saved[0];
        var originalFigure=Outfits.Saved[256];
        studio.TestOpen(BuildStudioState(1));
        studio.PickPack(Path.Combine(stock,"stock.slot-0.paw"));
        wait(()=>PawCatalog.Current.Stock.ContainsKey(0) && previewKey==null,"built-in animal preset");
        check(studio.Selection.Kind==Partner.Cat && studio.Selection.Id==0 && Outfits.Saved[0].Hat==HatType.Beret,
            "native animal slot preview");
        studio.PickPack(Path.Combine(stock,"stock.slot-256.paw"));
#if PAW_CARD_LAB
        // A pending partner is a draft. Verify asynchronous imports wait for
        // the user's explicit return to the current desktop pet.
        wait(()=>staged!=null&&previewKey!=null,"hold incoming preset during partner preview");
        check(!PawCatalog.Current.Stock.ContainsKey(256)&&studio.Selection.Id==0,"preview replaced draft");
        studio.ReturnToDesktopPet();
#endif
        wait(()=>PawCatalog.Current.Stock.ContainsKey(256) && previewKey==null,"built-in figure preset");
        check(studio.Selection.Kind==Partner.Bubu && studio.Selection.Id==0 && Outfits.Saved[256].Hat==HatType.Beret,
            "native figure slot preview");
        check(Cat.CoatCount==total && roster.SelectedPack==key && roster.Current.Id==id,"external selection moved");
        studio.HidePanel();
        foreach(string f in Directory.GetFiles(library.Folder,"stock.slot-*.paw"))File.Delete(f);
        wait(()=>PawCatalog.Current.Stock.Count==0,"stock restoration");
        check(Outfits.Saved[0].Equals(originalCat)&&Outfits.Saved[256].Equals(originalFigure),"stock restore");
        check(Handle==hwnd&&Process.GetCurrentProcess().Id==pid,"runtime relaunched");
        Console.WriteLine("PASS same HWND, same process, real drag/drop, live directory watcher, silent audio banks");
    }
}
#endif
