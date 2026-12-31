#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Windows.Forms;
using Pocket;

// The fitting browser lives on the same Studio session as the stage and
// album. Its two views remember their own query, filters and row.
internal sealed partial class CardRoom
{
    const int ColumnsHome=5,RowsHome=4,CapacityHome=ColumnsHome*RowsHome;
    const float GridLeft=551,GridTop=195,GridDX=95,GridDY=111;
    const float SideCenter=212;
    const float RailY=201,RailH=430;
    sealed class BrowserPosition
    {
        internal int Section,Scope,Row;
        internal string Search="",Pet="";
    }
    readonly BrowserPosition[] spots={null,new BrowserPosition(),new BrowserPosition()};
    readonly BrowserPosition[] searchBack=new BrowserPosition[3];
    BrowserPosition beforeQuery {get{return Browsing?searchBack[drawer]:null;}set{if(Browsing)searchBack[drawer]=value;}}
    int scope;
    float sideSlide,scrollGrip;
    bool Browsing {get{return drawer==StudioIndex.Friends||drawer==StudioIndex.Style;}}
    float SideFold {get{return sideSlide*sideSlide*(3-2*sideSlide);}}
    float CenterHome {get{return 540-(540-SideCenter)*SideFold;}}
    float MenuLeft {get{return CenterHome-182;}}
    int GridLast {get{return Math.Max(0,(strip.Items.Count+ColumnsHome-1)/ColumnsHome-RowsHome)*ColumnsHome;}}
    int LastItem {get{return Browsing?GridLast:Math.Max(0,strip.Items.Count-showCount);}}
    int ScopeLength {get{return drawer==StudioIndex.Style&&!strip.Costuming?4:3;}}
    bool PairBlocked {get{return drawer==StudioIndex.Style&&session.ShowingPair;}}
    string WardrobeKey {get{return session.ShowingPair?"pair":session.Active.Key;}}
    BrowserPosition PositionNow(){
        return new BrowserPosition{Section=category,Scope=scope,Row=startTile,Search=finding,Pet=WardrobeKey};
    }
    void SetPosition(BrowserPosition p){
        category=p.Section;scope=p.Scope;startTile=p.Row;finding=p.Search;
        if(drawer==StudioIndex.Style&&p.Pet!=WardrobeKey){
            // Never strand a new pet in a different species' filtered wardrobe.
            category=0;scope=0;startTile=0;finding="";beforeQuery=null;
        }
        if(!Browsing){scope=category=startTile=0;finding="";}
        tileOffset=0;keyboardTile=-1;keyboardMode=false;tabStopKey="";
    }
    void ChangeDrawer(int which){
        if(which!=drawer){
            if(Browsing)spots[drawer]=PositionNow();
            drawer=which;
            SetPosition(Browsing?spots[drawer]:new BrowserPosition());
        }
        if(reduce){slide=drawer==0?0:1;sideSlide=Browsing?1:0;}
        tipEnds=-1;tabStopKey="";hits.Clear();over="";
        FillStrip(false);RedrawHome();
    }
    void SearchChanged(string inputText){
        if(Browsing){
            over="";
            if(finding.Length==0&&inputText.Length>0){
                beforeQuery=PositionNow();
                // Start a fresh search across the entire active drawer.
                category=0;scope=0;
            }else if(inputText.Length==0&&beforeQuery!=null){
                var prior=beforeQuery;beforeQuery=null;
                SetPosition(prior);FillStrip(false);return;
            }
        }
        finding=inputText;FillStrip(true);
    }
    void BrowseReset(){
        beforeQuery=null;finding="";scope=category=0;
        keyboardMode=false;tabStopKey="";FillStrip(true);
    }
    void BrowseRow(int first,bool byKeyboard){
        int n=Math.Max(0,Math.Min(first,GridLast))/ColumnsHome*ColumnsHome;
        if(!byKeyboard){keyboardMode=false;keyboardTile=-1;tabStopKey="";}
        if(n!=startTile){
            startTile=n;shelfEpoch++;
            over="";lastOverAt=now;
        }
        RedrawHome();
    }
    float ThumbLength {get{return Math.Max(34,RailH*CapacityHome/Math.Max(CapacityHome,GridLast+CapacityHome));}}
    float ThumbY {get{return RailY+(RailH-ThumbLength)*startTile/Math.Max(1,GridLast);}}
    void DragGrid(){
        float t=Sat((my-scrollGrip-RailY)/Math.Max(1,RailH-ThumbLength));
        BrowseRow((int)Math.Round(t*(GridLast/ColumnsHome))*ColumnsHome,false);
    }
    void GridStar(int index){
        if(index<0||index>=strip.Items.Count)return;
        var c=strip.Items[index].Card;
        strip.ToggleStar(c);savedIndex=-2;
        bool favorite=strip.Starred(c);
        FillStrip(false);Hint(favorite?"已加星标，点「星标」就能找到":"已取消星标",1.55);
    }
    bool BrowserAction(string op){
        if(!Browsing)return false;
        if(op=="allResults"){BrowseReset();return true;}
        if(op=="jumpItem"){
            int i=strip.Items.FindIndex(t=>session.Wearing(t.Card));
            if(i>=0)BrowseRow(i-ColumnsHome,false);
            return true;
        }
        if(op=="scrollGrid")return true;
        if(op.StartsWith("saveTile",StringComparison.Ordinal)){
            GridStar(Suffix(op,8));return true;
        }
        if(op.StartsWith("takeOff",StringComparison.Ordinal)){
            int n=Suffix(op,7);
            if(n>=0&&n<Rewards.Slots.Length&&!session.ShowingPair&&!session.Active.Who.IsFigure){
                session.Remove(Rewards.Slots[n]);AfterFit(session.Active.Who,true);
                Hint("已取下，点撤销可以戴回去",1.6);
            }
            return true;
        }
        if(op.StartsWith("scope",StringComparison.Ordinal)){
            int n=Suffix(op,5);
            if(n>=0&&n<ScopeLength){
                scope=n;keyboardMode=false;tabStopKey="";FillStrip(true);
            }
            return true;
        }
        if(op.StartsWith("kind",StringComparison.Ordinal)){
            int n=Suffix(op,4);
            if(n>=0&&n<strip.Sections.Length){
                category=n;keyboardMode=false;tabStopKey="";FillStrip(true);
            }
            return true;
        }
        if(op=="earlier"||op=="laterTiles"){
            BrowseRow(startTile+(op=="earlier"?-1:1)*CapacityHome,false);return true;
        }
        return false;
    }
    bool BrowserKeys(Keys key,bool repeat){
        if(!Browsing||popup!=""||modal!=0)return false;
        if(key==Keys.F&&keyboardMode&&keyboardTile>=0){
            if(!repeat)RunHome("saveTile"+keyboardTile);return true;
        }
        bool page=key==Keys.PageDown||key==Keys.PageUp;
        if(!page&&key!=Keys.Down&&key!=Keys.Up&&key!=Keys.Left&&key!=Keys.Right&&key!=Keys.Home&&key!=Keys.End)return false;
        if(strip.Items.Count==0)return true;
        int next=keyboardMode&&keyboardTile>=0?keyboardTile:startTile;
        if(key==Keys.Home)next=0;
        else if(key==Keys.End)next=strip.Items.Count-1;
        else if(page)next+=key==Keys.PageDown?CapacityHome:-CapacityHome;
        else if(keyboardMode)next+=key==Keys.Down?ColumnsHome:key==Keys.Up?-ColumnsHome:key==Keys.Right?1:-1;
        keyboardTile=Math.Max(0,Math.Min(next,strip.Items.Count-1));
        keyboardMode=true;tabStopKey="";
        if(page)BrowseRow(startTile+(key==Keys.PageUp?-1:1)*CapacityHome,true);
        if(keyboardTile<startTile)BrowseRow(keyboardTile,true);
        if(keyboardTile>=startTile+CapacityHome)BrowseRow(keyboardTile-(RowsHome-1)*ColumnsHome,true);
        RedrawHome();return true;
    }

    // Cache only the current panel. The animated model remains independent;
    // no canvas grows with the length of the collection.
    int lastScopeFocus;
    string lastEditor;
    bool cachedRailPress;
#if !PAW_PORTABLE
    // -1 is an unhighlighted panel. Header, filter and rail changes use
    // the regular full paint, as do layout changes and keyboard focus.
    int GridHover(string op){
        if(string.IsNullOrEmpty(op)||op=="blank")return -1;
        int i=op.StartsWith("pick",StringComparison.Ordinal)?Suffix(op,4):
              op.StartsWith("saveTile",StringComparison.Ordinal)?Suffix(op,8):-1;
        return i>=startTile&&i<Math.Min(startTile+CapacityHome,strip.Items.Count)?i:-2;
    }
    bool PatchHover(int left,int top,float scale){
        if(scale<.75f)return false;
        int old=GridHover(cachedHover),next=GridHover(over);
        if(old==-2||next==-2)return false;
        if(old>=0&&!PatchTile(old,left,top,scale))return false;
        if(next>=0&&next!=old&&!PatchTile(next,left,top,scale))return false;
        cachedHover=over;
        return true;
    }
    bool PatchTile(int i,int left,int top,float scale){
        // Clip on integer device pixels halfway through the gutters. Keep
        // the full panel transform for identical fractional-DPI glyphs.
        string pick="pick"+i;
        int zone=0;
        while(zone<shelfZones.Count&&shelfZones[zone].Value!=pick)zone++;
        if(zone==shelfZones.Count)return false;
        var r=shelfZones[zone].Key;
        var clip=Rectangle.FromLTRB((int)Math.Round((r.Left-2)*scale)-left,(int)Math.Round((r.Top-2)*scale)-top,
                                    (int)Math.Round((r.Right+2)*scale)-left,(int)Math.Round((r.Bottom+2)*scale)-top);
        int first=hits.Count;
        using(var ctx=Graphics.FromImage(shelfImage)){
            ctx.SetClip(clip);
            ctx.CompositingMode=CompositingMode.SourceCopy;
            ctx.FillRectangle(Brushes.Transparent,clip);
            ctx.CompositingMode=CompositingMode.SourceOver;
            PenKit.Quality(ctx);
            ctx.InterpolationMode=InterpolationMode.HighQualityBilinear;
            ctx.TranslateTransform(-left,-top);ctx.ScaleTransform(scale,scale);
            BrowserPaper(ctx);
            GridItem(ctx,i);
        }
        // A hover adds a star target. Keep it directly after its tile so
        // hit testing and accessibility order match a full panel paint.
        if(zone+1<shelfZones.Count&&shelfZones[zone+1].Value=="saveTile"+i)shelfZones.RemoveAt(zone+1);
        if(hits.Count>first+1)shelfZones.Insert(zone+1,hits[first+1]);
        hits.RemoveRange(first,hits.Count-first);
        return true;
    }
#endif
    void BrowserLayer(Graphics g,float scale){
        if(scale<=0)return;
        int left=(int)Math.Floor(396*scale),top=(int)Math.Floor(68*scale);
        int width=(int)Math.Ceiling(678*scale),height=(int)Math.Ceiling(642*scale);
        int selected=keyboardMode?keyboardTile:-1;
        bool rebuild=shelfImage==null||shelfImage.Width!=width||shelfImage.Height!=height||cachedScale!=scale||
            cachedEpoch!=shelfEpoch||cachedStart!=startTile||cachedFocus!=selected||
            lastEditor!=editing||lastScopeFocus!=scope||cachedRailPress!=(pressed=="scrollGrid");
#if !PAW_PORTABLE
        // Only the Windows GDI+ canvas supports source-copy brush fills.
        if(!rebuild&&cachedHover!=over)rebuild=!PatchHover(left,top,scale);
#else
        rebuild|=cachedHover!=over;
#endif
        if(rebuild){
            if(shelfImage==null||shelfImage.Width!=width||shelfImage.Height!=height){
                if(shelfImage!=null)shelfImage.Dispose();
                shelfImage=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            }
            int first=hits.Count;
            using(var ctx=Graphics.FromImage(shelfImage)){
                ctx.Clear(Color.Transparent);PenKit.Quality(ctx);
                ctx.InterpolationMode=InterpolationMode.HighQualityBilinear;
                ctx.TranslateTransform(-left,-top);ctx.ScaleTransform(scale,scale);
                PaintBrowser(ctx);
            }
            shelfZones.Clear();
            for(int i=first;i<hits.Count;i++)shelfZones.Add(hits[i]);
            hits.RemoveRange(first,hits.Count-first);
            cachedScale=scale;cachedEpoch=shelfEpoch;cachedStart=startTile;
            cachedHover=over;cachedFocus=selected;lastEditor=editing;lastScopeFocus=scope;
            cachedRailPress=pressed=="scrollGrid";
        }
        int shift=(int)Math.Round((1-SideFold)*682*scale);
        var frame=g.Save();
        g.ResetTransform();g.InterpolationMode=InterpolationMode.NearestNeighbor;
        g.DrawImageUnscaled(shelfImage,left+shift,top);g.Restore(frame);
        if(shift==0)hits.AddRange(shelfZones);
        else foreach(var item in shelfZones){
            var r=item.Key;r.Offset(shift/scale,0);
            if(r.Left<W)Zone(r,item.Value);
        }
        if(editing=="search")PlaceEditor();
    }
    static void Bookmark(Graphics g,float x,float y,float u,bool filled,Color color){
        var pts=new PointF[10];
        for(int i=0;i<pts.Length;i++){
            double a=i*Math.PI/5-Math.PI/2;
            float k=i%2==0?u:u*.49f;
            pts[i]=P(x+(float)Math.Cos(a)*k,y+(float)Math.Sin(a)*k);
        }
        if(filled)using(var b=new SolidBrush(color))g.FillPolygon(b,pts);
        using(var p=new Pen(color,1.35f){LineJoin=LineJoin.Round})g.DrawPolygon(p,pts);
    }
    static RectangleF BrowserPaper(Graphics g){
        var card=R(408,83,644,604);
        Drop(g,card,27,2);Fill(g,card,A(C(0xfffdf9),249),27);Frame(g,card,Color.White,1.1f,27);
        return card;
    }
    void PaintBrowser(Graphics g){
        bool pet=drawer==StudioIndex.Friends;
        Zone(BrowserPaper(g),"blank");
        string title=pet?"换伙伴":strip.Costuming?"换造型":"装扮";
        Label(g,title,R(435,96,88,46),22,night,true,-1);
        string count=strip.Items.Count+(pet?" 位":" 件");
        Label(g,count,R(pet||strip.Costuming?520:495,101,84,42),13,warm,false,-1);
        var bar=R(614,100,338,39);
        bool active=editing=="search"||finding.Length>0,hot=over=="search";
        Fill(g,bar,active||hot?Color.White:C(0xf5efe7),19);
        if(active||hot)Frame(g,bar,active?C(0xe8a567):C(0xe7d7c4),1.25f,19);
        Zone(bar,"search");
        Glyph(g,"lens",637,119.5f,warm);
        if(!active){
            Label(g,pet?"搜名字、品种或花色":strip.Costuming?"搜卜卜或五球的造型":"搜帽子、围巾、脚印…",R(655,101,220,36),14,warm,false,-1);
            Label(g,"Ctrl + F",R(870,101,64,36),12,C(0x867966),false,1);
        }else{
            if(editing!="search")Label(g,ShortName(finding,15),R(656,101,244,36),14,night,false,-1);
            HomeIcon(g,"clearSearch","x",930,119.5f,"",false,15);
        }
        if(!pet&&!strip.Costuming&&!PairBlocked)HomeIcon(g,"details","dots",982,119.5f,"",true);
        HomeIcon(g,"collapse","down",1021,119.5f,"",true);
        DrawScopes(g);
        Fill(g,R(431,188,597,1),C(0xeee5db),0);
        DrawCategories(g);
        if(strip.Items.Count==0)EmptyBrowser(g);
        else{
            int end=Math.Min(startTile+CapacityHome,strip.Items.Count);
            for(int i=startTile;i<end;i++)GridItem(g,i);
            if(GridLast>0)BrowserRail(g,end);
            else if(strip.OtherCount>0)Label(g,"标有「换」的装扮需要换位伙伴试穿",R(GridLeft,641,470,28),12,warm);
        }
    }
    static string ShortName(string text,int limit){
        var info=new System.Globalization.StringInfo(text);
        return info.LengthInTextElements>limit?info.SubstringByTextElements(0,limit-1)+"…":text;
    }
    void DrawScopes(Graphics g){
        float x=435;
        for(int i=0;i<ScopeLength;i++){
            string op="scope"+i;
            string name=StudioIndex.Scopes[i];
            bool on=scope==i,hot=over==op;
            bool fav=i==StudioIndex.Stars;
            float len=name.Length*14+(fav?21:0);
            var row=R(x-9,145,len+19,42);
            Color tone=on?sienna:hot?night:warm;
            if(fav)Bookmark(g,x+8,165,7,on,tone);
            Label(g,name,R(x+(fav?21:0),146,len-(fav?21:0)+2,38),14,tone,on,-1);
            if(on)Fill(g,R(x,185,len,3),C(0xe57535),1.5f);
            Zone(row,op);
            x+=len+30;
        }
        var guide=R(843,147,94,36);
        if(over=="atlas")Fill(g,guide,C(0xf6ebdc),15);
        Label(g,"卡包图鉴  ›",guide,13,sienna,true);Zone(guide,"atlas");
        if(strip.Items.Count>0&&(finding.Length>0||scope!=0||category!=0)){
            var r=R(947,147,87,36);
            if(over=="allResults")Fill(g,r,C(0xf6ebdc),15);
            Label(g,"清空筛选",r,12,sienna,true);Zone(r,"allResults");
        }else if(drawer==StudioIndex.Friends&&!session.ShowingPair){
            int i=strip.Items.FindIndex(t=>session.Wearing(t.Card));
            if(i>=0&&(i<startTile||i>=startTile+CapacityHome)){
                var r=R(947,147,87,36);
                if(over=="jumpItem")Fill(g,r,C(0xf6ebdc),15);
                Label(g,"定位当前",r,12,sienna,true);Zone(r,"jumpItem");
            }
        }
    }
    void DrawCategories(Graphics g){
        string[] labels=strip.Sections;
        int rows=1;
        for(int i=1;i<labels.Length;i++)if(strip.Counts[i]>0||category==i)rows++;
        float h=Math.Min(45.5f,464f/rows);
        int line=0;
        for(int i=0;i<labels.Length;i++){
            if(i>0&&strip.Counts[i]==0&&category!=i)continue;
            var row=R(424,200+line++*h,114,h-3);
            bool on=category==i,hot=over=="kind"+i;
            if(on||hot)Fill(g,row,on?C(0xf9e8d3):C(0xf7f1e9),12);
            var color=on?sienna:strip.Counts[i]>0?night:warm;
            Label(g,labels[i],R(row.X+11,row.Y,65,row.Height),14,color,on,-1);
            Label(g,strip.Counts[i].ToString(),R(row.Right-38,row.Y,27,row.Height),12,on?sienna:warm,false,1);
            Zone(row,"kind"+i);
        }
    }
    void GridItem(Graphics g,int i){
        int n=i-startTile;
        var r=R(GridLeft+n%ColumnsHome*GridDX,GridTop+n/ColumnsHome*GridDY+2,GridDX-4,GridDY-5);
        var tile=strip.Items[i];var c=tile.Card;
        string key="pick"+i,star="saveTile"+i;
        bool hot=over==key||over==star;
        bool picked=!session.ShowingPair&&session.Wearing(c);
        bool keyboard=keyboardMode&&keyboardTile==i;
        float x=r.X+r.Width/2,y=r.Y+42;
        if(hot||picked||keyboard)Fill(g,r,picked?C(0xfaecd9):C(0xf6efe5),14);
        if(picked||keyboard)Frame(g,r,keyboard?C(0xc66d30):C(0xeac393),keyboard?1.75f:1,14);
        if(hot&&!reduce)y-=2;
        TileArt(g,c,R(x-38,y-38,76,76));
        string title=tile.Name;
        if(!c.IsItem&&session.Active.Key==StudioSession.Identity(c)&&session.Active.Alias!="")title=session.Active.Title;
        Label(g,ShortName(title,8),R(r.X+1,r.Y+78,r.Width-2,25),13,picked?sienna:night,picked);
        if(picked){
            var check=R(r.X+4,r.Y+4,18,18);
            Fill(g,check,C(0xed8037),9);
            Glyph(g,"tick",check.X+9,check.Y+9,Color.White);
        }else if(tile.Other){
            var badge=R(r.X+3,r.Y+3,21,19);
            Fill(g,badge,C(0xe7f1f2),8);Label(g,"换",badge,11,C(0x367075),true);
        }
        Zone(r,key);
        if(hot||tile.Star||keyboard){
            float sx=r.Right-13,sy=r.Top+13;
            Oval(g,A(Color.White,232),sx,sy,11,11);
            Bookmark(g,sx,sy,7.4f,tile.Star,tile.Star||over==star?C(0xe18228):C(0x8b7055));
            Zone(R(r.Right-27,r.Y,27,27),star);
        }
    }
    void BrowserRail(Graphics g,int end){
        bool moving=over=="scrollGrid"||pressed=="scrollGrid";
        Fill(g,R(1034,RailY,4,RailH),C(0xf2ece5),2);
        Fill(g,R(moving?1032:1033,ThumbY,moving?8:6,ThumbLength),moving?C(0xb48f70):C(0xd4c2b1),3);
        Zone(R(1026,RailY-3,20,RailH+6),"scrollGrid");
        Label(g,(startTile+1)+" – "+end+"   /   "+strip.Items.Count,R(721,644,132,33),12,warm);
        if(startTile>0)HomeIcon(g,"earlier","prev",702,660,"",false,17);
        if(end<strip.Items.Count)HomeIcon(g,"laterTiles","next",871,660,"",false,17);
    }
    void EmptyBrowser(Graphics g){
        bool favorites=scope==StudioIndex.Stars,history=scope==StudioIndex.Recent;
        bool noQuery=finding.Length==0&&category==0;
        bool fresh=noQuery&&scope==0&&!PairBlocked;
        if(fresh){
            Packet(g,ChosenPack,785,311,.245f,-6,false,0);
            Label(g,drawer==1?"还没有收集到伙伴":strip.Costuming?"还没有收集到造型":"暂时没有适合它的装扮",R(560,377,450,37),18,night,true);
            Label(g,"这里收好你的收藏，所有款式都可以在卡包图鉴里查到",R(560,416,450,30),13,warm);
            HomeButton(g,R(709,471,152,42),InProgress?"继续上次的卡包":!book.CanTear?"查看领包进度":book.WelcomeDone?"去拆一包":"拆第一包","gift",true);
            return;
        }
        string title=PairBlocked?"双宠同台时暂时不能换装":finding!=""?"没有找到「"+ShortName(finding,12)+"」":
            favorites&&noQuery?"还没有星标":history&&noQuery?"还没有试过的款式":
            scope==StudioIndex.Worn?"还没穿上这类装扮":"没有符合条件的款式";
        string note=PairBlocked?"先选一位伙伴，再来试穿":favorites&&noQuery?"鼠标移到喜欢的款式上，点右上角的小星星":
            history&&noQuery?"这次运行中试过的都会留在这里":finding!=""?"只搜索已收集的款式，还可以去图鉴找找":"换个关键词，或者清空筛选再找找";
        if(favorites)Bookmark(g,786,339,18,false,C(0xd8a779));
        else Glyph(g,"lens",786,340,C(0xb18d6c));
        Label(g,title,R(581,367,410,37),17,night,true);
        Label(g,note,R(571,406,430,34),13,warm);
        if(finding!=""&&!PairBlocked){
            HomeButton(g,R(635,466,144,39),"清空筛选","allResults",false);
            HomeButton(g,R(789,466,144,39),"去图鉴搜索","atlasFind",true);
            return;
        }
        HomeButton(g,R(714,466,144,39),PairBlocked?"换位伙伴":noQuery?"浏览全部":"清空筛选",PairBlocked?"friends":"allResults",false);
    }

    void WornRack(Graphics g){
        if(drawer!=StudioIndex.Style||session.Active.Who.IsFigure||session.ShowingPair||SideFold<.99f)return;
        var look=session.Active.Look;
        int count=0;
        foreach(var k in Rewards.Slots)if(Rewards.Wearing(look,k)>0&&book.Unlocked(k,Rewards.Wearing(look,k)))count++;
        if(count==0)return;
        float left=SideCenter-count*28f;
        for(int i=0;i<Rewards.Slots.Length;i++){
            var kind=Rewards.Slots[i];var style=Rewards.Wearing(look,kind);
            if(style==0||!book.Unlocked(kind,style))continue;
            var entry=book.Extra(kind,style);
            if(entry==null)continue;
            string op="takeOff"+i;
            var r=R(left+3,515,50,50);
            bool hot=over==op;
            Fill(g,r,A(Color.White,hot?255:187),17);
            Frame(g,r,hot?C(0xe7af7c):Color.White,1,17);
            TileArt(g,strip.Display(entry),R(r.X+4,r.Y+4,42,42));
            if(hot){
                Oval(g,night,r.Right-3,r.Y+4,8.7f,8.7f);
                Glyph(g,"x",r.Right-3,r.Y+4,Color.White);
            }
            Zone(r,op);left+=56;
        }
    }
    string BrowserHint(){
        if(!Browsing)return null;
        if(over=="scope1")return "把鼠标移到喜欢的款式上，点右上角的星星";
        if(over=="scope2")return "这次运行中试过的款式，最近的放在前面";
        if(over=="atlas")return "在图鉴里找卡片，看看从哪包能拆到";
        if(over=="details")return "精细搭配、保存套装和拍照";
        if(over=="jumpItem")return "在列表中找到「"+session.Active.Title+"」";
        if(over.StartsWith("takeOff",StringComparison.Ordinal)){
            int slot=Suffix(over,7);
            if(slot>=0&&slot<Rewards.Slots.Length){
                var k=Rewards.Slots[slot];
                var entry=book.Extra(k,Rewards.Wearing(session.Active.Look,k));
                if(entry!=null)return "取下「"+entry.Title+"」";
            }
        }
        if(over.StartsWith("saveTile",StringComparison.Ordinal)){
            int i=Suffix(over,8);
            if(i>=0&&i<strip.Items.Count)return strip.Items[i].Star?"取消星标":"点星标，下次一眼找到";
        }
        var target=keyboardMode&&keyboardTile>=0&&keyboardTile<strip.Items.Count?strip.Items[keyboardTile]:GetTile(over);
        if(target==null)return null;
        if(target.Other)return target.Name+"  ·  需要换位伙伴试穿";
        if(target.Name!=target.Card.Title)return target.Name+"  ·  "+target.Card.Title;
        if(target.Name.Length>8)return target.Name;
        return null;
    }
}
#endif
