#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// The Studio owns one child page, including the collection and the detailed
// fitting tools. Hiding the parent releases the whole page and its renderers.
partial class DesktopCat
{
    void ShowStudioHome(){
        if(!studio.Visible)ToggleStudio();
        else { studio.ResumeHome(false);studio.Activate(); }
    }
    CardBook.Recipes studioRecipes;
#if PAW_PACKS
    int studioGeneration;
#endif
    CardBook.Recipes StudioRecipes(){
#if PAW_PACKS
        if(studioGeneration!=PawCatalog.Generation){
            studioRecipes=null;
            studioGeneration=PawCatalog.Generation;
        }
#endif
        return studioRecipes??(studioRecipes=new CardBook.Recipes());
    }
    void PrepareHomePage(){
        if(studio.Lounge!=null||studio.IsDisposed||shuttingDown)return;
        CardRoom page=null;
        try{
            if(!test&&companionPacks==null)StartCompanionPacks();
            var collection=new CardBook(Path.GetDirectoryName(config),new Random(),companionPacks,true,StudioRecipes());
            page=CreateAlbum(collection);
            studio.InstallHome(page,roster.Current,artReady,UseStudioFit);
        }catch(Exception e){
            if(page!=null)page.Dispose();
            if(!(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException||e is FormatException))throw;
            MessageBox.Show("卡册暂时无法读取，已保留原存档。请关闭占用文件的程序后重新打开 Studio。"+Environment.NewLine+e.Message,
                "PawCursor Studio",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
    // No live changes while fitting. The selection is staged first, then the
    // optional card rename, and the wardrobe is committed last. A competing
    // writer must leave the draft and its cards available for another try.
    string UseStudioFit(StudioSession session){
        var f=session.Active;
        if(shuttingDown||!session.CanUse(f))return "还有未收集的卡片，先换下试穿的单品吧";
        if(HasPredecessor(false))return "另一个版本仍在运行，请先退出它";
        var c=f.Dressed();var next=roster.Slots[c.Family];next.Id=c.Id;
        if(!ValidateRole(next))return "未找到这个伙伴的本地资源，卡片仍在";
        string problem=PersistStudio(session,c,next);
        if(problem!=null)return problem;
        if(companionPacks!=null)companionPacks.Rotation.Manual();
        if(paused)TogglePause();
        SyncStudio();
        if(studio.Visible)studio.HidePanel();
        else Rearm();
        return null;
    }
    bool RotateStudioFit(StudioSession session){
        if(HasPredecessor(false)||!session.CanUse(session.Active))return false;
        var c=session.Active.Dressed();var next=roster.Slots[c.Family];next.Id=c.Id;
        if(!ValidateRole(next)||PersistStudio(session,c,next,true)!=null)return false;
        SyncStudio();Rearm();return true;
    }
    string PersistStudio(StudioSession session,PetCard c,Partner next,bool automatic=false){
        var f=session.Active;
        var dir=session.Album.Folder;
        bool numbered=f.Who.Number>0;
        bool rename=!automatic&&numbered&&f.Alias!=f.Who.Nick;
        bool figureName=!automatic&&c.IsFigure&&session.Prefs.Alias(c.Style)!=f.Alias;
        if(!AvailableForChoice(config)||!AvailableForChoice(PartnerFile)||
           !c.IsFigure&&!AvailableForChoice(Path.Combine(dir,"closet.v2"))||
           rename&&!AvailableForChoice(Path.Combine(dir,"album.v2"))||
           figureName&&!AvailableForChoice(Path.Combine(dir,"studio.v1")))
            return "设置文件正被占用，搭配还在，请稍后重试";
        var old=roster.Current;
        string backup=roster.Serialize(),alias=f.Who.Nick;
        bool wroteName=false;
        try{
            roster.Select(next);SyncCoat();SaveOptions();
            if(!saved)throw new IOException();
            if(rename){session.Album.Edit(f.Who,f.Who.Pinned,f.Alias);wroteName=true;}
            if(figureName)session.Prefs.Rename(c.Style,f.Alias);
            if(!c.IsFigure)session.Closet.Wear(c,old.Kind==Partner.Cat&&old.Id==c.Id);
            else if(!old.Equals(next))session.Closet.ForgetSwap();
        }catch(Exception ex){
            if(!(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException))throw;
            roster.Parse(backup);SyncCoat();SaveOptions();
            if(wroteName)session.Album.Edit(f.Who,f.Who.Pinned,alias);
            SyncStudio();
            return "保存未完成，已保留预览，请稍后再试";
        }
        session.Applied=f.Copy();session.Pair=false;
        return null;
    }
}

sealed partial class StudioWindow
{
    internal CardRoom Lounge;
    bool homeShowing;
    internal void InstallHome(CardRoom room,Partner currentRole,bool figures,Func<StudioSession,string> accept){
        room.TopLevel=false;
        room.FormBorderStyle=FormBorderStyle.None;
        room.Dock=DockStyle.Fill;
        room.JoinHome(this,currentRole,figures,accept);
        Lounge=room;homeShowing=true;
        Controls.Add(room);room.BringToFront();room.Show();
        stageTimer.Stop();
    }
    void DropHome(){
        homeShowing=false;
        var room=Lounge;Lounge=null;
        if(room==null)return;
        Controls.Remove(room);room.Dispose();
    }
    internal void HomeDrag(){
        if(!IsHandleCreated)return;
        ReleaseCapture();SendMessage(Handle,0xa1,2,0);
    }
    // Windows can constrain the requested form size after it creates or
    // moves the HWND. Keep native editors, drawing and hit tests in the same
    // coordinate system, including a transition to a smaller display.
    void FitStudioSurface(){
        if(Lounge==null||Trying||WindowState==FormWindowState.Minimized||
            ClientSize.Width<1||ClientSize.Height<1)return;
        dpi=Math.Min(ClientSize.Width/LogicalW,ClientSize.Height/LogicalH);
    }
    protected override void OnClientSizeChanged(EventArgs e){
        base.OnClientSizeChanged(e);
        if(Lounge==null||IsDisposed||Disposing||Trying)return;
        FitStudioSurface();
        if(IsPreferences)Invalidate();
    }
    void OpenOptions(bool first){
        if(Lounge==null)return;
        FitStudioSurface();
        PreferencePage(first?PrefHome:settingsTab);
        stageReset=true;lastTick=watch.Elapsed.TotalSeconds;
        homeShowing=false;Lounge.Park();
        stageTimer.Start();Invalidate();Focus();Update();
    }
    internal void HomeOption(string key){
        if(key=="settings")OpenOptions(true);
        else Dispatch(key,0);
    }
    // Advanced preferences apply immediately. Only the older, explicit
    // outfit/role editor can have a second pending partner selection.
    bool showAlbumAfterReturn;
    internal void ResumeHome(bool album){ReturnFromOptions(album,false);}
    void ReturnFromOptions(bool album,bool confirm){
        if(Lounge==null||!Visible)return;
        if(!homeShowing){
            if(Trying)EndTry();
            LeaveTalk();
            places=false;pinAt=0;
            zones.Clear();focus=-1;Cursor=Cursors.Default;
            homeShowing=true;stageTimer.Stop();
            Lounge.Unpark();
            if(HasPendingEdit){
                showAlbumAfterReturn=album;
                Lounge.ConfirmOptions(confirm);
                return;
            }
        }
        Lounge.BringToFront();Lounge.Focus();
        if(album)Lounge.ShowCollection();
    }
    internal void ResolveOptions(bool commit,bool proceed){
        if(Lounge==null||!homeShowing)return;
        if(!proceed){OpenOptions(false);return;}
        if(commit){OpenOptions(false);ApplyOptions();return;}
        BeginDraft(current);stageTimer.Stop();
        if(showAlbumAfterReturn)Lounge.ShowCollection();
    }
    bool ReturnToDraft(){
        if(Lounge==null||homeShowing||!Lounge.HasStudioEdit&&!HasPendingEdit)return false;
        ResumeHome(false);return true;
    }
    protected override void OnActivated(EventArgs e){
        base.OnActivated(e);
        if(homeShowing&&Lounge!=null)Lounge.StudioFocus(true);
    }
    protected override void OnDeactivate(EventArgs e){
        base.OnDeactivate(e);
        if(homeShowing&&Lounge!=null)Lounge.StudioFocus(false);
    }
}
#endif
