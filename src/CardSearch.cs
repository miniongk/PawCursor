#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

internal sealed partial class CardRoom
{
    TextBox searchInput;
    bool Searching {get{return searchInput!=null&&searchInput.Visible;}}
    string query="";
    bool missingOnly;
    bool Searchable {get{return selected==null&&(tab==Album||tab==Guide||tab==Dress&&picker);}}
    RectangleF SearchArea {get{return picker?R(601,103,251,40):R(42,651,242,42);}}
    void InstallSearch(){
        searchInput=new TextBox();
        searchInput.Visible=false;searchInput.BorderStyle=BorderStyle.None;
        searchInput.BackColor=milk;searchInput.ForeColor=ink;searchInput.MaxLength=25;
        searchInput.TextChanged+=SearchTextChanged;
        searchInput.LostFocus+=SearchLostFocus;
        Controls.Add(searchInput);
    }
    void SearchTextChanged(object sender,EventArgs e){
        if(Searchable&&Searching)Search(searchInput.Text.Trim());
    }
    void SearchLostFocus(object sender,EventArgs e){if(!IsDisposed)HideSearch();}
    void UnhookSearch(){
        if(searchInput==null)return;
        searchInput.TextChanged-=SearchTextChanged;
        searchInput.LostFocus-=SearchLostFocus;
    }
    void HideSearch(){
        if(searchInput!=null)searchInput.Visible=false;
        Invalidate();
    }
    void Search(string value){
        if(query==value)return;
        query=value;
        if(picker)Picker(true);
        else{page=0;Reindex();ClearImages();}
        Invalidate();
    }
    void BeginSearch(){
        if(!Searchable)return;
        if(searchInput==null)InstallSearch();
        var r=SearchArea;
        float s=ScaleUi;
        searchInput.Font=Type(Math.Max(10,(int)Math.Round(s*15)),false);
        searchInput.Text=query;
        var h=searchInput.PreferredHeight;
        searchInput.Bounds=new Rectangle((int)((r.X+34)*s),(int)((r.Y+r.Height/2)*s-h/2),
            (int)((r.Width-76)*s),h);
        searchInput.Visible=true;searchInput.Focus();searchInput.SelectAll();Invalidate();
    }
    void SearchField(Graphics g){
        var r=SearchArea;
        bool strong=query.Length>0||Searching;
        Fill(g,r,milk,19);Frame(g,r,strong||over=="search"?accent:line,1.2f,19);
        float x=r.X+18,y=r.Y+r.Height*.5f-2;
        using(var p=new Pen(strong?accent:soft,1.84f)){
            g.DrawEllipse(p,x-6,y-6,12,12);g.DrawLine(p,x+4,y+4,x+10,y+10);
        }
        Zone(r,"search");
        if(!Searching)
            Label(g,query.Length==0?(picker?"搜索伙伴":"搜名字、花色、动作"):CardCaption.Compact(query),
                R(x+17,r.Y,r.Width-73,r.Height),14,strong?ink:soft,strong,-1);
        if(strong){
            var clear=R(r.Right-35,r.Y+3,31,r.Height-6);
            Label(g,"×",clear,20,over=="emptySearch"?accent:soft,true);
            Zone(clear,"emptySearch");
        }else Label(g,"Ctrl F",R(r.Right-60,r.Y,47,r.Height),12,soft);
    }
    readonly Dictionary<string,string> aliases=new Dictionary<string,string>();
    string lastQuery;
    string[] terms,aliasTerms;
    // As soon as a complete English label is available, prefer that label
    // over letters inside another animal's name (bee/beetle, bat/wombat).
    // Incomplete searches still work, as do substrings of personal names.
    string AliasTerm(string word){
        if(word.Length<2)return word;
        foreach(char c in word)if(!(c>='a'&&c<='z'||c>='A'&&c<='Z'))return word;
        string full=" "+word+" ";
        foreach(string tags in aliases.Values)if(tags.IndexOf(full,StringComparison.OrdinalIgnoreCase)>=0)return full;
        return word;
    }
    bool Named(string plate,string title,string nick){
        if(query.Length==0)return true;
        if(query!=lastQuery){
            lastQuery=query;
            terms=query.Replace("会飞的","会飞 ").Replace("会游泳的","会游泳 ").Replace("长毛的","长毛 ").Replace("短毛的","短毛 ")
                .Split(new[]{' ','　','\t'},StringSplitOptions.RemoveEmptyEntries);
            if(aliases.Count==0)foreach(var entry in book.Entries)
                aliases[entry.Plate]=" "+CardTags.Words(entry)+" "+(entry.Global?"通用奖励":book.Sets[entry.Series].Name)+" ";
            aliasTerms=Array.ConvertAll(terms,AliasTerm);
        }
        string other;aliases.TryGetValue(plate,out other);
        for(int i=0;i<terms.Length;i++){
            string word=terms[i];
            if(title.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)continue;
            if(!string.IsNullOrEmpty(nick)&&nick.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)continue;
            if(other==null||other.IndexOf(aliasTerms[i],StringComparison.OrdinalIgnoreCase)<0)return false;
        }
        return true;
    }
}
#endif
