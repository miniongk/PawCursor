using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Runs on a private desktop. Neither product entry point runs. Only the
// created controls paint, directly into owned bitmaps, with a fixed clock.
static class Visual
{
    const BindingFlags All=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static;
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static Assembly binary;
    static bool candidate;
    static Type T(string name){return binary.GetType(name,true);}
    static object New(string name,params object[] args){
        return Activator.CreateInstance(T(name),All&~BindingFlags.Static,null,args,CultureInfo.InvariantCulture);
    }
    static object Call(object target,string name,params object[] args){
        var type=target as Type??target.GetType();
        var method=type.GetMethods(All).Single(m=>m.Name==name&&m.GetParameters().Length==args.Length);
        return method.Invoke(target is Type?null:target,args);
    }
    static object Field(object target,string name){
        var type=target as Type??target.GetType();
        return type.GetField(name,All).GetValue(target is Type?null:target);
    }
    static void Set(object target,string name,object value){
        var type=target as Type??target.GetType();
        type.GetField(name,All).SetValue(target is Type?null:target,value);
    }
    static void Require(bool ok,string what){if(!ok)throw new InvalidDataException(what);}
    static void Render(){
        Thread.CurrentThread.CurrentCulture=Thread.CurrentThread.CurrentUICulture=CultureInfo.GetCultureInfo("zh-CN");
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        candidate=File.Exists(Path.Combine(Root,"PawStudio.exe"));
        binary=Assembly.LoadFrom(Path.Combine(Root,candidate?"PawStudio.exe":"PawCursor.exe"));
        Require(binary.GetName().Version==(candidate?new Version(2,7,0,0):new Version(2,6,3,0)),"wrong build");
        Call(T("MediaStore"),"VerifyAll");
        var catalog=Call(New("CompanionLibrary",Path.Combine(Root,"Companions")),"Scan");
        Require(((Array)Field(catalog,"Extras")).Length==36,"incomplete companion catalogue");
        Call(T("PawCatalog"),"Publish",catalog);
        Require(Field(T("Cat+RasterNative"),"Active")!=null,"native renderer not loaded");
        Directory.CreateDirectory(Path.Combine(Root,"frames"));
        foreach(int percent in new[]{100,125})Capture(percent);
    }
    static void Capture(int percent){
        string folder=Path.Combine(Root,"test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        if(candidate){
            T("DesktopCat").GetProperty("NativeProfile",All).SetValue(null,folder,null);
            T("DesktopCat").GetProperty("NativeOffline",All).SetValue(null,true,null);
        }
        Call(T("Outfits"),"Load",folder);
        var closet=New("CardCloset",folder);
        Set(T("CardCloset"),"Live",closet);
        Call(New("PackJournal",folder),"Write","PCD2|20270101|902000|1|49|1",false,true);
        var clock=New("CompanionPacks",folder);
        Call(clock,"Pulse",new DateTime(2027,1,1,12,0,0),0L,800L,true,false,false);
        var book=New("CardBook",folder,new Random(706),clock,true,null);
        for(int i=0;i<48;i++){
            Require((bool)Call(book,"Tear",i%4),"fixture could not mint packet");
            Call(book,"FileFan");
        }
        var roster=New("Roster");
        var role=T("Roster").GetProperty("Current",All).GetValue(roster,null);
        var state=New("StudioWindow+State");
        Set(state,"Book",roster);Set(state,"Size",1);Set(state,"Lang",0);
        Set(state,"Dpi",percent/100f);Set(state,"ArtReady",true);
        Set(state,"Yarn",true);Set(state,"HideFromCapture",true);
        var size=new Size(1080*percent/100,720*percent/100);
        using(var window=(Form)New("StudioWindow"))
        using(var page=(Form)New("CardRoom",book,false,0,0,closet)){
            ((Stopwatch)Field(window,"watch")).Reset();
            if(candidate){
                var warmed=Task.Run(()=>New("CardRoom+RoomArt",size)).Result;
                Require((bool)Call(window,"KeepWarmArtwork",warmed),"predecoded stage rejected");
            }
            Call(window,"InstallHome",page,role,true,null);
            Call(window,"BeginDraft",state);
            window.ClientSize=size;
            page.ClientSize=size;
            Set(window,"dpi",Math.Min(size.Width/984f,size.Height/650f));
            Require(!window.Visible&&!page.Visible&&page.ClientSize==size,"unexpected window state");
            if(!candidate)Call(window,"StepPreview",.016);
            double t=0;
            Action<int> step=n=>{for(int i=0;i<n;i++)Call(page,"Advance",t+=1.0/32);};
            Action<string> show=label=>Save(page,percent,label,false);
            Action<string> command=key=>Call(page,"RunHome",key);
            step(24);show("01-home");
            step(19);show("02-breathe");
            Call(page,"Drawer",1);step(5);show("03-slide");
            step(19);show("04-companions");
            Call(page,"Drawer",2);step(21);show("05-outfits");
            Call(page,"Drawer",3);step(21);show("06-album");
            command("atlas");Require((bool)Field(page,"atlasOpen"),"atlas closed");
            show("07-atlas");command("atlasClose");
            Call(page,"Drawer",0);step(19);
            command("gift");show("08-pack");command("reveal");
            Require((int)Field(page,"modal")==2,"not in reveal");
            step(6);show("09-deal");step(23);show("10-sealed");
            Call(page,"PickBack",2);step(5);show("11-turn");step(19);
            Require((int)Field(book,"Mask")==4,"wrong card flipped");
            show("12-reveal");
            command("autoFan");step(178);command("done");
            Require((int)Field(page,"modal")==0&&(int)Field(book,"Mask")==-1,"packet not filed");
            Call(window,"HomeOption","settings");
            Require(!(bool)Field(window,"homeShowing"),"not in preferences");
            Set(window,"now",.75);
            Save(window,percent,"13-settings",true);
            Call(window,"PreferencePage",2);
            Save(window,percent,"14-follow",true);
        }
        Call(clock,"Stop");
    }
    static void Save(Form control,int percent,string key,bool settings){
        using(var frame=new Bitmap(control.ClientSize.Width,control.ClientSize.Height,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(frame)){
                if(settings){
                    var scale=(float)Field(control,"dpi");
                    g.ScaleTransform(scale,scale);
                    Call(control,"RenderTo",g,false,true);
                }else Call(control,"PaintHome",g,percent/100f);
            }
            Require(frame.GetPixel(frame.Width/2,frame.Height/2).A>0,"blank frame "+key);
            frame.Save(Path.Combine(Root,"frames",percent+"-"+key+".png"),ImageFormat.Png);
        }
    }
    static unsafe int Diff(Bitmap a,Bitmap b){
        Require(a.Size==b.Size,"different canvas sizes");
        var box=new Rectangle(Point.Empty,a.Size);
        var left=a.LockBits(box,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        var right=b.LockBits(box,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        int changed=0;
        try{
            for(int y=0;y<a.Height;y++){
                int* x0=(int*)((byte*)left.Scan0+y*left.Stride);
                int* x1=(int*)((byte*)right.Scan0+y*right.Stride);
                for(int x=0;x<box.Width;x++)if(x0[x]!=x1[x])changed++;
            }
        }finally{a.UnlockBits(left);b.UnlockBits(right);}
        return changed;
    }
    static int Compare(){
        var files=Directory.GetFiles(Path.Combine(Root,"reference","frames"),"*.png");
        Require(files.Length==28,"incomplete run");
        int changed=0,pixels=0;
        Array.Sort(files,StringComparer.Ordinal);
        using(var report=new StreamWriter(Path.Combine(Root,"comparison.csv"))){
            report.WriteLine("frame,width,height,differentPixels");
            foreach(string path in files){
                var name=Path.GetFileName(path);
                using(var a=new Bitmap(path))
                using(var b=new Bitmap(Path.Combine(Root,"candidate","frames",name))){
                    int difference=Diff(a,b);
                    report.WriteLine("{0},{1},{2},{3}",name,a.Width,a.Height,difference);
                    changed+=difference;pixels+=a.Width*a.Height;
                }
            }
        }
        foreach(int percent in new[]{100,125}){
            string prefix=Path.Combine(Root,"candidate","frames",percent+"-");
            foreach(string pair in new[]{"01-home 02-breathe","03-slide 04-companions",
                "09-deal 10-sealed","10-sealed 11-turn","11-turn 12-reveal"}){
                string[] names=pair.Split(' ');
                using(var a=new Bitmap(prefix+names[0]+".png"))
                using(var b=new Bitmap(prefix+names[1]+".png"))
                    Require(Diff(a,b)>0,"no motion at "+pair);
            }
        }
        Console.WriteLine("{0} frames, {1} pixels, {2} changed.",files.Length,pixels,changed);
        return changed==0?0:1;
    }
    [STAThread]
    static int Main(string[] args){
        if(args.Length==1&&args[0]=="--compare")return Compare();
        if(args.Length!=1||args[0]!="--test-host")return 2;
        try{Render();File.WriteAllText(Path.Combine(Root,"render.log"),"Rendered "+binary.GetName().Name);return 0;}
        catch(Exception ex){File.WriteAllText(Path.Combine(Root,"render.log"),ex.ToString());return 1;}
    }
}
