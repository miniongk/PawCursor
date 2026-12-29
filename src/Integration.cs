using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.ComponentModel;
using Pocket;

partial class DesktopCat
{
    readonly Roster roster = new Roster();
    readonly Companions companions = new Companions();
    readonly Overlay overlay = new Overlay();
    readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    readonly string[] predecessors={
        @"Local\PawCursor.RuntimeLab.Exit",
#if PAW_ANIMAL_LAB
        @"Local\PawCursor.Fusion.Exit", @"Local\PawCursor.RedPanda.Exit",
#elif PAWCURSOR_PREVIEW
        @"Local\PawCursor.Fusion.Exit", @"Local\PawCursor.Preview.Exit", @"Local\PawCursor.Nearby.Exit",
        @"Local\PawCursor.Nearby2.Exit", @"Local\PawCursor.Nearby3.Exit",
#else
        @"Local\PawCursor.AnimalLab.Exit", @"Local\PawCursor.RedPanda.Exit", @"Local\PawCursor.Nearby3.Exit",
#endif
        @"Local\PawPocketLive.Exit", @"Local\PawCursor.Desktop.Exit" };
    EventWaitHandle openRequested, desktopRequested;
    string PartnerFile { get {return Path.Combine(Path.GetDirectoryName(config),"partners.txt");} }
    bool shuttingDown, rawListening, openOnLaunch, startOnDesktop, menuOpen, legacy;
    bool saved=true, artReady=true, privacyReady=true;
    int rawPress;
    double ignoreThrough,legacyPoll;
    Rectangle pocketArea;
    static void ReportTestError(Exception ex)
    {
        Console.Error.WriteLine(ex);
        try
        {
            string file=Environment.GetEnvironmentVariable("PAWCURSOR_TEST_ERROR");
            if(!String.IsNullOrEmpty(file)) File.WriteAllText(file,ex.ToString());
        }catch(Exception) { }
    }
    static bool IsEmbedded(string file,string digest)
    {
#if PAW_SPLIT
        return MediaStore.CheckArtwork(file,digest);
#else
        using(var source=typeof(DesktopCat).Assembly.GetManifestResourceStream(file))
        {
            if(source==null)return false;
            using(var hash=System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(source)).Replace("-","")==digest;
        }
#endif
    }
    internal static bool HasArtwork()
    {
        try
        {
            return IsEmbedded("Parts.bin","E631D63670711FB5BE36BEA0B6C408A790CFA0A245DE4A406326AB9D2221E274") &&
                   IsEmbedded("Shelf.png","FD8FDBE36B2439CF245B0147D19F40A4F1AE3DC8D13ED934E6F37F4539123B5E");
        }
        catch(IOException) {return false;}
        catch(System.Security.Cryptography.CryptographicException) {return false;}
    }
    void LoadPartners(int volume)
    {
        bool loaded=false;
        if(!test)
        {
            try
            {
                var file=new FileInfo(ReadPreference(PartnerFile));
                loaded=file.Exists && file.Length<=1024 && roster.Parse(File.ReadAllText(file.FullName));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        if(!loaded)
        {
            var options=new Settings();
            roster.Import(coat,selected,Math.Max(0,Array.IndexOf(levels,volume)),!test && options.Read()? options : null);
        }
        SyncCoat();
        artReady=HasArtwork();
        if(!test && roster.Active!=0 && (!artReady || !ValidateRole(roster.Current)))
            roster.Active=Partner.Cat;
    }
    void SyncCoat()
    {
        coat=roster.Slots[0].Id;
        selected=roster.Slots[0].Size;
    }
    // Decode and paint a complete candidate before retiring the existing scene.
    bool ValidateRole(Partner role)
    {
        if(!role.Valid)return false;
        if(role.Kind==Partner.Cat)return true;
        if(!artReady)return false;
        try
        {
            using(var frame=new Bitmap(365,262))
            using(Graphics g=Graphics.FromImage(frame))
            using(var cat=role.Duo?new Cat(2):null)
            {
                var probe=new Companions();
                var p=new Vec(236,146);
                probe.Start(role,new RectangleF(0,0,365,262),1,p,true);
                probe.Step(.016,p,false);
                probe.Draw(g,cat);
                Shelf.Validate(g,role.ArtId);
            }
            return true;
        }
        catch(Exception e)
        {
            System.Diagnostics.Trace.WriteLine(e);
            artReady=false;
            Art.Release(); Shelf.Release();
            return false;
        }
    }
    bool HasPredecessor(bool handover)
    {
        bool any=false;
        foreach(string name in predecessors)
        {
            EventWaitHandle handle;
            try
            {
                if(EventWaitHandle.TryOpenExisting(name,out handle))
                    using(handle){any=true; if(handover)handle.Set();}
            }catch(UnauthorizedAccessException) {any=true;}
        }
        return any;
    }
    void CheckLegacy(bool initial)
    {
        legacyPoll=clock.Elapsed.TotalSeconds+(legacy?.36:2.5);
        bool previousApp=HasPredecessor(false);
        if(legacy==previousApp)
        {
            if(!legacy && !initial && ((studioShortcut && !hotkeyRegistered) || (pauseKey!=0 && !pauseRegistered)))
            {
                bool oldKey=hotkeyRegistered,oldPause=pauseRegistered;
                RegisterShortcut();
                if(hotkeyRegistered!=oldKey || pauseRegistered!=oldPause) SyncStudio();
            }
            return;
        }
        legacy=previousApp;
        if(legacy)ClearShortcuts();
        if(!legacy)RegisterShortcut();
        if(!initial) {Rearm(); SyncStudio();}
        else if(legacy)timer.Interval=110;
    }
    void SwitchFromLegacy()
    {
        if(!legacy)return;
        // Explicit Studio action only. Ask older apps to run their own exit
        // routines, then wait for both handles to disappear. Never kill a process.
        HasPredecessor(true);
        legacyPoll=0;
    }
    void FlushInput()
    {
        last=clock.Elapsed.TotalSeconds;
        ignoreThrough=last+.125;
        rawPress=wheel=priorVol=0;
        priorButtons=MouseButtonsDown();
        dragging=false;
        demo="";
        anchor=Cursor.Position;
    }
    void Withdraw(bool flush=true)
    {
        probe.Stop();
        ready=false;
        if(Visible)Hide();
        if(overlay.Visible)overlay.Hide();
        laserOverlay.HideOverlay();
        effects.ResetScene();
        if(flush)FlushInput();
    }
    void RetainActiveArt()
    {
        // The Studio can reuse the current role choices during a quick
        // reopen. Its idle timer calls us again after that short interval.
        if(shuttingDown || IsDisposed || studio.Visible)return;
        Partner live=roster.Current;
#if PAW_ANIMALS
        if(!studio.KeepPreviewFigures(live))
#endif
        {
            if(live.Kind==Partner.Cat)Wardrobe.Retain();
            else Wardrobe.Retain(live.ArtId);
        }
        if(live.Kind==Partner.Cat)
        {
            if(!overlay.Visible)overlay.DropIdleBuffer();
        }
        else
        {
            if(!live.Duo && !Visible && side>0)
            {
                EndRenderer();
                Release();
                side=0;dibPixels=IntPtr.Zero;
            }
        }
    }
    void Rearm()
    {
        if(shuttingDown || IsDisposed)return;
        if(test){RetainActiveArt();return;}
        gameHidden=false;
        gameButtons=gameVolume=0;
        Withdraw();
        RetainActiveArt();
        checkScreenAt=0;
        ApplyCursorToy();
        UseSound(studio.Visible?studio.Selection.Kind:roster.Active);
        timer.Interval=PanelOpen || paused || legacy ? 95 : 10;
    }
    void UseSound(int kind)
    {
        effects.ResetScene();
        effects.SetVolume(roster.Muted || paused ? 0 : levels[roster.Levels[kind]]);
    }
    void ToggleMute()
    {
        roster.Muted=!roster.Muted;
        UseSound(studio.Visible?studio.Selection.Kind:roster.Active);
        SaveOptions(); SyncStudio();
    }
    void TogglePause()
    {
        paused=!paused;
        Rearm();
        SyncStudio();
    }
    void SelectRole(Partner target)
    {
        if(!ValidateRole(target)) { SyncStudio(); return; }
        roster.Select(target);
        SyncCoat(); SaveOptions(); SyncStudio();
        if(studio.Visible)studio.HidePanel();
        else Rearm();
    }
    void ReturnToPrevious()
    {
        if(roster.HasPrevious) SelectRole(roster.Previous);
    }
    void ConnectPartners()
    {
        tray.ContextMenuStrip=trayMenu;
        tray.MouseUp+=delegate(object sender,MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left && !shuttingDown)ToggleStudio();
        };
        trayMenu.Opening+=delegate(object sender,CancelEventArgs args)
        {
            args.Cancel=false;
            menuOpen=true;
            FlushInput();
            while(trayMenu.Items.Count>0)trayMenu.Items[0].Dispose();
            var words=new Words(lang);
            trayMenu.Items.Add(words.Show,null,delegate {if(!studio.Visible) ToggleStudio(); else studio.Activate();});
            if(roster.HasPrevious && (artReady || roster.Previous.Kind==0))trayMenu.Items.Add(words.Switch+"  "+words.Name(roster.Previous),null,delegate{ReturnToPrevious();});
            trayMenu.Items.Add(new ToolStripSeparator());
            if(legacy)trayMenu.Items.Add(words.OldLive,null,delegate{SwitchFromLegacy();});
            trayMenu.Items.Add(paused?words.Resume:words.Pause,null,delegate{TogglePause();});
            trayMenu.Items.Add(roster.Muted?words.SoundOn:words.MuteAll,null,delegate{ToggleMute();});
            trayMenu.Items.Add(new ToolStripSeparator());
#if PAW_PACKS
            AddContentMenu(words);
#endif
            trayMenu.Items.Add(Locale.Get(lang).Quit,null,delegate{Close();});
        };
        trayMenu.Closed+=delegate {menuOpen=false;if(!shuttingDown)FlushInput();};
        studio.VisibleChanged+=delegate { if(started)Rearm(); };
#if PAW_ANIMALS
        studio.FiguresIdle+=RetainActiveArt;
#endif
        studio.Chosen+=SelectRole;
        studio.ComfortChanged+=SetComfort;
        studio.TryChanged+=Rearm;
        studio.PreviousRequested+=ReturnToPrevious;
        studio.HandoverRequested+=SwitchFromLegacy;
        studio.MuteRequested+=ToggleMute;
        studio.RolePreviewed+=delegate(int kind){ if(!test)UseSound(kind); };
        studio.VolumePicked+=delegate(int id)
        {
            int kind=studio.Selection.Kind;
            roster.Levels[kind]=id;
            UseSound(kind);
            SaveOptions(); SyncStudio();
            if(!paused && !roster.Muted && id>0)studio.TrySound();
        };
        studio.PreviewSound+=delegate(Kitten cat,int id)
        {
            if(studio.Visible && !test && !paused)
#if PAW_ANIMALS
                effects.PartnerStep(id,cat.state,clock.Elapsed.TotalSeconds,cat.hit,cat.voice,cat.motionCue);
#else
                effects.Step(cat.state,clock.Elapsed.TotalSeconds,Cat.UsesChirp(id),cat.hit,cat.voice,cat.motionCue);
#endif
        };
        studio.FigureSound+=delegate(Cue cue)
        {
#if PAW_ANIMALS
            if(studio.Visible && !test && !paused)effects.FigureCue(studio.Selection,cue,clock.Elapsed.TotalSeconds);
#else
            if(studio.Visible && !test && !paused)effects.Doll(cue,clock.Elapsed.TotalSeconds);
#endif
        };
        companions.Sound+=delegate(Cue cue)
        {
#if PAW_ANIMALS
            if(!studio.Visible && !paused && !legacy && guide.Audible)effects.FigureCue(companions.Role,cue,clock.Elapsed.TotalSeconds);
#else
            if(!studio.Visible && !paused && !legacy && guide.Audible)effects.Doll(cue,clock.Elapsed.TotalSeconds);
#endif
        };
    }

    void RenderCompanions(Input input, bool visible)
    {
        Partner role=DesktopRole;
        bool reset=RefreshWorkArea(role,input.pointer);
        var sample=new FrameInput{
            x=input.pointer.X,y=input.pointer.Y,time=input.time,dt=input.dt,reset=reset,
            press=PanelOpen?0:input.raw,scroll=PanelOpen?0:input.scroll,
            dragging=input.dragging,precision=input.precision,textPointer=input.textPointer,menu=input.menu,
            leftHeld=!PanelOpen && input.leftHeld,busy=input.busy,
            noPointer=!visible,reduced=reducedMotion,caret=caret,obscured=input.obscured
        };
        ObserveBackground(input,role,reset);
        guide.Cast(companions,role,pocketArea,dpi,sample);
        if(reset && role.Duo)CreateSurface();
        if(!guide.Audible || studio.Visible)effects.Stop();
        byte alpha=test?(byte)0:guide.Alpha;
        if(role.Duo)
        {
            Vec foot=companions.Duet.CatFoot;
            Point pos=PaintCat(foot.X,foot.Y,(float)companions.Unit,6,companions.Duet.Cat.pose,companions.Actors.Time);
            var size=new Size(side,side);
            Point origin=Point.Empty;
            var blend=new Blend{opacity=alpha,alpha=1};
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref origin,0,ref blend,2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if(!Visible)Show();
        }
        else if(Visible)Hide();
        overlay.PlaceScene(companions.Actors,alpha,guide);
        if(input.time>raise)
        {
            if(role.Duo)SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
            SetWindowPos(overlay.Handle,new IntPtr(-1),0,0,0,0,0x13);
            raise=input.time+3;
        }
        timer.Interval=companions.Actors.Sleeping && companions.Calm?64:companions.Calm?32:10;
    }
}
