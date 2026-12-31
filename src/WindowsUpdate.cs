#if PAW_PACKS
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Settings are kept outside the portable application and never travel with a request.
internal sealed class UpdatePreferences
{
    readonly string file;
    internal string CacheRoot {get{return Path.Combine(Path.GetDirectoryName(file),"Updates");}}
    internal bool Automatic=true;
    internal int Source; // 0 follows the OS region, independent of the display language.
    internal long LastAttempt;
    internal bool Saved=true;
    internal UpdatePreferences(string folder)
    {
        file=Path.Combine(folder,"updates-v1.txt");
        try
        {
            if(!File.Exists(file))return;
            if(new FileInfo(file).Length>1024)throw new InvalidDataException();
            string[] a=File.ReadAllLines(file);
            int s;long when;
            if(a.Length<3 || (a[0]!="1" && a[0]!="0") ||
                !int.TryParse(a[1],out s) || s<0 || s>2 ||
                !long.TryParse(a[2],NumberStyles.None,CultureInfo.InvariantCulture,out when) ||
                when>DateTime.MaxValue.Ticks)throw new InvalidDataException();
            Automatic=a[0]=="1"; Source=s; LastAttempt=when;
        }
        catch(Exception){Automatic=false;Saved=false;}
    }
    internal static int RegionalSource()
    {
        string region="";
        try{region=RegionInfo.CurrentRegion.TwoLetterISORegionName;}catch(ArgumentException){}
        return UpdateFeed.DefaultSource(region);
    }
    internal int Preferred {get{return Source==0?RegionalSource():Source;}}
    internal bool Due(DateTime utc)
    {
        return Automatic && (LastAttempt==0 || LastAttempt>utc.Ticks ||
            utc.Ticks-LastAttempt>=TimeSpan.TicksPerDay);
    }
    internal void Save()
    {
        try
        {
            Roster.AtomicWrite(file,(Automatic?"1":"0")+"\n"+Source.ToString(CultureInfo.InvariantCulture)+"\n"+
                LastAttempt.ToString(CultureInfo.InvariantCulture)+"\n");
            Saved=true;
        }
        catch(Exception){Saved=false;}
    }
}

partial class DesktopCat
{
    const string UpdateKey="win-x64-msi";
#if PAW_TEST_WIRE
    // The offline fixture replays a signed 2.3.0 -> 2.3.1 transition.
    static string AppVersion { get { return UpdateChecks.Current; } }
#else
    static string AppVersion {get{return typeof(DesktopCat).Assembly.GetName().Version.ToString(3);}}
#endif
    static string Mirror(int source){return source==UpdateFeed.Gitee?"Gitee":"GitHub";}
    string U(string simplified,string traditional,string english)
    {
        return lang==0?simplified:lang==1?traditional:english;
    }
    UpdatePreferences updates;
    System.Windows.Forms.Timer updateDelay;
    CancellationTokenSource automaticCheck;
    UpdateWindow appUpdate,packUpdate;

    // Only the desktop entry point owns preferences and the daily timer.
    // The same form is also linked into several standalone test executables.
    void ConnectUpdates()
    {
        if(test || shuttingDown || library==null || updates!=null)return;
#if PAW_NATIVE_STUDIO
        if(!NativeUpdatesAllowed())return;
#else
        if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("PAW_DISABLE_UPDATES")) ||
            !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("PAWCURSOR_PACK_TEST_DIR")) ||
            !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")))return;
#endif
        var entry=Assembly.GetEntryAssembly();
        if(entry==null || entry.EntryPoint==null || entry.EntryPoint.DeclaringType!=typeof(DesktopCat))return;
        foreach(string arg in Environment.GetCommandLineArgs())
            if(arg.StartsWith("--test",StringComparison.OrdinalIgnoreCase) ||
               arg.StartsWith("--bench",StringComparison.OrdinalIgnoreCase) ||
               arg.StartsWith("--memory",StringComparison.OrdinalIgnoreCase))return;
        var folder=Path.GetDirectoryName(config);
        updates=new UpdatePreferences(folder);
#if PAW_CARD_LAB
#if !PAW_RELEASE_CHANNEL
        // Honor an earlier opt-out without sharing the installed version's
        // last-seen time, downloads or preferences file.
        if(!File.Exists(Path.Combine(folder,"updates-v1.txt"))){
            var stable=new UpdatePreferences(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),"PawCursorFusion"));
            updates.Automatic=stable.Automatic;
            updates.Source=stable.Source;
        }
#endif
        studio.UpdateOptions=updates;
        studio.CheckForUpdates=ShowUpdate;
        studio.UpdateChoice=ChangeUpdates;
#endif
#if !PAW_NATIVE_STUDIO
        updateDelay=new System.Windows.Forms.Timer();
        updateDelay.Tick+=DailyCheck;
        ScheduleUpdateCheck();
#endif
    }
    void StopUpdates()
    {
#if PAW_CARD_LAB
        studio.UpdateOptions=null;
        studio.CheckForUpdates=null;
        studio.UpdateChoice=null;
#endif
        if(updateDelay!=null){updateDelay.Dispose();updateDelay=null;}
        if(automaticCheck!=null)automaticCheck.Cancel();
        if(appUpdate!=null)appUpdate.Dispose();
        if(packUpdate!=null)packUpdate.Dispose();
    }
    void ScheduleUpdateCheck()
    {
        if(updateDelay==null || shuttingDown)return;
        updateDelay.Stop();
        if(!updates.Automatic)return;
        var now=DateTime.UtcNow;
        long remaining=updates.Due(now)?0:TimeSpan.TicksPerDay-(now.Ticks-updates.LastAttempt);
        updateDelay.Interval=(int)Math.Max(45000,remaining/TimeSpan.TicksPerMillisecond);
        updateDelay.Start();
    }
    async void DailyCheck(object sender,EventArgs args)
    {
        if(shuttingDown || updateDelay==null)return;
        updateDelay.Stop();
        var now=DateTime.UtcNow;
        if(!updates.Due(now) || automaticCheck!=null || appUpdate!=null || packUpdate!=null)
        {
            ScheduleUpdateCheck();
            return;
        }
        updates.LastAttempt=now.Ticks;
        updates.Save();
        int source=updates.Preferred;
        using(var cancel=automaticCheck=new CancellationTokenSource())
        {
            try
            {
                var item=await Task.Run(()=>new UpdateService(library).Check(1,UpdateKey,AppVersion,source,cancel.Token));
                if(shuttingDown || cancel.IsCancellationRequested || (!item.Available && !item.AppAvailable))return;
                bool companions=item.IsCompanion && item.Available;
                string text=companions
                    ?U("已安装的小伙伴有更新。","已安裝的小夥伴有更新。","Installed companions have updates.")
                    :U("主程序有更新。","主程式有更新。","An app update is available.");
                if(companions && item.AppAvailable)
                    text+=U("主程序也有更新。","主程式也有更新。"," An app update is also available.");
                UpdateNotice(text+U(" 请右键托盘图标查看。"," 請右鍵點選系統匣圖示查看。"," Right-click the tray icon to review."),false);
            }
            catch(Exception){/* Background checks are best effort and never install anything. */}
            finally{automaticCheck=null;ScheduleUpdateCheck();}
        }
    }
    // The Studio action badge is only one short line. Keep the full notice
    // readable even when the panel happens to be open during a daily check.
    void UpdateNotice(string message,bool warning)
    {
        if(test || shuttingDown || IsDisposed)return;
        tray.ShowBalloonTip(6000,ProductLabel,message,warning?ToolTipIcon.Warning:ToolTipIcon.Info);
    }
    void ChangeUpdates(bool automatic,int source)
    {
        if(automaticCheck!=null)automaticCheck.Cancel();
        updates.Automatic=automatic;
        updates.Source=source;
#if PAW_NATIVE_STUDIO
        NativeSavePreferences(updates);
#else
        updates.Save();
#endif
        ScheduleUpdateCheck();
        if(!updates.Saved)UpdateNotice(U("更新偏好暂时无法保存，本次运行仍会生效。",
            "更新偏好暫時無法儲存，本次執行仍會生效。","Update settings apply for this session only. They could not be saved."),true);
    }
    void AddUpdateMenu()
    {
        if(updates==null || shuttingDown)return;
#if PAW_NATIVE_STUDIO
        NativeUpdateItems(trayMenu,updates,U,ShowUpdate,ChangeUpdates);
    }
    static void NativeUpdateItems(ContextMenuStrip trayMenu,UpdatePreferences updates,
        Func<string,string,string,string> U,Action<bool> ShowUpdate,Action<bool,int> ChangeUpdates){
#endif
        trayMenu.Items.Add(U("检查主程序更新…","檢查主程式更新…","Check for app updates…"),null,delegate{ShowUpdate(false);});
        trayMenu.Items.Add(U("检查小伙伴更新…","檢查小夥伴更新…","Check for companion updates…"),null,delegate{ShowUpdate(true);});
        var settings=new ToolStripMenuItem(U("更新设置","更新設定","Update settings"));
        settings.DropDownItems.Add(new ToolStripMenuItem(U("每天自动检查一次","每天自動檢查一次","Check automatically each day"),null,
            delegate{ChangeUpdates(!updates.Automatic,updates.Source);}){Checked=updates.Automatic});
        settings.DropDownItems.Add(new ToolStripSeparator());
        string region=U("跟随系统地区","依系統地區","System region")+" ("+Mirror(UpdatePreferences.RegionalSource())+")";
        for(int i=0;i<=2;i++)
        {
            int source=i;
            string name=source==0?region:U("优先使用 ","優先使用 ","Prefer ")+Mirror(source);
            settings.DropDownItems.Add(new ToolStripMenuItem(name,null,
                delegate{ChangeUpdates(updates.Automatic,source);}){Checked=updates.Source==source});
        }
        trayMenu.Items.Add(settings);
        trayMenu.Items.Add(new ToolStripSeparator());
    }
    void ShowUpdate(bool companions)
    {
        if(test || shuttingDown || updates==null)return;
        if(automaticCheck!=null)automaticCheck.Cancel();
        var window=companions?packUpdate:appUpdate;
        if(window!=null)
        {
            if(window.WindowState==FormWindowState.Minimized)window.WindowState=FormWindowState.Normal;
            window.Activate();
            return;
        }
        window=new UpdateWindow(this,companions);
        if(companions)packUpdate=window;else appUpdate=window;
        window.FormClosed+=delegate{if(companions)packUpdate=null;else appUpdate=null;};
        // Studio is topmost while open. Keep its modeless update window visible.
        if(studio.Visible)window.Show(studio);else window.Show();
    }

    // One modeless window per channel. Only a visible action button can
    // start the next step. A check never doubles as download consent.
    sealed partial class UpdateWindow : Form
    {
        enum Step { Check,Download,Install }
        readonly DesktopCat host;
        readonly bool companions;
        readonly string cacheRoot;
        readonly UpdateService service;
        Font bodyFont,headingFont;
        int dots;
        readonly Label heading=new Label(),source=new Label(),hint=new Label();
        readonly Panel card=new Panel();
        readonly TextBox details=new TextBox();
        readonly ProgressBar progress=new ProgressBar();
        readonly Button action=new Button(),dismiss=new Button();
        CancellationTokenSource running;
        UpdateOffer offer;
        string installer;
        Step next;
        bool closing;

        string T(string simple,string traditional,string en){return host.U(simple,traditional,en);}
        string CloseText {get{return T("关闭","關閉","Close");}}
        string AppAlso {get{return T("主程序也有更新，请从托盘单独检查。","主程式也有更新，請從系統匣單獨檢查。","An app update is also available. Check it separately from the tray.");}}
#if PAW_CARD_LAB && !PAW_RELEASE_CHANNEL
        string Instructions {get{return T("将打开正式版安装向导，体验版程序和卡册仍会保留。","將開啟正式版安裝精靈，體驗版程式與卡冊仍會保留。","Setup installs the stable edition separately. This preview and its album will remain.");}}
#else
        string Instructions {get{return T("安装时请从托盘退出 PawCursor，安装完成后重新打开。",
            "安裝時請從系統匣結束 PawCursor，安裝完成後重新開啟。",
            "Quit PawCursor from the tray during setup. Start it again after installation.");}}
#endif
        bool Stopped {get{return IsDisposed || Disposing || host.shuttingDown;}}
        internal UpdateWindow(DesktopCat owner,bool packs)
        {
            host=owner;
            companions=packs;
            service=new UpdateService(library);
            cacheRoot=host.updates.CacheRoot;
            SuspendLayout();
            AutoScaleMode=AutoScaleMode.None;
            Text=ProductLabel+"   ·   "+(packs?T("小伙伴更新","小夥伴更新","Companion updates"):T("主程序更新","主程式更新","App updates"));
            Icon=host.smallIcon??host.icon;
            StartPosition=FormStartPosition.CenterScreen;
#if PAW_NATIVE_STUDIO_CHECKS
            Opacity=0;ShowInTaskbar=false;
#endif
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            details.Dock=DockStyle.Fill;
            details.Multiline=details.ReadOnly=true;
            details.BorderStyle=BorderStyle.None;
            details.TabStop=false;
            card.Controls.Add(details);
            details.AccessibleName=T("更新内容","更新內容","Update contents");
            foreach(var label in new[]{heading,source,hint})label.UseMnemonic=false;
            Controls.AddRange(new Control[]{heading,source,card,hint,progress,action,dismiss});
            action.Click+=delegate{Run(next);};
            dismiss.Click+=delegate{if(running==null)Close();else CancelWork();};
            CancelButton=dismiss;
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(running!=null && e.CloseReason==CloseReason.UserClosing && !host.shuttingDown)
                {
                    e.Cancel=closing=true;
                    CancelWork();
                }
            };
            action.Visible=progress.Visible=false;
            dismiss.Text=CloseText;
            Shown+=delegate{Run(Step.Check);};
            SetDpi(96);
            ResumeLayout();
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr window);
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try{SetDpi((int)GetDpiForWindow(Handle));}
            catch(EntryPointNotFoundException){using(var g=CreateGraphics())SetDpi((int)g.DpiX);}
            ApplyTheme(host.studio.UpdateDark);
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(!IsHandleCreated || host==null || Stopped)return;
            if(m.Msg==0x02e0)SetDpi((int)((long)m.WParam&65535)); // WM_DPICHANGED
            if(m.Msg==0x001a)ApplyTheme(host.studio.UpdateDark); // WM_SETTINGCHANGE
        }
        void ApplyTheme(bool dark)
        {
            if(SystemInformation.HighContrast)return;
            StudioWindow.UpdateCaption(Handle,dark);
            BackColor=Pocket.PenKit.C(dark?0x202329:0xfffefd);
            ForeColor=Pocket.PenKit.C(dark?0xf6f6fb:0x202c3d);
            hint.ForeColor=source.ForeColor=Pocket.PenKit.C(dark?0xb5becd:0x606b7a);
            details.BackColor=card.BackColor=Pocket.PenKit.C(dark?0x2f333b:0xf4f3f0);
            details.ForeColor=dismiss.ForeColor=ForeColor;
            action.FlatStyle=dismiss.FlatStyle=FlatStyle.Flat;
            dismiss.BackColor=Pocket.PenKit.C(dark?0x282c34:0xffffff);
            dismiss.FlatAppearance.BorderColor=Pocket.PenKit.C(dark?0x434953:0xe6e4df);
            action.FlatAppearance.BorderSize=0;
            action.BackColor=Pocket.PenKit.C(dark?0xf58140:0xb9470f);
            action.ForeColor=dark?BackColor:Color.White;
        }
        int Px(int logical){return (logical*dots+48)/96;}
        void SetDpi(int dpi)
        {
            if(dpi<=0 || dots==dpi)return;
            dots=dpi;
            string typeface=host.lang<2?"Microsoft YaHei UI":"Segoe UI";
            var oldBody=bodyFont;var oldHeading=headingFont;
            Font=bodyFont=new Font(typeface,13*dpi/96f,FontStyle.Regular,GraphicsUnit.Pixel);
            heading.Font=headingFont=new Font(typeface,18*dpi/96f,FontStyle.Bold,GraphicsUnit.Pixel);
            if(oldBody!=null)oldBody.Dispose();
            if(oldHeading!=null)oldHeading.Dispose();
            Arrange();
        }
        int Measure(string text,int width)
        {
            if(String.IsNullOrEmpty(text))return 0;
            return TextRenderer.MeasureText(text,Font,new Size(width,Int32.MaxValue),
                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl).Height;
        }
        void Arrange()
        {
            SuspendLayout();
            int margin=Px(20),width=Px(438);
            heading.SetBounds(margin-Px(2),Px(15),width+Px(4),headingFont.Height+Px(3));
            source.SetBounds(margin-Px(2),heading.Bottom+Px(4),width+Px(4),Font.Height+Px(2));
            int rows=Math.Max(Font.Height,Measure(details.Text,width-Px(24)));
            int max=Font.Height*4;
            details.TabStop=rows>max;
            details.ScrollBars=rows>max?ScrollBars.Vertical:ScrollBars.None;
            card.Padding=new Padding(Px(11),Px(9),Px(9),Px(9));
            card.SetBounds(margin,source.Bottom+Px(11),width,Math.Min(max,rows)+Px(20));
            int top=card.Bottom;
            int lines=Measure(hint.Text,width);
            hint.SetBounds(margin-Px(2),top+Px(11),width+Px(4),lines+Px(2));
            if(lines>0)top=hint.Bottom;
            progress.SetBounds(margin,top+Px(10),width,Px(7));
            if(running!=null)top=progress.Bottom;
            int cancelWidth=Math.Max(Px(88),TextRenderer.MeasureText(dismiss.Text,Font).Width+Px(28));
            int actionWidth=Math.Max(Px(120),TextRenderer.MeasureText(action.Text,Font).Width+Px(30));
            dismiss.SetBounds(margin+width-cancelWidth,top+Px(16),cancelWidth,Px(35));
            action.SetBounds(dismiss.Left-actionWidth-Px(10),dismiss.Top,actionWidth,dismiss.Height);
            ClientSize=new Size(width+margin*2,dismiss.Bottom+Px(18));
            ResumeLayout();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                if(running!=null)running.Cancel();
                if(headingFont!=null)headingFont.Dispose();
                if(bodyFont!=null)bodyFont.Dispose();
            }
            base.Dispose(disposing);
        }
        void CancelWork()
        {
            heading.Text=T("正在取消…","正在取消…","Cancelling…");
            dismiss.Enabled=false;
            running.Cancel();
        }
        static string SizeText(long bytes)
        {
            if(bytes<1024)return bytes.ToString(CultureInfo.InvariantCulture)+" B";
            bool large=bytes>=1048576;
            return (bytes/(large?1048576.0:1024.0)).ToString("0.##",CultureInfo.CurrentCulture)+(large?" MiB":" KiB");
        }
        void Present(string title,string message,Step step,string button)
        {
            heading.Text=title;
            hint.Text=message;
            next=step;
            action.Text=button;
            action.Visible=button!=null;
            dismiss.Text=CloseText;
        }
        void SourceDetails()
        {
            source.Text=T("来源  ","來源  ","Source  ")+Mirror(offer.Source);
            if(offer.Available)source.Text+="     ·     "+T("下载大小  ","下載大小  ","Download size  ")+SizeText(offer.Bytes);
        }
        string PackList()
        {
            // The short notification summary can omit entries. Consent covers
            // every item in this exact offer, so show the complete signed list.
            var list=new System.Text.StringBuilder();
            foreach(var pack in offer.Packs)
            {
                if(list.Length>0)list.AppendLine();
                if(pack.New)list.Append(T("新增  ","新增  ","New  "));
                list.Append(host.lang<2?pack.Chinese:pack.English);
                list.Append("    v").Append(pack.Revision.ToString(CultureInfo.InvariantCulture));
                list.Append("    ").Append(SizeText(pack.Bytes));
            }
            return list.ToString();
        }
        void DisplayOffer()
        {
            SourceDetails();
            if(!offer.Available)
            {
                Present(companions?T("小伙伴已是最新","小夥伴已是最新","Companions are up to date"):
#if PAW_CARD_LAB && !PAW_RELEASE_CHANNEL
                    T("暂无更新的正式版","暫無更新的正式版","No newer stable release"),
#else
                    T("主程序已是最新","主程式已是最新","PawCursor is up to date"),
#endif
                    companions && offer.AppAvailable?AppAlso:"",Step.Check,null);
                return;
            }
            if(offer.IsCompanion!=companions || (!companions && offer.Key!=UpdateKey))throw new InvalidDataException();
            details.Text=companions?PackList():offer.Name;
            if(companions)
            {
                string title=String.Format(T("共 {0} 个小伙伴，其中新增 {1} 个","共 {0} 個小夥伴，其中新增 {1} 個",
                    "Companions  ·  {0} total, {1} new"),offer.Count,offer.NewCount);
                string note=offer.NewCount>0
                    ?T("确认后将安装上列全部小伙伴，包括新增的伙伴。","確認後將安裝上列全部小夥伴，包括新增的夥伴。",
                        "This installs the entire list above, including the new companions.")
                    :T("确认后将更新上列全部小伙伴，无需重启。","確認後將更新上列全部小夥伴，無需重新啟動。",
                        "All listed companions will be updated without a restart.");
                Present(title,note+(offer.AppAvailable?Environment.NewLine+AppAlso:""),Step.Download,
                    T("下载并安装全部","下載並安裝全部","Download and install all"));
            }
            else
            {
                Present("PawCursor  "+AppVersion+"   →   "+offer.Version,
                    T("下载后可选择何时打开安装向导。","下載後可選擇何時開啟安裝精靈。","You choose when to open the installer. ")+Instructions,
                    Step.Download,T("下载安装包","下載安裝套件","Download installer"));
            }
            dismiss.Text=T("稍后","稍後","Later");
        }

        void Failed(Exception error,bool cancelled)
        {
            bool invalid=error is InvalidDataException || error is System.Security.Cryptography.CryptographicException;
            string title=cancelled?T("已取消","已取消","Cancelled"):
                invalid?T("更新校验未通过","更新驗證失敗","Update verification failed"):
                T("更新未完成","更新未完成","Update could not finish");
            string note=cancelled?"":invalid
                ?T("请重新检查更新，或从托盘的更新设置切换来源。",
                    "請重新檢查更新，或從系統匣的更新設定切換來源。",
                    "Check again or switch sources under Update settings in the tray.")
                :error is Win32Exception
                    ?T("无法打开 Windows 安装向导。请确认系统允许安装 MSI。",
                        "無法開啟 Windows 安裝精靈。請確認系統允許安裝 MSI。",
                        "Windows Installer could not open. Check whether this PC permits MSI installation.")
                    :T("请检查网络、磁盘空间和文件夹权限，或从更新设置切换来源。",
                        "請檢查網路、磁碟空間與資料夾權限，或從更新設定切換來源。",
                        "Check your connection, disk space and folder permissions, or switch update sources.");
            Present(title,note,Step.Check,T("重新检查","重新檢查","Check again"));
        }
        async void Run(Step step)
        {
            if(Stopped || running!=null)return;
#if PAW_NATIVE_STUDIO
            if(NativeOffline){
                Present(T("离线模式","離線模式","Offline"),T("未连接更新服务。","未連線至更新服務。","Update checks are disabled."),Step.Check,null);
                return;
            }
#endif
            action.Enabled=false;
            dismiss.Text=T("取消","取消","Cancel");
            progress.Style=step==Step.Download?ProgressBarStyle.Blocks:ProgressBarStyle.Marquee;
            progress.Value=0;
            progress.Visible=true;
            using(var stop=running=new CancellationTokenSource())
            {
                var token=stop.Token;
                try
                {
                    if(step==Step.Check)
                    {
                        int mirror=host.updates.Preferred;
                        heading.Text=T("正在检查更新…","正在檢查更新…","Checking for updates…");
                        source.Text=T("首选来源  ","優先來源  ","Preferred source  ")+Mirror(mirror);
#if PAW_CARD_LAB && !PAW_RELEASE_CHANNEL
                        details.Text="PawCursor  "+AppVersion+T("  ·  体验版","  ·  體驗版","  ·  Preview");
#else
                        details.Text=ProductLabel+"   "+AppVersion;
#endif
                        hint.Text=companions?T("正在查找已安装小伙伴的更新和可选新伙伴。",
                            "正在尋找已安裝小夥伴的更新與可選新夥伴。",
                            "Checking installed companions and looking for new ones."):"";
                        action.Visible=false;
                        Arrange();
                        offer=await Task.Run(()=>service.Check(companions?5:6,UpdateKey,AppVersion,mirror,token));
                        token.ThrowIfCancellationRequested();
                        if(!Stopped)DisplayOffer();
                    }
                    else if(step==Step.Download)
                    {
                        string status=T("正在下载并校验","正在下載並驗證","Downloading and verifying");
                        heading.Text=status+"…";
                        IProgress<int> report=new Progress<int>(delegate(int n){
                            if(Stopped || running!=stop || token.IsCancellationRequested)return;
                            progress.Value=Math.Max(0,Math.Min(100,n));
                            heading.Text=status+"   "+progress.Value+"%";
                        });
                        Arrange();
                        installer=await Task.Run(()=>service.Apply(offer,cacheRoot,report.Report,token));
                        if(Stopped)return;
                        SourceDetails(); // A mirror may have served the verified download.
                        if(companions)
                        {
                            host.ScheduleCatalog();
                            Present(T("小伙伴已安装","小夥伴已安裝","Companions installed"),
                                T("小伙伴列表会自动刷新，无需重启。","小夥伴清單會自動重新整理，無需重新啟動。",
                                  "The companion list will refresh automatically. No restart is needed.")+
                                (offer.AppAvailable?Environment.NewLine+AppAlso:""),Step.Check,
                                offer.NewCount==0?T("查看可选新伙伴","查看可選新夥伴","Check for new companions"):null);
                        }
                        else
                        {
                            token.ThrowIfCancellationRequested();
                            Present(T("安装包已下载并校验","安裝套件已下載並驗證","Installer downloaded and verified"),
                                Instructions,Step.Install,T("打开安装向导","開啟安裝精靈","Open installer"));
                        }
                    }
                    else
                    {
                        heading.Text=T("正在核验安装包…","正在驗證安裝套件…","Verifying installer…");
                        Arrange();
                        var command=InstallerCommand(cacheRoot,installer);
                        if(!String.Equals(Path.GetFileName(installer),offer.Name,StringComparison.Ordinal))
                            throw new InvalidDataException();
                        using(var file=new FileStream(installer,FileMode.Open,FileAccess.Read,FileShare.Read))
                        {
                            if(!await Task.Run(()=>UpdateFeed.Verify(offer,installer,token)))throw new InvalidDataException();
                            token.ThrowIfCancellationRequested();
                            if(Stopped)return;
                            if(host.test)throw new InvalidOperationException();
                            using(var child=Process.Start(command))if(child==null)throw new Win32Exception();
                        }
                        Present(T("已打开 Windows 安装向导","已開啟 Windows 安裝精靈","Windows Installer opened"),
                            Instructions,Step.Check,null);
                    }
                }
                catch(Exception error)
                {
                    if(!Stopped)Failed(error,token.IsCancellationRequested || error is OperationCanceledException);
                }
                finally
                {
                    running=null;
                    if(!Stopped)
                    {
                        progress.Visible=false;
                        action.Enabled=dismiss.Enabled=true;
                        Arrange();
                        ActiveControl=dismiss;
                        if(closing)Close();
                    }
                }
            }
        }
    }

    // Windows owns the installation UI. No executable or switches come from
    // the manifest and the portable app's files are never renamed or replaced.
    internal static ProcessStartInfo InstallerCommand(string folder,string file)
    {
        if(String.IsNullOrEmpty(file) || file.Length<6 || file.IndexOfAny(Path.GetInvalidPathChars())>=0 ||
            !Path.IsPathRooted(file) || file.IndexOf(':',2)>=0 ||
            !String.Equals(Path.GetExtension(file),".msi",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        string root=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        string path=Path.GetFullPath(file);
        if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),"/i \""+path+"\""){
            UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory
        };
    }
}

sealed partial class StudioWindow
{
#if PAW_CARD_LAB
    internal UpdatePreferences UpdateOptions;
    internal Action<bool> CheckForUpdates;
    internal Action<bool,int> UpdateChoice;
#endif
    internal bool UpdateDark {get{return Visible?dark:DetectDarkTheme();}}
    internal static void UpdateCaption(IntPtr window,bool darkMode)
    {
        try
        {
            int value=darkMode?1:0;
            if(DwmSetWindowAttribute(window,20,ref value,sizeof(int))!=0)
                DwmSetWindowAttribute(window,19,ref value,sizeof(int));
        }
        catch(DllNotFoundException){}
        catch(EntryPointNotFoundException){}
    }
}
#endif
