#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// The guide is a read-only navigation surface over the catalogue. It never
// borrows the wardrobe index, its scroll position or its active fitting.
internal sealed partial class CardRoom
{
    const int GuideColumns=6,GuideSize=18;
    bool atlasOpen,atlasMissing,atlasInfo,atlasFromDetail;
    int searchOrigin;
    int atlasSet,atlasTab,atlasPage,atlasFilter;
    string atlasText="",atlasMenu="";
    CardPackOdds chances;
    string atlasProgress;
    CardSeries.Entry atlasDetail;
    readonly List<CardSeries.Entry> atlasRows=new List<CardSeries.Entry>();
    static readonly string[] sourceLabels={"主题限定","四包共有","首包见面礼"};
    static readonly string[] groupLabels={"全部类别","伙伴","花色","头饰","颈饰","足迹","特效","动作","神兽"};
    bool AtlasSearch {get{return atlasText.Trim().Length!=0;}}
    bool AtlasWelcome {get{return !AtlasSearch&&atlasTab==2;}}
    bool AtlasList {get{return atlasDetail==null&&!atlasInfo;}}
    int AtlasPages {get{return Math.Max(1,(atlasRows.Count+GuideSize-1)/GuideSize);}}
    bool AtlasFixed {get{return FixedTheme;}}
    int AtlasTarget {get{return AtlasSearch&&atlasDetail!=null&&!atlasDetail.Global?atlasDetail.Series:atlasSet;}}
    string AtlasOpenCaption {get{
        if(InProgress)return "继续上次的卡包";
        if(!book.CanTear)return "查看领取进度";
        if(!DailyMode&&session.Prefs.Held>=0)return "查看已寄存的包";
        if(!book.Pace.Selectable(AtlasTarget))return "去补「"+book.Sets[book.Pace.Resolve(AtlasTarget)].Name+"」";
        return !book.WelcomeDone?"查看首包":AtlasWelcome?"查看常规包":AtlasSearch?"查看「"+book.Sets[AtlasTarget].Name+"」":"去拆这包";
    }}
    void OpenAtlas(bool carry){
        FinishEdit(true);CancelHomeDrag();popup="";atlasOpen=true;atlasInfo=false;atlasDetail=null;
        atlasMenu="";atlasSet=ChosenPack;atlasTab=book.WelcomeDone?0:2;
        searchOrigin=carry?(drawer==StudioIndex.Style&&!strip.Costuming?2:1):0;
        atlasMissing=false;atlasText=carry?finding:"";atlasFilter=0;atlasPage=0;
        atlasProgress=new CardVolumes(book).Caption;
        chances=new CardPackOdds(book);keyboardMode=false;AtlasRefresh(true);
    }
    // Opening the guide from the fine editor suspends (rather than
    // resets) the current outfit, selection and scroll positions.
    void DetailAtlas(){
        if(EditingCard)CancelEdit();
        HideSearch();sounds.StopPreview();detailed=false;
        OpenAtlas(false);atlasFromDetail=true;
        if(query.Length>0)GuideQuery(query);
    }
    void CloseAtlas(){
        FinishEdit(true);atlasOpen=false;atlasInfo=false;atlasDetail=null;atlasMenu="";
        atlasRows.Clear();chances=null;atlasText="";hits.Clear();over="";tabStopKey="";oldFrame=-1;
        if(atlasFromDetail){atlasFromDetail=false;detailed=true;WakeRoom();Invalidate();return;}
        RedrawHome();
    }
    void AtlasChanged(){
        hits.Clear();over="";tabStopKey="";RedrawHome();
    }
    void AtlasRefresh(bool first){
        atlasRows.Clear();
        var words=StudioIndex.SearchTerms(atlasText);
        IEnumerable<CardSeries.Entry> list=book.Entries;
        if(!AtlasSearch){
            if(atlasTab==0)list=book.Sets[atlasSet].Pool;
            if(atlasTab==1)list=book.Extras;
            if(atlasTab==2)list=book.Welcome(atlasSet);
        }
        foreach(var e in list){
            if(e==null||atlasMissing&&book.Known.Contains(e.Plate))continue;
            if(atlasFilter>0){
                int group=e.Kind==RewardKind.Myth?8:Rewards.Item(e.Kind)?(int)e.Kind+1:1;
                if(group!=atlasFilter)continue;
            }
            if(!strip.InGuide(e,words))continue;
            if(AtlasSearch&&string.Equals(e.Title,atlasText.Trim(),StringComparison.OrdinalIgnoreCase))
                atlasRows.Insert(0,e);
            else atlasRows.Add(e);
        }
        // The same keyword can match a hat and a character wearing one.
        // When following "去图鉴搜索", show the requested kind first.
        if(AtlasSearch&&searchOrigin!=0){
            var other=atlasRows.FindAll(e=>Rewards.Item(e.Kind)!=(searchOrigin==2));
            atlasRows.RemoveAll(e=>Rewards.Item(e.Kind)!=(searchOrigin==2));
            atlasRows.AddRange(other);
        }
        atlasPage=first?0:Math.Min(atlasPage,AtlasPages-1);AtlasChanged();
    }
    void GuideQuery(string value){
        if(!atlasOpen||atlasText==value)return;
        searchOrigin=0;atlasText=value;atlasDetail=null;atlasInfo=false;atlasMenu="";
        atlasFilter=0;atlasMissing=false;AtlasRefresh(true);
    }
    void EditGuide(){
        EnsureHomeEditor();
        atlasDetail=null;atlasInfo=false;atlasMenu="";
        cancelledEdit=atlasText;editing="atlasSearch";
        homeEdit.AccessibleName="搜索所有卡包";homeEdit.MaxLength=50;
        homeEdit.TextAlign=HorizontalAlignment.Left;homeEdit.Text=atlasText;
        PlaceEditor();homeEdit.Visible=true;homeEdit.BringToFront();homeEdit.Focus();homeEdit.SelectAll();AtlasChanged();
    }
    void AtlasBack(){
        if(atlasMenu!="")atlasMenu="";
        else if(atlasDetail!=null)atlasDetail=null;
        else if(atlasInfo)atlasInfo=false;
        else if(AtlasSearch){GuideQuery("");return;}
        else{CloseAtlas();return;}
        AtlasChanged();
    }
    void AtlasMove(int page){
        if(!AtlasList||atlasMenu!="")return;
        int p=Math.Min(AtlasPages-1,Math.Max(0,page));
        if(p!=atlasPage){atlasPage=p;AtlasChanged();}
    }
    string GuideRate(CardSeries.Entry e){
        if(AtlasWelcome)return "100%";
        if(InProgress)return "开完更新";
        return CardPackOdds.Percent(chances.Chance(e));
    }
    string GuideLocation(CardSeries.Entry e){return e.Global?"四包共有":book.Sets[e.Series].Name;}
    bool InWelcome(CardSeries.Entry e){
        return Array.IndexOf(book.Welcome(e.Global?atlasSet:e.Series),e)>=0;
    }
    void SetAtlasWish(){
        if(atlasDetail==null||book.Known.Contains(atlasDetail.Plate)||InProgress)return;
        bool cancel=book.Wish==atlasDetail;
        book.Want(cancel?null:atlasDetail.Plate);
        chances=new CardPackOdds(book);
        if(!cancel&&!atlasDetail.Global&&!AtlasFixed&&modal!=1)packet=atlasDetail.Series;
        if(!cancel&&!AtlasFixed)hasGift=DailyMode?ScheduledGift:true;
        Sound(cancel?CardCue.Switch:CardCue.Star);
        AtlasChanged();
    }
    void AtlasAction(string op){
        if(op=="blank")return;
        if(op=="escape"||op=="atlasBack"||op=="atlasList"){AtlasBack();return;}
        if(op=="atlasClose"){CloseAtlas();return;}
        if(op=="atlasRead"){atlasDetail=null;atlasInfo=!atlasInfo;atlasMenu="";AtlasChanged();return;}
        if(op=="atlasSearch"){EditGuide();return;}
        if(op=="atlasClear"){GuideQuery("");return;}
        if(op=="atlasAll"){atlasFilter=0;atlasMissing=false;atlasText="";atlasMenu="";AtlasRefresh(true);return;}
        if(op=="atlasMissing"){atlasMissing=!atlasMissing;AtlasRefresh(true);return;}
        if(op=="atlasFilter"){atlasMenu=atlasMenu==""?"group":"";AtlasChanged();return;}
        if(op=="atlasDismiss"){atlasMenu="";AtlasChanged();return;}
        if(op=="atlasPrev"||op=="atlasNext"){AtlasMove(atlasPage+(op=="atlasNext"?1:-1));return;}
        if(op=="atlasWish"){SetAtlasWish();return;}
        if(op=="atlasTry"&&atlasDetail!=null&&!atlasFromDetail){
            var own=book.Owned(atlasDetail.Plate);
            if(own==null)return;
            CloseAtlas();modal=0;tear=0;Drawer(0);
            PickCard(own,false);
            return;
        }
        if(op=="atlasUnwrap"){
            if(book.CanTear&&!AtlasFixed&&AtlasWelcome&&book.WelcomeDone){
                atlasDetail=null;atlasTab=0;AtlasRefresh(true);return;
            }
            int next=AtlasFixed?ChosenPack:AtlasTarget;
            CloseAtlas();if(detailed)ReturnHome();packet=next;OpenWrapper();return;
        }
        if(op=="atlasLocate"&&atlasDetail!=null){
            int tabNo=atlasDetail.Global?1:0;
            if(!atlasDetail.Global)atlasSet=atlasDetail.Series;
            var e=atlasDetail;
            atlasText="";atlasTab=tabNo;atlasDetail=null;atlasFilter=0;atlasMissing=false;
            AtlasRefresh(true);atlasPage=Math.Max(0,atlasRows.IndexOf(e))/GuideSize;return;
        }
        if(op.StartsWith("atlasGroup",StringComparison.Ordinal)){
            int n=Suffix(op,10);
            if(n>=0&&n<groupLabels.Length){atlasFilter=n;atlasMenu="";AtlasRefresh(true);}
        }else if(op.StartsWith("atlasSet",StringComparison.Ordinal)){
            int n=Suffix(op,8);
            if(n<0||n>=book.Sets.Length)return;
            if(AtlasSearch||atlasInfo||atlasTab==1)atlasTab=0;
            atlasSet=n;atlasInfo=false;atlasDetail=null;atlasText="";atlasFilter=0;atlasMissing=false;
            AtlasRefresh(true);
        }else if(op.StartsWith("atlasTab",StringComparison.Ordinal)){
            int n=Suffix(op,8);
            if(n<0||n>=sourceLabels.Length)return;
            atlasTab=n;atlasInfo=false;atlasDetail=null;atlasText="";atlasFilter=0;atlasMissing=false;
            AtlasRefresh(true);
        }else if(op.StartsWith("atlasCard",StringComparison.Ordinal)){
            int n=Suffix(op,9);
            if(n>=0&&n<atlasRows.Count){atlasDetail=atlasRows[n];AtlasChanged();}
        }
    }
    bool AtlasKeys(Keys key,bool repeat){
        if(key==Keys.Escape){if(!repeat)RunHome("escape");return true;}
        if(key==Keys.Tab||key==(Keys.Shift|Keys.Tab))return NavigateHome(key,repeat);
        if(key==Keys.Enter||key==Keys.Space){
            if(repeat)return true;
            // A fast Enter may precede the repaint after End/Down or a live
            // search. The focused card index belongs to the current result set.
            if(AtlasList&&atlasMenu==""&&tabStopKey.StartsWith("atlasCard",StringComparison.Ordinal))RunHome(tabStopKey);
            else if(tabStopKey!="")NavigateHome(key,false);
            else if(AtlasList&&atlasMenu==""&&atlasRows.Count>0)RunHome("atlasCard"+(atlasPage*GuideSize));
            return true;
        }
        if(atlasMenu!="")return true;
        if(key==(Keys.Control|Keys.F)||key==Keys.OemQuestion||key==Keys.Divide){RunHome("atlasSearch");return true;}
        if(key==Keys.Back){AtlasBack();return true;}
        if(!AtlasList)return true;
        if(key==Keys.PageDown||key==Keys.PageUp){AtlasMove(atlasPage+(key==Keys.PageDown?1:-1));return true;}
        if(atlasRows.Count==0)return true;
        int n=tabStopKey.StartsWith("atlasCard",StringComparison.Ordinal)?Suffix(tabStopKey,9):-1;
        if(key==Keys.Home)n=0;
        else if(key==Keys.End)n=atlasRows.Count-1;
        else if(key==Keys.Left||key==Keys.Right||key==Keys.Down||key==Keys.Up){
            n=n<0?atlasPage*GuideSize:n+(key==Keys.Left?-1:key==Keys.Right?1:key==Keys.Up?-GuideColumns:GuideColumns);
        }else return false;
        n=Math.Max(0,Math.Min(atlasRows.Count-1,n));
        AtlasMove(n/GuideSize);FocusOperation("atlasCard"+n);return true;
    }
    string AtlasName(string op){
        switch(op){
            case "atlasList":return "回到列表";case "atlasBack":return "返回";case "atlasClose":return "离开卡包图鉴";
            case "atlasRead":return atlasInfo?"返回卡包内容":"概率与获取";
            case "atlasSearch":return "搜索所有卡包";case "atlasClear":return "清空搜索";
            case "atlasMissing":return atlasMissing?"显示全部卡片":"只看未收集";
            case "atlasFilter":return "选择类别，"+groupLabels[atlasFilter];
            case "atlasAll":return "清空筛选";case "atlasPrev":return "上一页";
            case "atlasNext":return "下一页";case "atlasUnwrap":return AtlasOpenCaption;
            case "atlasWish":return AtlasWishLabel;
            case "atlasTry":return atlasDetail==null?null:"试用「"+atlasDetail.Title+"」";
            case "atlasLocate":return "查看所在卡包";
        }
        if(op.StartsWith("atlasCard",StringComparison.Ordinal)){
            int i=Suffix(op,9);
            if(i<0||i>=atlasRows.Count)return null;
            var e=atlasRows[i];return e.Title+"，"+GuideLocation(e)+"，"+Rewards.Grades[e.Edition]+"，"+GuideRate(e)+(book.Known.Contains(e.Plate)?"，已收集":"，未收集");
        }
        if(op.StartsWith("atlasGroup",StringComparison.Ordinal))return groupLabels[Suffix(op,10)];
        if(op.StartsWith("atlasSet",StringComparison.Ordinal))return book.Sets[Suffix(op,8)].Name;
        if(op.StartsWith("atlasTab",StringComparison.Ordinal))return sourceLabels[Suffix(op,8)];
        return null;
    }
    string AtlasWishLabel {get{return book.Wish==atlasDetail?"取消心愿":book.Wish==null?"设为心愿":"替换当前心愿";}}
}
#endif
