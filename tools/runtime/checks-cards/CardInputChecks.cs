#if PAW_CARD_LAB
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Pocket;

// Dispatch directly to the production form using a simulated clock and the
// hit map from its last paint. No SendKeys, capture, host or real profile.
internal static class CardInputChecks
{
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length!=1||String.IsNullOrWhiteSpace(args[0])||args[0].StartsWith("--"))
                throw new ArgumentException("CardInputChecks <isolated-directory>");
            var clock=Stopwatch.StartNew();
            string root=Directory.CreateDirectory(Path.Combine(Path.GetFullPath(args[0]),
                "input-"+Guid.NewGuid().ToString("N"))).FullName;
            Console.WriteLine(root);
            Application.EnableVisualStyles();MediaStore.VerifyAll();
            PawCatalog.Publish(new CompanionLibrary(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Companions")).Scan());
            Outfits.Load(root);
            CardRoom.InputRun(root);
            Console.WriteLine("PASS input checks in {0:F2}s",clock.Elapsed.TotalSeconds);
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}

internal sealed partial class CardRoom
{
    static void InputCheck(bool ok,string reason){
        if(!ok)throw new InvalidOperationException(reason);
    }
    static void InputCase(string root,string name,Action<CardRoom> run,bool reduced=false,int volume=1){
        string dir=Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        var data=new CardBook(dir,new Random(555));
        using(var room=new CardRoom(data,reduced,volume,0,new CardCloset(dir))){
            room.HandleCreated+=delegate{throw new InvalidOperationException("Unexpected real window");};
            room.play=delegate(CardCue cue){};
            room.PrepareChoice=delegate(PetCard card){throw new InvalidOperationException("Unexpected desktop action");};
            run(room);
            InputCheck(!room.Visible&&!room.IsHandleCreated,"visible host");
        }
        Console.WriteLine("PASS "+(name=="resume"&&data.Mask==3?"close-mid-turn":name));
    }
    void InputPaint(){
        using(var image=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(image))
        using(var e=new PaintEventArgs(g,ClientRectangle))OnPaint(e);
    }
    Point InputHit(string op){
        InputPaint();
        for(int i=hits.Count-1;i>=0;i--){
            if(hits[i].Value!=op)continue;
            var area=hits[i].Key;
            int x=(int)((area.Left+area.Width/2)*ScaleUi),y=(int)((area.Top+area.Height/2)*ScaleUi);
            if(Hit(x/ScaleUi,y/ScaleUi)==op)return new Point(x,y);
        }
        throw new InvalidOperationException("Unreachable control "+op+" on page "+tab+" mask "+book.Mask);
    }
    static MouseEventArgs InputMouse(Point pt){
        return new MouseEventArgs(MouseButtons.Left,1,pt.X,pt.Y,0);
    }
    void InputClick(string op){
        var e=InputMouse(InputHit(op));
        OnMouseDown(e);OnMouseUp(e);
    }
    const Keys InputNextTab=Keys.Control|Keys.Tab;
    const Keys InputPreviousTab=Keys.Control|Keys.Shift|Keys.Tab;
    bool InputDispatch(Keys key,bool repeat){
        int code=(int)(key&Keys.KeyCode);
        int scan=code>=49&&code<=53?code-47:code>=97&&code<=101?new[]{0x4f,0x50,0x51,0x4b,0x4c}[code-97]:
            key==Keys.Space?0x39:key==Keys.Enter?0x1c:key==Keys.Left?0x14b:key==Keys.Right?0x14d:
            key==Keys.Escape?1:code==(int)Keys.S?0x1f:0x0f;
        // WM_KEYDOWN bit 30 identifies typematic messages, even when the
        // low-word repeat count is one (the usual case on an idle UI).
        int data=1|(scan<<16)|(repeat?1<<30:0);
        var message=Message.Create(IntPtr.Zero,0x0100,(IntPtr)code,(IntPtr)data);
        return ProcessCmdKey(ref message,key);
    }
    void InputDown(Keys key,bool repeat){
        InputCheck(InputDispatch(key,repeat),"unhandled "+key+(repeat?" repeat":""));
    }
    void InputKey(Keys key){
        InputDown(key,false);OnKeyUp(new KeyEventArgs(key));
    }
    void InputHold(Keys key,int frames){
        double start=now;
        InputDown(key,false);
        for(int i=1;i<=frames;i++){
            Advance(start+i/60.0);
            if(i>=30&&i%3==0)InputDown(key,true);
        }
        OnKeyUp(new KeyEventArgs(key));
    }
    void InputEditor(TextBox editor){
        // A hidden parent forces Visible=false on every child. Detach the
        // real text box briefly so the editing guard can run without a host.
        int before=tab;var detail=selected;
        Controls.Remove(editor);
        try{
            editor.Visible=true;
            InputCheck(editor.Visible&&!editor.IsHandleCreated,"headless editor");
            InputDispatch(InputNextTab,false);
            InputCheck(tab==before&&selected==detail,"tab shortcut interrupted editor");
            InputCheck(!InputDispatch(Keys.D2,true),"normal digit repeat swallowed");
        }finally{
            editor.Visible=false;Controls.Add(editor);
        }
    }
    void InputRepeated(Keys key){
        Advance(4);
        InputHold(key,360);
        InputCheck(tab==Pack&&book.Pending&&book.Shown==0&&book.Cards.Count==5&&queuedTurn==null,
            key+" held to open also turned or filed cards, count "+book.Cards.Count);
        InputHold(key,90);
        InputCheck(book.Mask==1&&selected==null&&queuedTurn==null,key+" held to flip more than once");
        for(int i=1;i<5;i++){
            InputKey(key);Advance(now+1.4);
            InputCheck(book.Shown==i+1,"fresh key after release");
        }
        InputHold(key,120);
        InputCheck(tab==Album&&!book.Pending&&book.Cards.Count==5,key+" repeated across collection");
    }
    void InputDigits(Keys first){
        Advance(4);InputKey(Keys.Space);Advance(5.2);
        for(int i=0;i<5;i++){
            var digit=(Keys)((int)first+i);
            InputHold(digit,90);
            InputCheck(book.Mask==(1<<(i+1))-1&&selected==null&&queuedTurn==null,digit+" repeat opened detail");
        }
        InputKey(Keys.D2);InputCheck(selected==book.Current(1),"fresh digit after release");
        InputKey(Keys.Right);InputCheck(back,"view reverse");
        InputKey(Keys.Left);InputCheck(!back,"view front");
        InputDispatch(InputNextTab,false);
        InputCheck(selected==book.Current(1)&&tab==Pack,"switched tabs from detail");
        InputHold(Keys.Escape,90);
        InputCheck(!IsDisposed&&selected==null&&tab==Pack,"held escape closed more than detail");
        InputKey(Keys.D1);InputCheck(selected==book.Current(0),"open partner detail");
        InputEditor(input);
    }
    void InputIntro(string op){
        Advance(.74);
        InputCheck(Delivering,"welcome delivery not active");
        InputClick(op);
        if(op=="studio")InputCheck(IsDisposed,"studio click swallowed");
        else if(op=="sound"){
            InputCheck(book.Silent&&new CardBook(book.Folder,new Random(9)).Silent,"mute click swallowed");
            InputClick("sound");InputCheck(!book.Silent,"unmute");
        }else InputCheck(tab==Guide,"guide click swallowed");
    }
    void InputSoundBlocked(string reason){
        InputCheck(!Audible,"muted but still audible: "+reason);
        bool saved=book.Silent;
        InputClick("sound");
        InputCheck(notice.Contains(reason)&&saved==book.Silent,"blocked switch: "+reason);
        string expected=notice;
        notice="";
        InputClick("listen");
        InputCheck(notice==expected,"reply hint differs: "+reason);
    }
    void InputHostSound(){
        int calls=0;
        play=delegate{calls++;};
        Advance(4);
        InputCheck(book.Tear(0),"host sound starter");
        for(int i=0;i<5;i++)book.Flip(i);
        book.Collect();StartPage(Album);Inspect(book.Cards[0]);Advance(now+1);
        InputCheck(selected.IsMount,"no voice target");
        if(level==0){
            InputSoundBlocked("伙伴音量");
            TurnSound();InputCheck(calls==0&&!book.Silent,"group override");
            return;
        }
        TurnSound();InputCheck(calls==1,"missing initial turn");
        fanSound=revealSound=true;
        SetHostSound(false,true);
        InputCheck(!fanSound&&!revealSound,"queued sound survived mute");
        InputSoundBlocked("恢复声音");TurnSound();
        SetHostSound(true,true);
        InputSoundBlocked("继续");TurnSound();
        SetHostSound(true,false);
        InputSoundBlocked("继续");TurnSound();
        InputCheck(calls==1,"tray mute or pause leaked a turn");
        SetHostSound(false,false);
        InputCheck(Audible&&notice=="","stale tray mute");
        TurnSound();InputCheck(calls==2,"resume did not restore sound");
        InputClick("sound");InputCheck(book.Silent&&!Audible,"album mute");
        SetHostSound(false,true);InputSoundBlocked("恢复声音");
        SetHostSound(false,false);
        InputCheck(!Audible&&new CardBook(book.Folder,new Random(8)).Silent,"host changed album preference");
        InputClick("listen");InputCheck(notice.Contains("卡册已静音"),"album mute hint");
        InputClick("sound");InputCheck(Audible&&notice==""&&calls==3,"album switch did not recover");
    }
    void InputTear(){
        ClientSize=new Size(W*3/2,H*3/2);
        Advance(.74);InputPaint();
        var skip=InputMouse(new Point(785,520));
        OnMouseDown(skip);OnMouseUp(skip);
        InputCheck(!Delivering&&!book.Pending,"skip delivery");
        for(int k=0;k<4;k++){
            var pt=InputHit("seal");
            OnMouseDown(InputMouse(pt));
            InputCheck(dragging,"grip");
            pt.X+=(int)((k==0?60:128)*ScaleUi);
            var e=InputMouse(pt);OnMouseMove(e);
            InputCheck((tear>=.5f)==(k!=0),"scaled tear distance");
            if(k==1){
                InputKey(Keys.Space);InputKey(Keys.Enter);InputKey(Keys.Left);InputKey(Keys.Right);
                InputKey(InputNextTab);InputKey(InputPreviousTab);
                InputCheck(dragging&&!book.Pending&&series==0&&tab==Pack,"drag shortcuts");
                InputKey(Keys.Escape);
            }
            if(k==2){
                // Only mark the host live *after* down, so no Win32
                // capture is requested. Deactivation must cancel the tear.
                liveWindow=true;
                try{OnDeactivate(EventArgs.Empty);}finally{liveWindow=false;}
                OnActivated(EventArgs.Empty);watch.Start();
            }
            OnMouseUp(e);
            InputCheck(!dragging&&tear==0&&book.Cards.Count==(k==3?5:0),"tear step "+k);
        }
    }
    void InputTabs(){
        Advance(4);
        for(int i=0;i<4;i++){
            InputHold(InputNextTab,60);InputCheck(tab==(i+1)%4,"next tab");
        }
        for(int i=0;i<4;i++){
            InputHold(InputPreviousTab,60);InputCheck(tab==(7-i)%4,"previous tab");
        }
        InputDown(Keys.Right,false);InputDown(Keys.Right,true);OnKeyUp(new KeyEventArgs(Keys.Right));
        InputCheck(series==2,"pack arrows stopped repeating");
        InputKey(Keys.Left);InputCheck(series==1,"pack left");
        InputClick("tab2");InputKey(Keys.Right);
        InputCheck(tab==Guide&&page==1,"gallery right");
        InputCheck(searchInput==null,"hidden search box allocated before first use");
        InputKey(Keys.Control|Keys.F);
        InputCheck(searchInput!=null,"search shortcut did not create editor");
        InputEditor(searchInput);
        OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,520,320,120));
        InputCheck(page==0,"gallery wheel");
        InputClick("tab3");InputCheck(tab==Dress,"dress tab");
        InputDown(Keys.Control|Keys.S,false);
        InputCheck(proof!=null,"wardrobe photo shortcut");
        // Even a faulty repeated shortcut must never show a save dialog.
        // A routed save command would still update the command timestamp.
        double prior=lastTime;var original=proof;
        Advance(now+.6);choosingFile=true;
        try{
            InputDown(Keys.Control|Keys.S,true);
            InputCheck(lastTime==prior&&proof==original,"repeat requested a file");
        }finally{choosingFile=false;}
        OnKeyUp(new KeyEventArgs(Keys.Control|Keys.S));
        InputDispatch(InputPreviousTab,false);
        InputCheck(tab==Dress&&proof==original,"switched tabs from photo");
        InputHold(Keys.Escape,60);InputCheck(proof==null&&tab==Dress,"escaped through photo");
        InputClick("tab1");InputCheck(tab==Album,"collection tab");
        InputClick("tab0");InputCheck(tab==Pack,"pack tab");
    }
    void InputPending(){
        Advance(4);InputClick("open");Advance(now+.42);
        InputClick("all");InputCheck(queuedTurn=="all","all not queued on fan");
        for(int i=0;i<240&&book.Shown<2;i++)Advance(now+.016);
        InputCheck(automatic&&book.Mask==3&&flip==1,"early auto turn");
        InputClick("studio");
        InputCheck(IsDisposed,"studio did not close pending pack");
    }
    void InputResume(){
        Advance(4);
        InputCheck(book.Pending&&book.Mask==3&&book.Cards.Count==5&&book.Seen==2&&!automatic,"resume two cards");
        InputClick("all");
        for(int i=0;i<400&&(!book.Complete||flip>=0);i++)Advance(now+.016);
        InputCheck(book.Complete&&flip<0&&!automatic,"finish auto");
        Advance(now+1);
        InputClick("flip1");InputCheck(selected==book.Current(1)&&selected.IsItem,"inspect item");
        InputClick("try");
        InputCheck(tab==Dress&&Ready&&Rewards.Wearing(draft,Slot)==book.Current(1).Style,"try earned item");
        InputKey(Keys.Escape);InputClick("resumeFit");
        InputCheck(tab==Dress&&Ready&&!book.Pending&&book.Seen==5,"collect and continue outfit");
    }
    void InputTrial(){
        Advance(4);InputClick("tab3");InputPaint();
        InputCheck(choices.Count>0,"missing fitting options");
        var item=choices[0];
        InputClick("wear"+item.Style);InputCheck(!Ready,"trial adopted");
        InputClick("outfitWish");InputCheck(book.Wish==item,"outfit wish");
        InputClick("keep");InputClick("myLooks");InputClick("needList");
        InputCheck(checkingLook&&needed.Contains(item),"stored recipe needs");
        InputClick("gotoPack");
        InputCheck(tab==Pack&&book.Wish==item&&book.Cards.Count==0,"return to market");
        var loaded=new CardBook(book.Folder,new Random(6));
        InputCheck(loaded.Wish!=null&&loaded.Wish.Plate==item.Plate,"lost wish");
    }
    int InputGlyph(string text){
        using(var tile=new Bitmap(112,80,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(tile)){
                Label(g,text,R(24,8,64,64),36,Color.Black,true);
                Label(g,"露露🐾和团子🍑回家",R(5,66,102,12),17,Color.Black,true);
            }
            int hash=0,inked=0;
            for(int x=0;x<tile.Width;x++)for(int y=0;y<62;y++){
                int alpha=tile.GetPixel(x,y).A;
                if(alpha!=0){InputCheck(x>21&&x<91,"nickname alignment");inked++;}
                hash=unchecked(hash*31+alpha);
            }
            InputCheck(inked>24,"blank nickname");
            return hash;
        }
    }
    void InputNames(){
        InputCheck(!CardCaption.HasIcons("团子和小猫")&&CardCaption.HasIcons("小猫🐾"),"icon selection");
        InputCheck(CardCaption.Compact("一二三四五六七八九🍑尾")=="一二三四五六七八九…","split pair");
        InputCheck(CardCaption.Compact("一二三四五六七八九❤️尾")=="一二三四五六七八九…","split variation");
        InputCheck(InputGlyph("🍑")!=InputGlyph("🐾"),"emoji reduced to same missing-glyph box");
        const string name="小桃🍑和猫🐾";
        InputCheck(book.Tear(0),"name pack");
        for(int i=0;i<5;i++)book.Flip(i);
        book.Collect();
        book.Edit(book.Cards[0],true,name);
        StartPage(Album);Search("🍑");
        InputCheck(items.Count==1&&items[0].Name==name,"nickname search");
        Inspect(items[0]);InputPaint();
        OpenProof();
        InputCheck(proof!=null&&PhotoName().Contains(name),"photo nickname");
        CloseProof();
        var again=new CardBook(book.Folder,new Random(32));
        InputCheck(again.Cards[0].Pinned&&again.Cards[0].Nick==name,"nickname reload");
    }
    internal static void InputRun(string root){
        InputCase(root,"tray-sound",r=>r.InputHostSound(),false,35);
        InputCase(root,"silent-group",r=>r.InputHostSound(),false,0);
        InputCase(root,"mixed-nickname",r=>r.InputNames());
        foreach(string op in new[]{"tab2","sound","studio"})
            InputCase(root,"intro-"+op,r=>r.InputIntro(op));
        InputCase(root,"tear",r=>r.InputTear());
        foreach(bool reduced in new[]{false,true})foreach(Keys key in new[]{Keys.Space,Keys.Enter})
            InputCase(root,(reduced?"reduced-":"normal-")+key,r=>r.InputRepeated(key),reduced);
        InputCase(root,"digits",r=>r.InputDigits(Keys.D1));
        InputCase(root,"numpad",r=>r.InputDigits(Keys.NumPad1));
        InputCase(root,"tabs",r=>r.InputTabs());
        InputCase(root,"trial",r=>r.InputTrial());
        InputCase(root,"resume",r=>r.InputPending());
        InputCase(root,"resume",r=>r.InputResume());
    }
}
#endif
