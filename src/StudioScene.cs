#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using Pocket;

internal sealed partial class Cat
{
    internal RectangleF ModelBounds {
        get{return RectangleF.FromLTRB(xMin/(float)samples-X0,yMin/(float)samples-Y0,
            (xMax+1)/(float)samples-X0,(yMax+1)/(float)samples-Y0);}
    }
    // The miniature portraits share this renderer. Snapshot the visible parts
    // after the main pose, before any other model can overwrite the z-buffer.
    internal void StudioMask(ref byte[] mask,ref int density){
        density=samples;
        if(mask==null||mask.Length!=parts.Length)mask=new byte[parts.Length];
        Buffer.BlockCopy(parts,0,mask,0,parts.Length);
    }
    internal static int StudioHit(byte[] data,int density,float dx,float dy){
        if(data==null||density<1)return 0;
        int x=(int)((dx+X0)*density),y=(int)((dy+Y0)*density);
        if((uint)x>=Width*density||(uint)y>=Height*density)return 0;
        int id=data[y*Width*density+x];
        if(id>=HBase&&id<=HGlow||id>=HatCloth&&id<=HatLight||id==HatDark)return 1;
        return id>=NBase&&id<=NGlow||id>=Cloth&&id<=Charm||id==NeckDark?2:0;
    }
}

internal sealed partial class CardRoom
{
    static readonly Color night=C(0x272635),warm=C(0x7f7060),sienna=C(0x964019),sunny=C(0xee5421);
    static readonly Color[] edgeInk={C(0x336589),C(0x7047a1),C(0x94560c),C(0xa73924),C(0x815379),C(0x795d94)};
    static readonly int[] cardPaper={0xe6f3fe,0xf2e7ff,0xffedb5,0xffe0d9,0xd7f0ff,0xffefd4};
    static readonly int[] cardEdge={0x7cafce,0xb08ae4,0xf0a63c,0xe4836b,0xf4c5d8,0xac98ef};
    readonly Dictionary<string,Bitmap> homeThumbs=new Dictionary<string,Bitmap>();
    readonly LinkedList<string> recentlyPainted=new LinkedList<string>();
    // One short-lived sheet of immutable stage art. No drafts, masks,
    // album state or portrait caches cross a Studio session boundary.
    internal sealed class RoomArt : IDisposable {
        internal Bitmap Wall,Platform,Logo;
        internal bool Wrapper;
        internal Bitmap[] Dock;
#if PAW_NATIVE_STUDIO
        // Decode before allocating the actor, gallery and back buffers. The
        // same GDI+ path is used on a size miss or a monitor change.
        internal RoomArt(Size size){
            try{
                Wall=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(Wall))DrawAfternoon(g,Wall);
                LoadStage();
            }catch{Dispose();throw;}
        }
#endif
        internal RoomArt(){
            try{LoadStage();}catch{Dispose();throw;}
        }
        void LoadStage(){
            Logo=StudioImage("pawcursor-horizontal.png");
            Platform=StudioImage("Studio.Plinth.png");
            Dock=new Bitmap[3];
            Dock[0]=StudioImage("Studio.Choose.png");
            Dock[1]=StudioImage("Studio.Wear.png");
            Dock[2]=StudioImage("Studio.Book.png");
        }
        public void Dispose(){
            if(Platform!=null)Platform.Dispose();
            if(Logo!=null)Logo.Dispose();
            if(Wall!=null)Wall.Dispose();
            if(Dock!=null)foreach(var img in Dock)if(img!=null)img.Dispose();
        }
    }
    RoomArt roomArt;
    RoomArt StageArt {get{return roomArt??(roomArt=new RoomArt());}}
    Bitmap platform {get{return StageArt.Platform;}}
    Bitmap homeLogo {get{return StageArt.Logo;}}
    Bitmap[] dockArt {get{return StageArt.Dock;}}
    Bitmap wall {get{return StageArt.Wall;}set{StageArt.Wall=value;}}
    byte[] wearMask;
    int maskDpi;
    float studioScale;
    string framedActor;
    int framedMode;
    float ceilingScale=1,actorSize=1;
    RectangleF actorTarget;
    float stageX,stageFeet,pixelUnit;
    float Fold {get{return slide*slide*(3-2*slide);}}
    float NameY {get{return 528-180*Fold+101*SideFold;}}
    const float ItemStride=126;
    static Bitmap StudioImage(string name){
        using(var data=typeof(CardRoom).Assembly.GetManifestResourceStream(name)){
            if(data==null)throw new InvalidDataException("缺少 Studio 资源 "+name);
            using(var source=Image.FromStream(data)){
                var b=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(source,0,0);
                return b;
            }
        }
    }
    void ClearStudioThumbs(){
        if(shelfImage!=null){shelfImage.Dispose();shelfImage=null;}
        shelfZones.Clear();
        foreach(var v in homeThumbs.Values)v.Dispose();
        homeThumbs.Clear();recentlyPainted.Clear();
    }
    void ReleaseStudioArt(){
        ClearStudioThumbs();wearMask=null;
        if(roomArt==null)return;
#if PAW_ANIMALS && !PAW_PORTABLE
        // Keep at most one normal background up to 2160x1440 through a
        // quick tray toggle. The host's 1.2 s gallery timer owns expiry.
        if(parentStudio!=null&&!roomArt.Wrapper&&
            (wall==null||(long)wall.Width*wall.Height<=2160L*1440)&&
            parentStudio.KeepWarmArtwork(roomArt)){
            roomArt=null;return;
        }
#endif
        roomArt.Dispose();roomArt=null;
    }
    // Only one full-window background lives in memory, including while a
    // packet is being opened. Repaint a gradient once, not on every glint.
    static void DrawAfternoon(Graphics target,Bitmap surface){
        using(var data=typeof(CardRoom).Assembly.GetManifestResourceStream("Studio.Afternoon.jpg"))
        using(var image=Image.FromStream(data)){
            target.InterpolationMode=InterpolationMode.HighQualityBicubic;
            target.PixelOffsetMode=PixelOffsetMode.HighQuality;
            target.DrawImage(image,0,0,surface.Width,surface.Height);
        }
    }
    void Afternoon(Graphics g){
        bool wrap=modal!=0;
        if(wall==null||wall.Size!=ClientSize||roomArt.Wrapper!=wrap){
            if(wall!=null)wall.Dispose();
            roomArt.Wrapper=wrap;
            wall=new Bitmap(Math.Max(1,ClientSize.Width),Math.Max(1,ClientSize.Height),PixelFormat.Format32bppPArgb);
            using(var b=Graphics.FromImage(wall)){
                if(wrap){
                    float u=ScaleUi;
                    b.ScaleTransform(u,u);
                    b.Clear(C(0xf4e9d8));
                    using(var path=new GraphicsPath()){
                        path.AddEllipse(-202,-351,1484,1410);
                        using(var gradient=new PathGradientBrush(path)){
                            gradient.CenterColor=C(0xfffdf7);
                            gradient.SurroundColors=new[]{C(0xf5e7d0)};
                            b.FillRectangle(gradient,-1,-1,W+3,H+3);
                        }
                    }
                }else DrawAfternoon(b,wall);
            }
        }
        var state=g.Save();
        g.CompositingMode=CompositingMode.SourceCopy;
        g.InterpolationMode=InterpolationMode.NearestNeighbor;
        g.DrawImageUnscaled(wall,0,0);
        g.Restore(state);
    }
    Bitmap CachedArt(string key){
        Bitmap b;
        if(!homeThumbs.TryGetValue(key,out b))return null;
        if(recentlyPainted.Last.Value!=key){
            recentlyPainted.Remove(key);recentlyPainted.AddLast(key);
        }
        return b;
    }
    void RememberArt(string key,Bitmap b){
        if(homeThumbs.Count>=34){
            string drop=recentlyPainted.First.Value;recentlyPainted.RemoveFirst();
            homeThumbs[drop].Dispose();homeThumbs.Remove(drop);
        }
        homeThumbs[key]=b;recentlyPainted.AddLast(key);
    }
    void TileArt(Graphics g,PetCard c,RectangleF r){
        string key=c.Plate+"|"+c.Number+"|"+c.Outfit;
        var b=CachedArt(key);
        if(b==null){
            int side=210;
            b=new Bitmap(side,side,PixelFormat.Format32bppPArgb);
            using(var ctx=Graphics.FromImage(b)){
                PenKit.Quality(ctx);
                if(c.Kind==RewardKind.Head||c.Kind==RewardKind.Neck)
                    CardWear.Preview(ctx,R(5,5,side-10,side-10),c.Kind==RewardKind.Head,c.Style,0,true,true);
                else Subject(ctx,c,R(1,1,side-2,side-2),false);
            }
            RememberArt(key,b);
        }
        g.DrawImage(b,r);
    }
    int StudioPart(float x,float y){
        if(pixelUnit<=0||maskDpi==0)return 0;
        return Cat.StudioHit(wearMask,maskDpi,(x-stageX)/pixelUnit,(y-stageFeet)/pixelUnit);
    }
    double TouchEase {
        get{
            double t=now-touchAt;
            if(reduce||t<0||t>=1.08)return 0;
            return EaseOut(t/.29)*(1-EaseOut((t-.54)/.54));
        }
    }
    // Keep the body anchored while it turns. Reserve room for a long ear,
    // crown or wing using this pose's real projected geometry. A changing
    // silhouette can only tighten the fit, never pump in and out at idle.
    float StageScale(StudioSession.Fit fit,float unit,RectangleF box,bool action){
        int mode=Browsing?1:drawer;
        if(fit.Key!=framedActor||mode!=framedMode){
            framedActor=fit.Key;framedMode=mode;
            actorSize=Math.Max(1,Math.Min(1.34f,1+(84-box.Height)*.011f));
            ceilingScale=1;
        }
        if(!action)unit*=actorSize;
        float baseUnit=450f/146*(1-.242f*Fold);
        float top=24+28*(1-Fold)+76*SideFold;
        float right=hasGift&&Fold<.52f?676:785;
        right+=(390-right)*SideFold;
        float left=284-252*SideFold;
        float bound=Math.Min((stageFeet-top)/Math.Max(1,-box.Top),(NameY-32-stageFeet)/Math.Max(1,box.Bottom));
        bound=Math.Min(bound,(stageX-left)/Math.Max(1,-box.Left));
        bound=Math.Min(bound,(right-stageX)/Math.Max(1,box.Right));
        if(!action&&slide==(drawer==0?0:1)&&sideSlide==(Browsing?1:0)&&
            pressed!="model"&&Math.Abs(viewYaw-turnTarget)<.03&&TouchEase==0){
            float cap=bound/(baseUnit*actorSize);
            if(cap<ceilingScale-.04)ceilingScale=Math.Max(.36f,cap);
        }
        if(!action)unit=Math.Min(unit,ceilingScale*baseUnit*actorSize*Math.Max(1,Zoom*.01f));
        return Math.Max(.2f,Math.Min(bound,unit));
    }
    static void PlinthShadow(Graphics g,float x,float y,float u){
        var pad=R(x-102*u,y-13*u,204*u,56*u);
        using(var shadow=new GraphicsPath()){
            shadow.AddEllipse(pad);
            using(var fog=new PathGradientBrush(shadow)){
                fog.CenterColor=A(C(0x603117),89);fog.SurroundColors=new[]{A(C(0x784224),0)};
                g.FillEllipse(fog,pad);
            }
        }
    }
    // A settings portrait shares the model, outfit, pose and lighting.
    // Only the home canvas owns drag targets and the wearable hit mask.
    void PetOnStage(Graphics g,StudioSession.Fit outfit,float unit,double? portraitClock=null,double petting=0){
        var pet=outfit.Who;
        var look=outfit.Look;
        bool side=portraitClock.HasValue;
        double t=reduce?.54:(portraitClock??now),rub=side?petting:TouchEase,age=now-focusAt;
        float cx=side?0:stageX,foot=side?0:stageFeet;
        if(!side){
            maskDpi=0;pixelUnit=0;
            actorTarget=R(cx-unit*51,foot-unit*101,102*unit,unit*111);
        }
        if(session.ShowingPair&&ghost==null){
            float u=unit*.63f;
            Figure(g,Shelf.Classic,R(cx-1*u,foot-96*u,106*u,106*u));
            var cat=Moves.Sit(t,false);cat.yaw=.4;
            if(rub>0)cat=Posture.Mix(cat,Moves.Pet(t,.68,true),rub);
            cat.hearts=0;
            var frame=g.Save();g.TranslateTransform(cx-u*42,foot);g.ScaleTransform(u,u);
            renderer.Preview=PetLook.Original(6);renderer.CardState="sit";renderer.CardReduced=reduce;renderer.CardSeconds=-1;
            renderer.Draw(g,6,cat,t);g.Restore(frame);return;
        }
        if(pet.IsFigure){
            float height=unit*94;
            float bob=(float)(reduce?0:Math.Sin(t*2.7)*1.6-16*rub);
            var frame=g.Save();
            Oval(g,A(C(0x7a512e),36),cx,foot,height*.36f,height*.039f);
            g.TranslateTransform(cx,foot-height*.47f+bob);
            g.RotateTransform((float)(Math.Sin(viewYaw+.41)*13+rub*5));
            Figure(g,pet.Style,R(-height*.5f,-height*.5f,height,height));
            g.Restore(frame);return;
        }
        bool fromFit=!side&&ghost==null&&pressed!="model";
        bool track=fromFit&&focused==RewardKind.Trail&&look.CardTrail!=0&&age<5.3;
        if(track){
            float h=Math.Min(unit*131,480-185*SideFold);
            float w=Math.Min(h*1.56f,720-348*SideFold);
            CardTrailPreview.Walk(g,R(cx-w*.5f,foot-.84f*h,w,h),renderer,pet.Id,look,age,reduce);
            return;
        }
        double playTime=-1;
        bool trick=fromFit&&focused==RewardKind.Trick&&look.CardTrick!=0;
        bool aura=fromFit&&focused==RewardKind.Aura&&look.CardAura!=0;
        string state=aura?CardFlairs.State(look.CardAura):"sit";
        var p=Moves.Sit(t,false);
        if(aura){
            p=CardFlairs.PreviewPose(look.CardAura,pet.Id,age,reduce,look.Myth==0&&look.Buddy==0);
        }else{
            p.look.x=.27+.06*Math.Sin(t*1.5707963);
            p.look.y-=.12;p.look.z*=.69;
            p.gazeX=reduce||side?0:eyeShiftX;p.gazeY=reduce||side?0:eyeShiftY;
            p.smile=.27;p.open=reduce?1:Math.Min(1,Math.Abs((t+.83)%4.89-3.83)*12);
            if(rub>0){
                var pp=Moves.Pet(t,.76,true);
                pp.look.x=.23;pp.look.y-=.08;pp.head.x*=.85;pp.hearts=0;
                p=Posture.Mix(p,pp,rub);
            }
            var spec=AnimalBook.Get(pet.Id);
            if(spec!=null)AnimalMotion.Expression(spec,ref p,"sit",t);
            if(look.Mark!=0)CardManner.Idle(ref p,look.Mark,t);
        }
        p.yaw+=state=="run"&&aura?1.04:viewYaw;
        if(trick){
            double len=CardGestures.Duration(look.CardTrick);
            double moment=look.CardTrick<photoMoments.Length?photoMoments[look.CardTrick]:.49;
            if(reduce||age<len){playTime=reduce?moment*len:age;CardGestures.Pose(look.CardTrick,pet.Id,ref p,playTime);}
            else trick=false;
        }
        if(aura||trick)unit*=.83f;
        renderer.CardReduced=reduce;renderer.CardState=state;renderer.CardSeconds=playTime;renderer.Preview=look;
        renderer.SolveFrame(pet.Id,p,t);
        var bounds=renderer.ModelBounds;
        if(side){
            float boost=framedActor==outfit.Key?actorSize:1;
            float cap=Math.Min(220/Math.Max(1,-bounds.Top),48/Math.Max(1,bounds.Bottom));
            cap=Math.Min(cap,163/Math.Max(1,Math.Max(-bounds.Left,bounds.Right)));
            unit=Math.Min(unit*boost,cap);
        }else{
            unit=StageScale(outfit,unit,bounds,aura||trick);
            studioScale=unit;
            actorTarget=R(cx+bounds.Left*unit-12,foot+bounds.Top*unit-10,bounds.Width*unit+24,bounds.Height*unit+22);
        }
        var gs=g.Save();g.TranslateTransform(cx,foot);g.ScaleTransform(unit,unit);
        renderer.PaintFrame(g);
        if(!side&&(Rewards.Wearing(look,RewardKind.Head)>0||Rewards.Wearing(look,RewardKind.Neck)>0)){
            renderer.StudioMask(ref wearMask,ref maskDpi);pixelUnit=unit;
        }
        renderer.CardState="sit";renderer.CardSeconds=-1;
        g.Restore(gs);
    }
    void Scene(Graphics g){
        float u=1-.242f*Fold;
        bool gift=hasGift;
        stageFeet=420-150*Fold+84*SideFold;
        stageX=CenterHome-(gift?31:0)*(1-Fold);
        float wood=u-.046f*SideFold;
        g.DrawImage(platform,R(CenterHome-280*wood,stageFeet-70*wood,560*wood,185*wood));
        for(int i=0;i<7;i++){
            double t=reduce?0:now;
            float x=(float)(242+(i*163)%596+5*Math.Sin(t*.3+i));
            float y=(float)(95+(i*79)%241+7*Math.Sin(t*.42+2*i));
            Oval(g,A(Color.White,(int)(155+60*Math.Sin(t+i*.9))),x,y,1.6f,1.6f);
        }
        float zoom=Zoom*.01f;
        float bounce=reduce?0:(float)(.025*Math.Sin(Sat((now-putOnAt)/.35)*Math.PI));
        var fitting=ghost??session.Active;
        float unit=450f/146*u*zoom*(1+bounce);
        var model=fitting.Who;
        var fitLook=fitting.Look;
        if(!model.IsFigure&&fitLook.Buddy<=100&&focused!=RewardKind.Trail){
            PlinthShadow(g,stageX,stageFeet,u);
        }
        PetOnStage(g,fitting,unit);
        Zone(actorTarget,"model");
        if(gift&&Fold<.75){
            float q=1-Sat(Fold/.75),x=730,y=389-(float)(reduce?0:2*Math.Sin(now*2.55));
            bool hot=over=="gift";
            Oval(g,A(C(0x815020),29),x-3,y+54,53*q,8*q);
            Packet(g,ChosenPack,x,y-(hot?5:0),q*(hot?.292f:.271f),hot?4:8,false,0);
            Spark(g,x+31,y-57,7*q,C(0xf4ab45));Spark(g,x-44,y-15,4*q,Color.White);
            if(drawer==0){Zone(R(x-56,y-71,112,140),"gift");
                if(hot)FloatTag(g,InProgress?"接着翻卡":DailyMode&&book.Banked>1?"待拆 "+book.Banked+" 包":"拆开看看",x,y-91);}
        }
        if(!reduce&&now-touchAt<.92){
            for(int i=0;i<5;i++){
                float age=Sat((now-touchAt-i*.04)/.72);
                if(age<=0||age>=1)continue;
                float k=EaseOut(age);
                float ax=patX+(i-2)*(15+16*k),ay=patY-13-(i%3+2)*15*k;
                float size=(float)Math.Sin(age*Math.PI)*(4+(i%3)*1.4f);
                Spark(g,ax,ay,size+1.4f,A(Color.White,(int)(218*(1-age))));
                Spark(g,ax,ay,size,A(i%2==0?C(0xffac34):C(0xed8642),(int)(245*(1-age))));
            }
        }
        CaptionHome(g);
    }
    string StudioHelp(){
        if(heldTile!=null&&moved)return InDropArea?ghost==null?"松手查看适用伙伴":"松手试穿，拖开取消":"拖到伙伴身上试一试";
        string browser=BrowserHint();if(browser!=null)return browser;
        if(now<tipEnds)return statusTip;
        if(session.Changed&&!session.CanUse(session.Active)){
            var missing=session.Missing();
            if(missing!=null)return "试穿「"+missing.Title+"」 · 收集后就能用在桌面";
        }
        if(over=="model"&&StudioPart(mx,my)>0)return "点一下取下这件装扮";
        if(Math.Abs(NormalYaw()+.41)>.76)return "点一下回到正面";
        if(over=="name")return session.Active.Who.Trial?"收集后就能改名":"点名字就能改名";
        if(session.ShowingPair)return "点一下摸摸，换伙伴可单独搭配";
        if(drawer==1)return "点一下换伙伴，左右拖动看背面";
        if(drawer==2&&strip.Costuming)return "点一下看看新造型";
        if(drawer==2)return "点一下试穿，再点一次取下";
        if(drawer==3&&DailyMode&&book.Seen==0)return InProgress?"点开卡包，接着翻":book.CanTear?"点左边的卡包，打开第一包":"点时钟查看领包进度";
        if(drawer==3)return "点卡片，试试新搭配";
        if(session.Active.Who.IsFigure)return "点一下打招呼，左右拖动摇一摇";
        return "点一下摸摸，左右拖动转身";
    }
    void CaptionHome(Graphics g){
        float y=NameY,x=CenterHome;
        if(editing=="name"){
            Fill(g,R(x-129,y-22,258,44),Color.White,18);
            Frame(g,R(x-129,y-22,258,44),C(0xeeae73),1.3f,18);
            PlaceEditor();
        }else{
            string title=session.ShowingPair?"卜卜和小猫":session.Active.Title;
            Label(g,title,R(x-147,y-22,294,44),(int)(26-7*Fold+3*SideFold),over=="name"?sienna:C(0x302626),true);
            if(!session.ShowingPair)Zone(R(x-113,y-19,226,38),"name");
        }
        Label(g,editing=="name"?"回车保存预览，Esc 取消":StudioHelp(),R(x-258+77*SideFold,y+16-5*Fold+6*SideFold,516-154*SideFold,30),(int)(14-Fold),warm);
    }
}
#endif
