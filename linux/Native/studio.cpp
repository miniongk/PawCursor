#include "paw.hpp"
#include <functional>
#include <glib/gstdio.h>

namespace paw {
namespace {
using Fn=std::function<void()>;
GtkWidget* css(GtkWidget* w,const char* role) {
    if(role && *role)gtk_style_context_add_class(gtk_widget_get_style_context(w),role);
    return w;
}
GtkWidget* box(bool horizontal=false,int gap=0) {
    return gtk_box_new(horizontal?GTK_ORIENTATION_HORIZONTAL:GTK_ORIENTATION_VERTICAL,gap);
}
GtkWidget* put(GtkWidget* b,GtkWidget* w,bool expand=false) {
    gtk_box_pack_start(GTK_BOX(b),w,expand,TRUE,0);
    return w;
}
GtkWidget* text(const string& s,const char* role="",float align=0) {
    auto w=css(gtk_label_new(s.c_str()),role);
    gtk_label_set_xalign(GTK_LABEL(w),align);
    return w;
}
void label(GtkWidget* w,string s) {gtk_label_set_text(GTK_LABEL(w),s.c_str());}
void crop(GtkWidget* w,int length) {
    gtk_label_set_max_width_chars(GTK_LABEL(w),length);
    gtk_label_set_ellipsize(GTK_LABEL(w),PANGO_ELLIPSIZE_END);
}
GtkWidget* note(string title) {
    auto t=text(title,"help");
    gtk_label_set_line_wrap(GTK_LABEL(t),TRUE);
    gtk_label_set_line_wrap_mode(GTK_LABEL(t),PANGO_WRAP_WORD_CHAR);
    gtk_label_set_max_width_chars(GTK_LABEL(t),48);
    return t;
}
void on(GtkWidget* w,const char* what,Fn fn) {
    // A handler may rebuild the view, disposing its own originating button.
    g_signal_connect_data(w,what,G_CALLBACK(+[](GtkWidget*,gpointer d){
        Fn call=*static_cast<Fn*>(d);
        call();
    }),new Fn(std::move(fn)),[](gpointer d,GClosure*){delete static_cast<Fn*>(d);},GConnectFlags(0));
}
GtkWidget* button(string title,Fn fn,const char* role="") {
    auto w=css(gtk_button_new(),role);
    if(!title.empty())gtk_container_add(GTK_CONTAINER(w),text(title,"",.5));
    on(w,"clicked",std::move(fn));
    return w;
}
#ifdef PAW_PACKS
constexpr int gallery_limit=16,preset_limit=15;
void pager(GtkWidget* row,int current,int total,std::function<void(int)> choose) {
    if(total<=1)return;
    auto back=put(row,button("‹",[choose,current]{choose(current-1);},"compact"));
    put(row,text(to_string(current+1)+" / "+to_string(total),"meta",.5));
    auto next=put(row,button("›",[choose,current]{choose(current+1);},"compact"));
    gtk_widget_set_sensitive(back,current>0);
    gtk_widget_set_sensitive(next,current+1<total);
}
#endif
GtkWidget* check(string title,bool enabled,Fn fn) {
    auto w=gtk_check_button_new_with_label(title.c_str());
    gtk_toggle_button_set_active(GTK_TOGGLE_BUTTON(w),enabled);
    on(w,"toggled",std::move(fn));
    return w;
}
void picked(GtkWidget* w,bool active) {
    auto s=gtk_widget_get_style_context(w);
    if(active)gtk_style_context_add_class(s,"picked");else gtk_style_context_remove_class(s,"picked");
}
void clear_box(GtkWidget* w) {
    auto children=gtk_container_get_children(GTK_CONTAINER(w));
    for(auto l=children;l;l=l->next)gtk_widget_destroy(GTK_WIDGET(l->data));
    g_list_free(children);
}
GtkWidget* grid(int gap=7) {
    auto g=gtk_grid_new();
    gtk_grid_set_row_spacing(GTK_GRID(g),gap);
    gtk_grid_set_column_spacing(GTK_GRID(g),gap);
    gtk_grid_set_column_homogeneous(GTK_GRID(g),TRUE);
    gtk_grid_set_row_homogeneous(GTK_GRID(g),TRUE);
    return g;
}
void cell(GtkWidget* g,GtkWidget* w,int i,int n) {
    gtk_widget_set_hexpand(w,TRUE);
    gtk_widget_set_vexpand(w,TRUE);
    gtk_grid_attach(GTK_GRID(g),w,i%n,i/n,1,1);
}
GtkWidget* thumb(GdkPixbuf* b,int size) {
    if(!b)return text("+","heading",.5);
    double scale=double(size)/max(gdk_pixbuf_get_width(b),gdk_pixbuf_get_height(b));
    auto image=gdk_pixbuf_scale_simple(b,max(1,int(gdk_pixbuf_get_width(b)*scale)),
                                       max(1,int(gdk_pixbuf_get_height(b)*scale)),GDK_INTERP_BILINEAR);
    auto w=gtk_image_new_from_pixbuf(image);
    g_object_unref(image);
    return w;
}
GtkWidget* tile(GdkPixbuf* b,int size,const char* name,int chars,bool selected,Fn fn) {
    auto w=button("",std::move(fn),"tile");
    auto stack=box(false,2);
    gtk_widget_set_valign(stack,GTK_ALIGN_CENTER);
    gtk_container_add(GTK_CONTAINER(w),stack);
    put(stack,thumb(b,size),true);
    auto t=put(stack,text(name,"tiny",.5));
    crop(t,chars);
    gtk_label_set_line_wrap(GTK_LABEL(t),TRUE);
    gtk_label_set_line_wrap_mode(GTK_LABEL(t),PANGO_WRAP_WORD_CHAR);
    gtk_label_set_lines(GTK_LABEL(t),2);
    gtk_label_set_justify(GTK_LABEL(t),GTK_JUSTIFY_CENTER);
    gtk_widget_set_tooltip_text(w,name);
    gtk_widget_set_size_request(w,-1,size+29);
    picked(w,selected);
    return w;
}
GtkWidget* list(const std::vector<string>& labels,int current) {
    auto w=gtk_combo_box_text_new();
    for(auto& row:labels)gtk_combo_box_text_append_text(GTK_COMBO_BOX_TEXT(w),row.c_str());
    gtk_combo_box_set_active(GTK_COMBO_BOX(w),current);
    return w;
}
int which(GtkWidget* w){return gtk_combo_box_get_active(GTK_COMBO_BOX(w));}
void placement(Studio& ui,GtkWidget* line) {
    if(ui.a.desk->mini())return;
    static constexpr int order[]={0,6,7,1,2,3,4,5};
    std::vector<string> labels;
    int active=0;
    for(int i:order) {
        if(i==ui.a.draft.choice())active=int(labels.size());
        labels.emplace_back(ui.a.word("places",i));
    }
    auto choice=put(line,list(labels,active));
    on(choice,"changed",[&ui,choice]{
        int n=which(choice);
        if(n<0 || n>=8)return;
        auto p=ui.a.draft;
        p.choose_spot(order[n]);
        if(p.spot==4)ui.page=3;
        ui.pick(p);
    });
}
string sample_status(App& a) {
    if(!a.prefs.find_space || !a.desk->can_sample())return a.word("shapeOnly");
    if(a.prefs.reduced || a.draft.spot!=-1)return a.word("sampleIdle");
    auto& f=a.picture;
    if(f.sample_state==2)return a.word("sampleFailed");
    if(!f.samples)return a.word("sampleReady");
    string label=a.word("samples");
    auto replace=[&](const string& key,const string& value){
        auto pos=label.find(key);
        if(pos!=string::npos)label.replace(pos,key.size(),value);
    };
    replace("{0}",to_string(f.samples));
    replace("{1}",to_string(f.sample_tenths/10)+"."+to_string(f.sample_tenths%10));
    if(f.sample_state==1)label+="  ·  "+string(a.word("cooling"));
    return label;
}
}

void style() {
    const char* theme=R"css(
      .paw { background: #faf8f4; color: #342f34; font-family: "Inter","Noto Sans CJK SC","Noto Sans",sans-serif; font-size: 14px; }
      .paw label { color: inherit; }
      .paw .card { background: #fffefd; border: 1px solid #ece6df; border-radius: 22px; }
      .paw button { background-image: none; background: #fffefd; box-shadow: none; border: 1px solid #e9e3de;
                    color: #534a49; text-shadow: none; border-radius: 11px; padding: 5px 11px; min-height: 24px;
                    min-width: 16px; font-weight: 500; transition: 120ms ease-out; }
      .paw button:hover { background: #fff5ed; border-color: #eda880; color: #903c20; }
      .paw button:active { background: #fce1cd; }
      .paw button:focus { outline-color: #f89859; outline-width: 1px; }
      .paw button:disabled { color: #b7afaa; }
      .paw button.tile { padding: 3px 2px; border-radius: 14px; }
      .paw button.tab, .paw button.subtle { border-color: transparent; background: transparent; color: #796d68; }
      .paw button.tab { font-size: 15px; font-weight: 600; }
      .paw button.subtle:hover, .paw button.tab:hover { background: #f4ede5; color: #45342e; }
      .paw button.picked { background: #fff2e6; border-color: #f69458; color: #9e431c; box-shadow: inset 0 0 0 1px #fac29a; }
      .paw button.tab.picked { background: #403532; color: #ffffff; border-color: #403532; box-shadow: none; }
      .paw button.primary { background: #cc5126; color: white; border-color: #cc5126; font-size: 16px;
                            font-weight: 700; min-height: 35px; border-radius: 14px; }
      .paw button.primary:hover { background: #b4431d; border-color: #b4431d; }
      .paw button.primary:active { background: #973617; }
      .paw button.compact { padding: 3px 6px; font-size: 13px; }
      .paw button.move { font-size: 14px; min-height: 36px; padding: 5px 6px; }
      .paw .brand { font-weight: 800; font-size: 23px; letter-spacing: -0.6px; }
      .paw .heading { font-weight: 700; font-size: 19px; }
      .paw .section { font-weight: 600; font-size: 14px; }
      .paw .help { color: #716863; font-size: 13px; }
      .paw .tiny { font-size: 12px; }
      .paw .meta { font-size: 12px; color: #776c68; font-weight: 500; }
      .paw .pill { background: #e4f1e9; border-radius: 13px; color: #38634e; padding: 3px 11px; font-size: 12px; font-weight: 600; }
      .paw .tabs { background: #f5f1ec; padding: 4px; border-radius: 14px; }
      .paw scale trough { background: #f1e9e4; border: none; min-height: 6px; border-radius: 4px; }
      .paw scale highlight { background: #df7043; border-radius: 4px; }
      .paw scale slider { border: 1px solid #cf663e; background: #fffaf7; min-width: 15px; min-height: 15px; }
      .paw checkbutton { color: #534a49; background: transparent; }
      .paw check { border: 1px solid #afa9a3; background: #ffffff; border-radius: 5px; }
      .paw check:checked { background: #c0572c; color: #ffffff; border-color: #c0572c; }
      .paw menuitem { color: #342f34; }
    )css";
    auto css=gtk_css_provider_new();
    GError* error=nullptr;
    if(!gtk_css_provider_load_from_data(css,theme,-1,&error)){
        g_warning("Studio CSS: %s",error->message);
        g_clear_error(&error);
    }
    gtk_style_context_add_provider_for_screen(gdk_screen_get_default(),GTK_STYLE_PROVIDER(css),
                                             GTK_STYLE_PROVIDER_PRIORITY_APPLICATION);
    g_object_unref(css);
}

void Studio::build() {
    if(!win) {
        win=css(gtk_application_window_new(a.application),"paw");
        a.watch_window(win);
        gtk_window_set_title(GTK_WINDOW(win),"PawCursor");
        gtk_window_set_position(GTK_WINDOW(win),GTK_WIN_POS_CENTER);
        auto monitor=gdk_display_get_monitor(gdk_display_get_default(),0);
        GdkRectangle area{0,0,1280,768};
        if(monitor)gdk_monitor_get_workarea(monitor,&area);
        gtk_window_set_default_size(GTK_WINDOW(win),min(996,area.width-24),min(660,area.height-56));
        g_signal_connect(win,"delete-event",G_CALLBACK(+[](GtkWidget*,GdkEvent*,gpointer data)->gboolean{
            static_cast<Studio*>(data)->a.close();
            return TRUE;
        }),this);
        g_signal_connect(win,"key-press-event",G_CALLBACK(+[](GtkWidget*,GdkEventKey* ev,gpointer data)->gboolean{
            if(ev->keyval==GDK_KEY_Escape){static_cast<Studio*>(data)->a.close();return TRUE;}
            return FALSE;
        }),this);
        root=gtk_scrolled_window_new(nullptr,nullptr);
        gtk_container_add(GTK_CONTAINER(win),root);
    } else clear_box(root);
    auto panel=box(false,14);
    gtk_container_set_border_width(GTK_CONTAINER(panel),18);
    gtk_container_add(GTK_CONTAINER(root),panel);
    auto nav=put(panel,box(true,9));
    put(nav,thumb(a.res.icon,36));
    put(nav,text("PawCursor","brand"));
    put(nav,text(PAW_VERSION,"meta"));
    put(nav,box(),true);
    if(a.prefs.has_previous) {
        string caption=string(a.word("back"))+"  "+a.name(a.prefs.previous);
        auto previous=put(nav,button(caption,[this]{a.back();},"subtle"));
        crop(gtk_bin_get_child(GTK_BIN(previous)),23);
        gtk_widget_set_tooltip_text(previous,caption.c_str());
    }
    auto pause=put(nav,button("",[this]{a.pause(!a.prefs.paused);},"subtle"));
    pause_text=gtk_label_new("");
    gtk_container_add(GTK_CONTAINER(pause),pause_text);
    put(nav,button(a.word("quit"),[this]{a.quit();},"subtle"));

    auto columns=put(panel,box(true,14),true);
    auto left=put(columns,css(box(),"card"));
    auto inner=put(left,box(false,10),true);
    gtk_container_set_border_width(GTK_CONTAINER(inner),17);
    auto top=put(inner,box(true,4));
    title=put(top,text("","heading"),true);
    crop(title,18);
    badge=put(top,text(a.word("preview"),"pill"));
    gtk_widget_set_valign(badge,GTK_ALIGN_CENTER);
    canvas=put(inner,gtk_drawing_area_new(),true);
    gtk_widget_set_size_request(canvas,335,244);
    events(canvas);
    subtitle=put(inner,text("","help",.5));
    crop(subtitle,37);
    sizes=put(inner,box(true,6));
    gtk_box_set_homogeneous(GTK_BOX(sizes),TRUE);
    auto row=put(inner,box(true,7));
    put(row,text(a.word("audio"),"section"),true);
    percent=put(row,text("","meta"));
    voice=put(row,button(a.word("testSound"),[this]{
        a.action=test_voice;
        a.advance(true);
    },"compact"));
    mute_box=put(row,check(a.word("mute"),a.prefs.muted,[this]{
        if(bool(gtk_toggle_button_get_active(GTK_TOGGLE_BUTTON(mute_box)))!=a.prefs.muted)a.mute();
    }));
    gain=put(inner,gtk_scale_new_with_range(GTK_ORIENTATION_HORIZONTAL,0,100,1));
    gtk_scale_set_draw_value(GTK_SCALE(gain),FALSE);
    gtk_widget_set_tooltip_text(gain,a.word("volumeTip"));
    on(gain,"value-changed",[this]{
        int v=int(round(gtk_range_get_value(GTK_RANGE(gain))));
        if(v==a.prefs.gain[a.draft.kind])return;
        a.prefs.gain[a.draft.kind]=v;
        if(!v)a.audio.stop();
        label(percent,to_string(v)+"%");
        gtk_widget_set_sensitive(voice,!a.prefs.muted && v>0);
        a.change();
    });
    main_button=put(inner,button(a.word("select"),[this]{a.close(true);},"primary"));
    gtk_widget_set_can_default(main_button,TRUE);
    gtk_window_set_default(GTK_WINDOW(win),main_button);

    auto right=put(columns,css(box(),"card"),true);
    auto pagebox=put(right,box(false,14),true);
    gtk_container_set_border_width(GTK_CONTAINER(pagebox),16);
    gtk_widget_set_size_request(pagebox,500,-1);
    tabs=put(pagebox,css(box(true,3),"tabs"));
    gtk_box_set_homogeneous(GTK_BOX(tabs),TRUE);
    for(int i=0;i<4;i++)put(tabs,button(a.word("tabs",i),[this,i]{page=i;view();},"tab"));
    content=put(pagebox,box(false,12),true);
    auto bottom=put(panel,box(true,9));
    backend=put(bottom,text("","meta"),true);
    crop(backend,72);
    put(bottom,text(a.has_hotkey?"Alt + P  ·  "+string(a.word("show")):"pawcursor --studio","meta"));
    view();
    gtk_widget_show_all(win);
}
void Studio::title_text() {
    auto& p=a.draft;
    label(title,a.name(p));
    label(pause_text,a.word(a.prefs.paused?"resume":"pause"));
    label(badge,a.word(a.prefs.paused?"paused":"preview"));
    auto tip=p.kind==Cats?a.local("移一移鼠标，点一下跟它玩","移動滑鼠，點一下跟牠玩",
        "Move the pointer or click to play.","マウスを動かしたりクリックして遊ぼう","마우스를 움직이거나 클릭해 보세요"):
        p.kind==Duo?a.word("duoTip"):
        p.kind==Balls && p.index==15?a.word("groupTip"):
        a.local("点一下试试，再滚动鼠标滚轮","點一下試試，再捲動滑鼠滾輪","Click or scroll on the stage.",
                "クリックやホイールを試してみよう","클릭하거나 휠을 굴려 보세요");
    label(subtitle,tip);
    gtk_widget_set_tooltip_text(subtitle,tip);
    a.desk->describe();
    string name=a.mode=="window"?a.local("互动小窗","互動小窗","Companion window","ミニウィンドウ","미니 창"):
        a.mode=="layer"?"Wayland · Layer Shell":a.mode=="xwayland"?"Wayland · XWayland":"X11";
    if(a.desk->wayland && !a.desk->mini())name+=a.local("   ·   跨应用跟随取决于桌面扩展","   ·   跨應用跟隨取決於桌面擴充功能",
        "   ·   Cross-app tracking depends on the desktop integration.","   ·   追従にはデスクトップ拡張が必要です","   ·   추적에는 데스크톱 확장이 필요합니다");
    label(backend,name);
    gtk_widget_set_tooltip_text(backend,name.c_str());
}
void Studio::refresh_volume() {
    int n=a.prefs.gain[a.draft.kind];
    label(percent,to_string(n)+"%");
    gtk_range_set_value(GTK_RANGE(gain),n);
    gtk_toggle_button_set_active(GTK_TOGGLE_BUTTON(mute_box),a.prefs.muted);
    gtk_widget_set_sensitive(gain,!a.prefs.muted);
    gtk_widget_set_sensitive(voice,!a.prefs.muted && n>0);
}
void Studio::view() {
    title_text();
    refresh_volume();
    auto pages=gtk_container_get_children(GTK_CONTAINER(tabs));
    int j=0;
    for(auto n=pages;n;n=n->next)picked(GTK_WIDGET(n->data),j++==page);
    g_list_free(pages);
    clear_box(sizes);
    for(int i=0;i<3;i++) {
        auto b=put(sizes,button(a.word("sizes",i),[this,i]{auto p=a.draft;p.size=i;pick(p);},"compact"));
        picked(b,a.draft.size==i);
    }
    gtk_widget_show_all(sizes);
#ifdef PAW_PACKS
    update_text=update_app=update_companions=update_list=nullptr;
#endif
    clear_box(content);
    if(!page)partners(content);
    if(page==1)actions(content);
    if(page==2)toys(content);
    if(page==3) {
        // Scroll the settings pane without pushing the live preview, tabs or
        // Apply button out of the window when more controls are revealed.
        auto scroll=put(content,gtk_scrolled_window_new(nullptr,nullptr),true);
        gtk_scrolled_window_set_policy(GTK_SCROLLED_WINDOW(scroll),GTK_POLICY_NEVER,GTK_POLICY_AUTOMATIC);
        gtk_scrolled_window_set_overlay_scrolling(GTK_SCROLLED_WINDOW(scroll),FALSE);
        auto fields=box(false,12);
        gtk_widget_set_margin_end(fields,6);
        gtk_container_add(GTK_CONTAINER(scroll),fields);
        settings(fields);
    }
    gtk_widget_show_all(content);
}
void Studio::pick(Pick p) {
    drafts[p.kind]=p;
    a.draft=p;
    a.restart();
    view();
}
#ifdef PAW_PACKS
void Studio::locate(int kind,int index) {
    int slot=kind==Cats?a.res.group_of[index]:kind==Duo?0:int(a.res.groups.size())+kind-1;
    gallery_page=slot/gallery_limit;
    preset_page=0;
    if(kind==Cats){
        const auto& line=a.res.groups[slot].lines[a.res.line_of[index]].ids;
        preset_page=int(std::find(line.begin(),line.end(),index)-line.begin())/preset_limit;
    }
}
void Studio::catalog_changed(const PackKeys& old) {
    auto remap=[this,&old](auto& history){
        auto previous=std::move(history);
        history.clear();
        for(auto& row:previous){
            int id=old.remap(row.first,a.res.packs);
            auto style=a.res.styles.find(id);
            if(style==a.res.styles.end())continue;
            for(const auto& look:row.second)
                if(style->second.valid(look))history[id].push_back(look);
        }
    };
    remap(undo);
    remap(redo);
    auto memory=std::move(last_preset);
    last_preset.clear();
    for(auto& item:memory){
        if(item.first>=256 && item.first<1000){last_preset.insert(item);continue;}
        int id=old.remap(item.second,a.res.packs);
        if(id<0 || id>=a.res.size(Cats))continue;
        int family=a.res.group_of[id];
        int first=a.res.groups[family].lines[a.res.line_of[id]].ids.front();
        last_preset[item.first>=1000?1000+family:first]=id;
    }
    if(!a.preview)return;
    if(!draft_pack.empty()){
        int id=a.res.packs.id(draft_pack);
        drafts[Cats].index=id<0?a.prefs.slots[Cats].index:id;
        if(a.draft.kind==Cats){
            a.draft=drafts[Cats];
            if(id<0){detail=false;section=0;}
        }
    }
    a.fitting=a.prefs.looks;
    if(detail)locate(a.draft.kind,a.draft.index);
    build();
}
#endif
void Studio::select(int kind,int index) {
    if(kind<0 || kind>Duo || index<0 || index>=a.res.size(kind))return;
#ifdef PAW_PACKS
    locate(kind,index);
    if(kind==Cats)draft_pack=a.res.packs.key(index);
#endif
    detail=true;
    if(kind!=a.draft.kind || kind==Duo || (kind==Balls && index==15))section=0;
    if(kind==Cats){
        int family=a.res.group_of[index];
        last_preset[1000+family]=index;
        const auto& ids=a.res.groups[family].lines[a.res.line_of[index]].ids;
        last_preset[ids.front()]=index;
    }
    auto p=drafts[kind];
    p.index=index;
    pick(p);
}
void Studio::pose(int act) {
    a.action=act+1;
    a.advance(true);
}

void Studio::gallery(GtkWidget* parent) {
    auto row=put(parent,box(true,6));
    put(row,text(a.word("family",0),"heading"),true);
    int first=0,end=int(a.res.groups.size())+2;
#ifdef PAW_PACKS
    int pages=(end+gallery_limit-1)/gallery_limit;
    gallery_page=clamp(gallery_page,0,pages-1);
    pager(row,gallery_page,pages,[this](int n){gallery_page=n;view();});
    first=gallery_page*gallery_limit;
    end=min(end,first+gallery_limit);
#endif
    put(row,button(a.local("当前搭配","目前搭配","Current look","現在の設定","현재 모습"),
        [this]{section=0;select(a.draft.kind,a.draft.index);},"compact"));
    auto pair=put(row,button(a.word("family",Duo),[this]{select(Duo,0);},"compact"));
    picked(pair,a.draft.kind==Duo);
    auto g=put(parent,grid(6),true);
    for(int n=first;n<end;n++){
        if(n>=int(a.res.groups.size())){
            int kind=n-int(a.res.groups.size())+Bubu;
            cell(g,tile(a.res.thumb(drafts[kind]),51,a.word("family",kind),14,a.draft.kind==kind,
                        [this,kind]{section=0;select(kind,drafts[kind].index);}),n-first,4);
            continue;
        }
        const auto& group=a.res.groups[n];
        auto seen=last_preset.find(1000+n);
        bool current=a.draft.kind==Cats && a.res.group_of[a.draft.index]==n;
        int id=current?a.draft.index:seen==last_preset.end()?group.lines.front().ids.front():seen->second;
        const auto& label=a.prefs.lang<2?group.zh:group.en;
        cell(g,tile(a.res.thumb(Pick{Cats,id}),51,label.c_str(),14,current,
                    [this,id]{section=0;select(Cats,id);}),n-first,4);
    }
}
void Studio::partners(GtkWidget* parent) {
    if(!detail){gallery(parent);return;}
    const int kind=a.draft.kind,index=a.draft.index;
    auto heading=put(parent,box(true,6));
    put(heading,button(a.local("‹  小伙伴","‹  小夥伴","‹  Friends","‹  仲間","‹  친구들"),
        [this]{detail=false;section=0;view();},"compact"));
    std::vector<int> visible;
    if(kind==Cats){
        int group_id=a.res.group_of[index],line_id=a.res.line_of[index];
        const auto& family=a.res.groups[group_id];
        std::vector<string> groups,lines;
        for(auto& g:a.res.groups)groups.push_back(a.prefs.lang<2?g.zh:g.en);
        for(auto& row:family.lines)lines.push_back(a.prefs.lang<2?row.zh:row.en);
        auto group=put(heading,list(groups,group_id),true);
        on(group,"changed",[this,group]{
            int n=which(group);
            if(n<0 || n>=int(a.res.groups.size()))return;
            auto last=last_preset.find(1000+n);
            int first=a.res.groups[n].lines.front().ids.front();
            select(Cats,last==last_preset.end()?first:last->second);
        });
        if(lines.size()>1){
            auto line=put(heading,list(lines,line_id),true);
            on(line,"changed",[this,line,group_id]{
                int n=which(line);
                const auto& rows=a.res.groups[group_id].lines;
                if(n<0 || n>=int(rows.size()))return;
                int first=rows[n].ids.front();
                auto last=last_preset.find(first);
                select(Cats,last==last_preset.end()?first:last->second);
            });
        }
        visible=family.lines[line_id].ids;
    }else{
        put(heading,text(a.word("family",kind),"heading"),true);
        if(kind!=Duo){
            // UI indices intentionally differ from the artwork ids 2..3
            // reserved by Bubu. Preserve the same groups as the other apps.
            array<int,4> cuts=kind==Bubu?array<int,4>{0,8,15,23}:array<int,4>{0,5,15,16};
            int topic=index<cuts[1]?0:index<cuts[2]?1:2;
            auto selector=put(heading,list(kind==Bubu?
                std::vector<string>{
                    a.local("经典","經典","Classic","定番","클래식"),
                    a.local("节日","節日","Festive","イベント","축제"),
                    a.local("装扮","裝扮","Outfits","衣装","의상")}:
                std::vector<string>{
                    a.local("单球","單球","Solo","ソロ","솔로"),
                    a.local("主题造型","主題造型","Costumes","衣装","의상"),
                    a.local("五球同台","五球同台","All five","5人一緒","다섯 친구")},topic));
            last_preset[Pick{kind,cuts[topic]}.style_id()]=index;
            on(selector,"changed",[this,selector,cuts,kind]{
                int n=which(selector);
                if(n<0 || n>=3)return;
                auto last=last_preset.find(Pick{kind,cuts[n]}.style_id());
                select(kind,last==last_preset.end()?cuts[n]:last->second);
            });
            for(int n=cuts[topic];n<cuts[topic+1];n++)visible.push_back(n);
        }
    }
    if(kind==Duo) {
        auto pair=put(parent,box(false,14),true);
        gtk_widget_set_valign(pair,GTK_ALIGN_CENTER);
        auto actors=put(pair,box(true,12));
        gtk_widget_set_halign(actors,GTK_ALIGN_CENTER);
        put(actors,thumb(a.res.thumbs[0][6],125));
        put(actors,text("×","heading"));
        put(actors,thumb(a.res.thumbs[1][0],125));
        put(pair,text(a.name(a.draft),"heading",.5));
        put(pair,note(a.word("duoTip")));
        auto moves=put(pair,box(true,12));
        gtk_widget_set_halign(moves,GTK_ALIGN_CENTER);
        for(int i:{8,9})put(moves,button(a.word("figMove",i),[this,i]{pose(i);}));
    }else if(a.draft.band()){
        put(parent,note(a.local("五球同台会沿用每个单球的搭配。点击下方小球即可单独打扮。",
            "五球同台會沿用每個單球的搭配。點選下方小球即可單獨打扮。",
            "Each member keeps its own look. Choose a ball below to edit it.",
            "各メンバーの設定を使います。下のボールを選んで編集できます。",
            "각 친구의 모습을 그대로 사용해요. 아래에서 한 명씩 꾸며 보세요.")));
        auto members=put(parent,grid(),true);
        gtk_widget_set_valign(members,GTK_ALIGN_CENTER);
        for(int i=0;i<5;i++){
            Pick p{Balls,i};
            cell(members,tile(a.res.thumb(p),65,a.name(p),11,false,
                [this,i]{section=1;select(Balls,i);}),i,5);
        }
        put(parent,button(a.word("figMove",4),[this]{pose(4);}));
    }else{
        auto bar=put(parent,box(true,5));
        gtk_box_set_homogeneous(GTK_BOX(bar),TRUE);
        const char* categories[]={
            a.local("预设","預設","Presets","プリセット","프리셋"),
            a.local("花色","花色","Colours","色と模様","색상과 무늬"),
            a.local("配件","配件","Accessories","アクセサリー","액세서리")};
        for(int part=0;part<3;part++){
            auto b=put(bar,button(categories[part],[this,part]{section=part;view();},"compact"),true);
            picked(b,part==section);
        }
        if(section!=0){customize(parent);return;}
        auto g=put(parent,grid(),true);
        gtk_widget_set_valign(g,GTK_ALIGN_CENTER);
        int first=0,end=int(visible.size());
#ifdef PAW_PACKS
        first=preset_page*preset_limit;
        end=min(end,first+preset_limit);
#endif
        for(int n=first;n<end;n++){
            int i=visible[n];
            Pick p{kind,i};
            string name=a.name(p);
            if(a.fitting.count(p.style_id()))name="• "+name;
            cell(g,tile(a.res.thumb(p),visible.size()>10?52:65,name.c_str(),11,index==i,
                        [this,kind,i]{select(kind,i);}),n-first,min(5,end-first));
        }
    }
    auto line=put(parent,box(true,8));
    put(line,text(a.desk->mini()?a.word("preview"):a.word("mode"),"section"),true);
#ifdef PAW_PACKS
    pager(line,preset_page,(int(visible.size())+preset_limit-1)/preset_limit,
          [this](int n){preset_page=n;view();});
#endif
    placement(*this,line);
    if(visible.size()>1)put(line,button(a.word("random"),[this,kind,index,visible]{
        auto it=std::find(visible.begin(),visible.end(),index);
        size_t n=(size_t(it-visible.begin())+g_random_int_range(1,int(visible.size())))%visible.size();
        select(kind,visible[n]);
    },"compact"));
}
Look Studio::current_look() const {
    int id=a.draft.style_id();
    auto current=a.fitting.find(id);
    if(current!=a.fitting.end())return current->second;
    auto style=a.res.styles.find(id);
    return style==a.res.styles.end()?Look{}:style->second.original;
}
void Studio::edit(Look look,bool history) {
    int id=a.draft.style_id();
    auto style=a.res.styles.find(id);
    if(!a.preview || style==a.res.styles.end() || !style->second.valid(look))return;
    Look before=current_look();
    if(before==look)return;
    if(history){
        auto& past=undo[id];
        if(past.size()==32)past.erase(past.begin());
        past.push_back(before);
        redo[id].clear();
    }
    if(look==style->second.original)a.fitting.erase(id);
    else a.fitting[id]=look;
    // A colour change leaves the current pose and audio undisturbed.
    a.advance(true);
    view();
}
void Studio::restore(bool forward) {
    int id=a.draft.style_id();
    auto& from=(forward?redo:undo)[id];
    if(from.empty())return;
    auto next=from.back();
    from.pop_back();
    (forward?undo:redo)[id].push_back(current_look());
    edit(next,false);
}
void Studio::outline_control(GtkWidget* parent) {
    put(parent,check(a.local("显示身体描边","顯示身體描邊","Show body outline",
                             "体の輪郭線を表示","몸 윤곽선 표시"),a.outline,[this]{
        a.outline=!a.outline;
        a.advance(true);
    }));
}
namespace {
const char* part_name(const App& a,int k) {
    const auto& p=a.draft;
    if(p.kind!=Cats && k==8)return a.local("贴花","貼花","Print","ステッカー","스티커");
    if(p.kind==Cats){
        const auto& key=a.res.groups[a.res.group_of[p.index]].key;
        if(key=="birds"){
            if(k==4)return a.local("嘴和脚","嘴和腳","Beak & feet","くちばし・足","부리와 발");
            if(k==5)return a.local("翅膀","翅膀","Wings","翼","날개");
        }else if(key=="mustelid" && k==2)return a.local("面罩和背毛","面罩和背毛","Mask & back","顔と背中","얼굴과 등");
        else if(key=="hamster" && k==5)return a.local("耳内和尾巴","耳內和尾巴","Ears & tail","耳としっぽ","귀와 꼬리");
        else if(key=="insects"){
            if(k==1)return a.local("翅面","翅面","Wings","羽","날개");
            if(k==5)return a.local("触角","觸角","Antennae","触角","더듬이");
        }else if(key=="snake" && k==4)return a.local("舌尖","舌尖","Tongue","舌","혀");
        else if(key=="milkfrog"){
            if(k==2)return a.local("阴影和裤装","陰影及褲裝","Shading","陰影","음영");
            if(k==4)return a.local("手掌","手掌","Hands","手","손");
            if(k==5)return a.local("脚掌","腳掌","Feet","足","발");
        }else if((p.index==0 || p.index==9) && k==2)return a.local("耳内","耳內","Inner ear","耳の内側","귀 안쪽");
        else if(p.index==3 && k==5)return a.local("橘斑","橘斑","Ginger","茶色の斑","주황색 얼룩");
    }
    const char* names[]={
        a.local("主色","主色","Base","ベース","기본색"),
        a.local("胸腹","胸腹","Chest","お腹","가슴"),
        a.local("花纹","花紋","Markings","模様","무늬"),
        a.local("眼睛","眼睛","Eyes","目","눈"),
        a.local("脚爪","腳爪","Paws","足","발"),
        a.local("尾尖","尾尖","Tail tip","しっぽ","꼬리"),
        a.local("头饰","頭飾","Hat","帽子","모자"),
        a.local("颈饰","頸飾","Collar","首飾り","목 장식"),
        a.local("图案","圖案","Pattern","柄","패턴")};
    return names[k];
}
int32_t swatch(const Style& style,const Look& v,int k) {
    if(v[k+4])return v[k+4];
    if(k==6 && v[2]==1)return int32_t(0xff79ac56);
    if(k==8 && style.allows(1)){
        switch(v[0]){
            case 13:case 15:return int32_t(0xfffff9e8);
            case 16:return int32_t(0xffb21e4a);
            case 10:return int32_t(0xfff49996);
            case 6:case 12:return int32_t(0xffffeed9);
            case 8:return int32_t(0xff6b443d);
        }
    }
    return style.palette[k];
}
}
void Studio::customize(GtkWidget* parent) {
    int id=a.draft.style_id();
    auto it=a.res.styles.find(id);
    if(it==a.res.styles.end())return;
    const Style& style=it->second;
    const Look look=current_look();
    bool wear=section==2;
    if(wear){
        auto choices=put(parent,box(true,8));
        gtk_box_set_homogeneous(GTK_BOX(choices),TRUE);
        std::vector<string> hats{
            a.local("不戴帽子","不戴帽子","No hat","帽子なし","모자 없음"),
            a.local("小绿芽","小綠芽","Sprout","新芽","새싹"),
            a.local("贝雷帽","貝雷帽","Beret","ベレー帽","베레모"),
            a.local("毛线帽","毛線帽","Beanie","ニット帽","비니"),
            a.local("蝴蝶结","蝴蝶結","Ribbon","リボン","리본")};
        std::vector<string> neck{
            a.local("不戴颈饰","不戴頸飾","No collar","首飾りなし","목 장식 없음"),
            a.local("围巾","圍巾","Scarf","マフラー","목도리"),
            a.local("铃铛","鈴鐺","Bell","鈴","방울"),
            a.local("领结","領結","Bow tie","蝶ネクタイ","나비넥타이"),
            a.local("三角巾","三角巾","Bandana","バンダナ","반다나")};
        for(int k=2;k<=3;k++){
            auto field=put(choices,box(false,4),true);
            put(field,text(part_name(a,k+4),"section"));
            auto menu=put(field,list(k==2?hats:neck,look[k]));
            on(menu,"changed",[this,menu,k]{
                int n=which(menu);
                if(n<0 || n>4)return;
                auto v=current_look();v[k]=n;edit(v);
            });
        }
    }else{
        auto line=put(parent,box(true,7));
        put(line,text(part_name(a,8),"section"));
        std::vector<string> titles;
        auto patterns=style.patterns;
        for(int pattern:patterns)titles.emplace_back(a.word("prints",pattern));
        auto index=std::find(patterns.begin(),patterns.end(),look[0])-patterns.begin();
        auto choice=put(line,list(titles,int(index)),true);
        on(choice,"changed",[this,choice,patterns]{
            int n=which(choice);
            if(n<0 || n>=int(patterns.size()))return;
            auto v=current_look();v[0]=patterns[n];edit(v);
        });
        if(style.hair){
            auto hair=put(line,list({a.local("短毛","短毛","Short hair","短毛","단모"),
                                     a.local("长毛","長毛","Long hair","長毛","장모")},look[1]),true);
            on(hair,"changed",[this,hair]{
                int n=which(hair);
                if(n<0 || n>1)return;
                auto v=current_look();v[1]=n;edit(v);
            });
        }
    }
    auto colors=put(parent,grid(8));
    int shown=0;
    for(int k:style.parts){
        if((k==6 || k==7)!=wear || (k==8 && look[0]==0))continue;
        auto cell_box=box(false,4);
        cell(colors,cell_box,shown++,wear?2:3);
        auto name=part_name(a,k);
        put(cell_box,text(name,"meta"));
        auto row=put(cell_box,box(true,4));
        uint32_t rgb=uint32_t(swatch(style,look,k));
        GdkRGBA rgba{((rgb>>16)&255)/255.,((rgb>>8)&255)/255.,(rgb&255)/255.,1.};
        auto selector=put(row,gtk_color_button_new_with_rgba(&rgba),true);
        gtk_color_button_set_title(GTK_COLOR_BUTTON(selector),name);
        gtk_color_chooser_set_use_alpha(GTK_COLOR_CHOOSER(selector),FALSE);
        string tip=string(name)+"  "+take(g_strdup_printf("#%06X",rgb&0xffffff));
        gtk_widget_set_tooltip_text(selector,tip.c_str());
        on(selector,"color-set",[this,selector,k,id]{
            if(a.draft.style_id()!=id)return;
            GdkRGBA c{};
            gtk_color_chooser_get_rgba(GTK_COLOR_CHOOSER(selector),&c);
            auto channel=[](double n){return uint32_t(std::round(clamp(n,0.,1.)*255));};
            auto v=current_look();
            v[4+k]=int32_t(0xff000000u|(channel(c.red)<<16)|(channel(c.green)<<8)|channel(c.blue));
            edit(v);
        });
        auto revert=put(row,button("↺",[this,k,id]{
            auto v=current_look();v[4+k]=a.res.styles.at(id).original[4+k];edit(v);
        },"compact"));
        gtk_widget_set_tooltip_text(revert,a.local("恢复原色","恢復原色","Reset colour","元の色に戻す","색상 초기화"));
        gtk_widget_set_sensitive(revert,look[4+k]!=style.original[4+k]);
        if(wear && !look[k-4])gtk_widget_set_sensitive(cell_box,FALSE);
    }
    if(wear && !look[2] && !look[3])
        put(parent,note(a.local("选中配件后可以更改颜色。","選擇配件後可更改顏色。",
            "Choose an accessory to unlock its colour.","アクセサリーを選ぶと色を変更できます。","액세서리를 선택하면 색을 바꿀 수 있어요.")));
    put(parent,box(),true);
    auto row=put(parent,box(true,5));
    auto back=put(row,button(a.local("撤销","復原","Undo","戻す","실행 취소"),[this]{restore(false);},"compact"));
    auto next=put(row,button(a.local("重做","重做","Redo","やり直し","다시 실행"),[this]{restore(true);},"compact"));
    gtk_widget_set_sensitive(back,!undo[id].empty());
    gtk_widget_set_sensitive(next,!redo[id].empty());
    put(row,box(),true);
    auto reset=put(row,button(a.local("还原这款","還原此款","Reset preset","初期状態に戻す","기본 설정 복원"),[this,id]{
        auto original=a.res.styles.at(id).original;
#ifdef PAW_PACKS
        // Only an explicit reset opts back into future defaults when the
        // selected outfit already looks identical to this revision.
        if(current_look()==original && a.fitting.erase(id)){a.advance(true);view();return;}
#endif
        edit(original);
    },"compact"));
    gtk_widget_set_sensitive(reset,a.fitting.count(id)!=0);
    put(parent,note(a.local("确认选择时保存所有搭配，按 Esc 放弃本次修改。","確認選擇時儲存所有搭配，按 Esc 放棄本次修改。",
        "Select to save all edited looks. Esc discards changes to looks.",
        "選択で全ての変更を保存。Esc で変更を破棄します。","선택하면 모든 꾸미기 변경을 저장해요. Esc로 취소할 수 있어요.")));
}
void Studio::actions(GtkWidget* parent) {
    auto p=a.draft;
    put(parent,text(a.name(p),"heading"));
    auto g=put(parent,grid(8));
    bool cat=p.kind==Cats;
    int used=0;
    for(int j=0;j<(cat?13:11);j++){
        if(!cat) {
            bool band=p.kind==Balls && p.index==15;
            if((j==3 && band) || (j==4 && !band))continue;
            if((j==6||j==7) && !(p.kind==Bubu && p.art()==0))continue;
            if((j==8||j==9) && p.kind!=Duo)continue;
        }
        auto title=a.move(p,j);
        auto w=button(title,[this,j]{pose(j);},"move");
        cell(g,w,used++,3);
    }
    auto tip=a.local("点击动作，在左边的舞台上看它表演。","點選動作，在左邊的舞台上看牠表演。",
        "Choose a move and watch the stage on the left.","動きを選んで左のステージでプレビュー。","동작을 골라 왼쪽 무대에서 확인하세요.");
    put(parent,note(tip));
    if(cat || p.kind==Duo)put(parent,note(a.word("chase")));
}
void Studio::import_toy() {
    auto dialog=gtk_file_chooser_native_new(a.word("openFile"),GTK_WINDOW(win),GTK_FILE_CHOOSER_ACTION_OPEN,nullptr,nullptr);
    auto filter=gtk_file_filter_new();
    gtk_file_filter_add_mime_type(filter,"image/png");
    gtk_file_filter_set_name(filter,"PNG");
    gtk_file_chooser_add_filter(GTK_FILE_CHOOSER(dialog),filter);
    if(gtk_native_dialog_run(GTK_NATIVE_DIALOG(dialog))==GTK_RESPONSE_ACCEPT) {
        string path=take(gtk_file_chooser_get_filename(GTK_FILE_CHOOSER(dialog)));
        if(!g_mkdir_with_parents(a.prefs.dir.c_str(),0700) && a.res.custom(path,a.prefs.dir+"/toy.png")) {
            a.prefs.toy=6;a.change();view();
        } else {
            auto msg=gtk_message_dialog_new(GTK_WINDOW(win),GTK_DIALOG_MODAL,GTK_MESSAGE_ERROR,
                                             GTK_BUTTONS_OK,"PNG · ≤ 8 MiB · ≤ 4096 × 4096 px");
            gtk_dialog_run(GTK_DIALOG(msg));
            gtk_widget_destroy(msg);
        }
    }
    g_object_unref(dialog);
}
void Studio::toys(GtkWidget* parent) {
    if(a.draft.kind!=Cats) {
        put(parent,note(a.local("指针玩具适用于动物伙伴。","游標玩具適用於動物夥伴。",
            "Pointer toys are for animal companions.","おもちゃは動物の仲間に使えます。","동물 친구들과 포인터 장난감을 사용할 수 있어요.")));
        put(parent,button(a.local("切换到动物伙伴","切換到動物夥伴","Switch to animals","動物に切り替え","동물 선택"),
                          [this]{select(Cats,drafts[Cats].index);}));
    }
    auto g=put(parent,grid());
    for(int i=0;i<7;i++) {
        auto w=tile(a.res.toys[i],48,a.word("toy",i),14,a.prefs.toy==i,[this,i]{
            if(i==6 && !a.res.toys[6]){import_toy();return;}
            a.prefs.toy=i; a.change(); view();
        });
        cell(g,w,i,4);
    }
    cell(g,button(a.word("openFile"),[this]{import_toy();},"compact"),7,4);
    auto toggle=[&](const char* key,bool& value) {
        put(parent,check(a.word(key),value,[this,&value]{value=!value;a.change();}));
    };
    toggle("trail",a.prefs.trail);toggle("reaction",a.prefs.play);toggle("yarn",a.prefs.yarn);
}
#ifdef PAW_PACKS
void Studio::update_status() {
    if(!a.preview || !update_text)return;
    auto& u=a.updates;
    string message=u.status();
    label(update_text,message);
    gtk_widget_set_tooltip_text(update_text,message.c_str());
    auto refresh=[&](GtkWidget* w,Updates::Scope request){
        label(gtk_bin_get_child(GTK_BIN(w)),u.caption(request));
        gtk_widget_set_sensitive(w,!u.offline && (!u.busy() || (u.scope==request && !u.cancelled)));
    };
    refresh(update_companions,Updates::Companions);
    refresh(update_app,Updates::Application);
    gtk_widget_set_sensitive(update_list,!u.busy());
}
void Studio::update_controls(GtkWidget* parent) {
    auto controls=put(parent,box(false,5));
    auto buttons=put(controls,box(true,8));
    gtk_box_set_homogeneous(GTK_BOX(buttons),TRUE);
    auto add=[&](Updates::Scope request){
        return put(buttons,button(a.updates.caption(request),[this,request]{a.updates.action(request);},"compact"),true);
    };
    update_companions=add(Updates::Companions);
    update_app=add(Updates::Application);
    gtk_widget_set_tooltip_text(update_companions,a.local("包括可选的新伙伴","包含可選的新夥伴",
        "Includes optional new companions","新しい仲間も探します","선택해서 추가할 수 있는 새 친구도 찾아요"));
    auto row=put(controls,box(true,8));
    auto daily=put(row,check(a.local("每日检查更新","每日檢查更新","Check daily","毎日更新を確認","매일 확인"),
        a.prefs.check_updates,[this]{a.updates.configure(!a.prefs.check_updates,a.prefs.update_source);}));
    gtk_widget_set_tooltip_text(daily,a.local("检查主程序和已安装的小伙伴，下载前会询问你。",
        "檢查主程式和已安裝的小夥伴，下載前會先詢問。",
        "Check the app and installed companions. Ask before downloading.",
        "アプリとインストール済みの仲間を確認し、ダウンロード前にお尋ねします。",
        "앱과 설치된 친구를 확인하고 다운로드 전에 물어봐요."));
    string automatic=a.local("跟随地区","跟隨地區","By region","地域に合わせる","지역 설정");
    automatic+=a.updates.preferred==1?" · Gitee":" · GitHub";
    update_list=put(row,list({automatic,"Gitee","GitHub"},a.prefs.update_source),true);
    gtk_widget_set_tooltip_text(update_list,a.local("首选更新来源","首選更新來源","Preferred update source",
                                                      "優先する更新元","선호하는 업데이트 출처"));
    on(update_list,"changed",[this,choice=update_list]{
        a.updates.configure(a.prefs.check_updates,which(choice));
    });
    update_text=put(controls,text("","meta"));
    crop(update_text,60);
    update_status();
}
#endif
void Studio::settings(GtkWidget* parent) {
    auto lang=put(parent,box(true,6));
    put(lang,text(a.word("language"),"section"),true);
    std::vector<string> labels;
    for(int i=0;i<5;++i)labels.emplace_back(str(at(get(a.res.catalog,"languages"),i)));
    auto choice=put(lang,list(labels,a.prefs.lang));
    on(choice,"changed",[this,choice]{
        int n=which(choice);
        if(n>=0 && n<5 && n!=a.prefs.lang){a.prefs.lang=n;a.change();build();a.menu();}
    });
    bool forced=!a.desk->layer && !a.desk->x11;
    auto title=a.local("使用可移动的互动小窗","使用可移動的互動小窗","Use a movable companion window",
                       "移動できるミニウィンドウを使う","이동식 미니 창 사용");
    auto window=put(parent,check(title,forced || a.prefs.windowed,[this]{
        a.prefs.windowed=!a.prefs.windowed;
        a.change();view();
    }));
    gtk_widget_set_sensitive(window,!forced);
    // Keep the mode selector and its related options above secondary settings.
    auto mode=a.desk->mini()?nullptr:put(parent,box(false,12));
    if(a.desk->wayland)put(parent,note(a.local(
        "Wayland 下，跨应用跟随需要桌面支持。可以使用互动小窗，或按 Linux 指南启用 GNOME / KDE 扩展。",
        "Wayland 下，跨應用跟隨需要桌面支援。可使用互動小窗，或依 Linux 指南啟用 GNOME / KDE 擴充功能。",
        "On Wayland, try the companion window or see the Linux guide for optional GNOME and KDE pointer integrations.",
        "Wayland ではミニウィンドウ、または Linux ガイドの GNOME / KDE 拡張をお試しください。",
        "Wayland에서는 미니 창을 사용하거나 Linux 안내서의 GNOME / KDE 확장을 참조하세요.")));
    if(a.desk->wayland) {
        auto links=put(parent,box(true,8));
        auto resource=[this](const char* path) {
            auto file=take(g_canonicalize_filename((a.res.root+"../"+path).c_str(),nullptr));
            auto uri=take(g_filename_to_uri(file.c_str(),nullptr,nullptr));
            if(uri.empty() || !gtk_show_uri_on_window(GTK_WINDOW(win),uri.c_str(),gtk_get_current_event_time(),nullptr)) {
                auto info=gtk_message_dialog_new(GTK_WINDOW(win),GTK_DIALOG_MODAL,GTK_MESSAGE_INFO,
                                                  GTK_BUTTONS_CLOSE,"%s",file.c_str());
                gtk_dialog_run(GTK_DIALOG(info));gtk_widget_destroy(info);
            }
        };
        put(links,button(a.local("打开扩展文件夹","開啟擴充功能資料夾","Open add-ons folder",
            "拡張フォルダーを開く","확장 폴더 열기"),[resource]{resource("Wayland");},"compact"));
        put(links,button(a.local("Linux 使用说明","Linux 使用說明","Linux guide","Linux ガイド","Linux 안내서"),
            [resource]{resource("README.md");},"compact"));
    }
    outline_control(parent);
    put(parent,check(a.word("reduce"),a.prefs.reduced,[this]{
        a.prefs.reduced=!a.prefs.reduced;
        a.change();view();
    }));
#ifdef PAW_PACKS
    bool startup=autostart_enabled();
    put(parent,check(a.local("登录时自动启动","登入時自動啟動","Start at sign-in",
        "ログイン時に起動","로그인 시 시작"),startup,[this,startup]{
        if(!autostart(!startup)){
            auto alert=gtk_message_dialog_new(GTK_WINDOW(win),GTK_DIALOG_MODAL,GTK_MESSAGE_WARNING,
                GTK_BUTTONS_CLOSE,"%s",a.local("无法修改登录启动项，原设置已保留。","無法修改登入啟動項，原設定已保留。",
                    "Could not change the sign-in setting. Your previous setting was kept.",
                    "自動起動の設定を保存できませんでした。","로그인 시작 설정을 변경하지 못했습니다."));
            gtk_dialog_run(GTK_DIALOG(alert));gtk_widget_destroy(alert);
        }
        view();
    }));
    auto packs=put(parent,box(true,8));
    put(packs,button(a.pack_label(false),[this]{a.choose_pack();},"compact"));
    put(packs,button(a.pack_label(true),[this]{a.open_packs();},"compact"));
    update_controls(parent);
#endif
    if(!mode) {
        put(parent,note(a.word("volumeTip")));
        return;
    }
    parent=mode;
    auto place=put(parent,box(true,8));
    put(place,text(a.word("mode"),"section"),true);
    placement(*this,place);
    if(a.draft.spot==-3) {
        put(parent,note(a.word("classicTip")));
        put(parent,check(a.word("keepClear"),a.prefs.keep_clear,[this]{
            a.prefs.keep_clear=!a.prefs.keep_clear;a.change();
        }));
        put(parent,check(a.word("dragGuard"),!(a.prefs.pointer_policy&1),[this]{
            a.prefs.pointer_policy^=1;a.change();
        }));
        put(parent,check(a.word("markClick"),!(a.prefs.pointer_policy&8),[this]{
            a.prefs.pointer_policy^=8;a.change();
        }));
        if(a.desk->cursor_event>=0) {
            auto row=put(parent,box(true,8));
            put(row,text(a.word("textRegion"),"section"),true);
            std::vector<string> choices;
            for(int i=0;i<3;i++)choices.emplace_back(a.word("textChoices",i));
            auto policy=put(row,list(choices,(a.prefs.pointer_policy&6)/2));
            on(policy,"changed",[this,policy]{
                int mode=which(policy);
                if(mode>=0 && mode<3){
                    a.prefs.pointer_policy=(a.prefs.pointer_policy&~6)|(mode<<1);
                    a.change();
                }
            });
            put(parent,note(a.word("textHint")));
        } else {
            put(parent,note(a.local("系统未提供指针形状，拖动时会暂停互动。","系統未提供游標形狀，拖動時會暫停互動。",
                "Without pointer shapes, drag protection applies to all drags.",
                "ポインタの形状を取得できないため、ドラッグ中は反応を休みます。",
                "포인터 모양을 알 수 없어 모든 드래그에 보호가 적용됩니다.")));
        }
        return;
    }
    put(parent,note(a.word(a.draft.spot==-2?"playTip":a.draft.spot==-1?"smartTip":"parkTip")));
    if(a.draft.spot==-2)return;
    if(a.draft.spot==-1) {
        auto row=put(parent,box(true,8));
        put(row,text(a.word("distance"),"section"),true);
        std::vector<string> choices;
        for(int i=0;i<3;i++)choices.emplace_back(a.word("distances",i));
        auto distance=put(row,list(choices,a.prefs.distance));
        on(distance,"changed",[this,distance]{
            int value=which(distance);
            if(value>=0 && value<3){a.prefs.distance=value;a.change();}
        });
        if(a.desk->can_sample()) {
            put(parent,check(a.word("nearby"),a.prefs.find_space,[this]{
                a.prefs.find_space=!a.prefs.find_space;
                a.change();view();
            }));
            put(parent,note(string(a.word("sampleHint"))+" "+a.word("localHint")));
        }
        put(parent,note(sample_status(a)));
        return;
    }
    auto d=gdk_display_get_default();
    auto total=gdk_display_get_n_monitors(d);
    if(total>1) {
        std::vector<string> screens{a.local("主屏幕","主螢幕","Primary display","メイン画面","기본 화면")};
        for(int i=0;i<total;i++) {
            auto model=gdk_monitor_get_model(gdk_display_get_monitor(d,i));
            screens.push_back(to_string(i+1)+" · "+(model?model:""));
        }
        auto monitor=put(parent,list(screens,a.draft.monitor<total?a.draft.monitor+1:0));
        on(monitor,"changed",[this,monitor]{a.draft.monitor=which(monitor)-1;drafts[a.draft.kind]=a.draft;});
    }
    if(a.draft.spot!=4)return;
    auto map=put(parent,gtk_drawing_area_new());
    gtk_widget_set_size_request(map,290,145);
    gtk_widget_set_halign(map,GTK_ALIGN_CENTER);
    gtk_widget_add_events(map,GDK_BUTTON_PRESS_MASK);
    g_signal_connect(map,"draw",G_CALLBACK(+[](GtkWidget* w,cairo_t* cr,gpointer v)->gboolean{
        auto& a=static_cast<Studio*>(v)->a;
        cairo_set_source_rgb(cr,.95,.92,.89); cairo_paint(cr);
        double x=a.draft.x*gtk_widget_get_allocated_width(w);
        double y=a.draft.y*gtk_widget_get_allocated_height(w);
        if(a.draft.kind==Duo) {
            image(cr,a.res.thumbs[0][6],x-14,y,34);
            image(cr,a.res.thumbs[1][0],x+14,y,34);
        } else image(cr,a.res.thumb(a.draft),x,y,42);
        return TRUE;
    }),this);
    g_signal_connect(map,"button-press-event",G_CALLBACK(+[](GtkWidget* w,GdkEventButton* e,gpointer v)->gboolean{
        auto ui=static_cast<Studio*>(v);
        auto& p=ui->a.draft;
        p.x=clamp(e->x/gtk_widget_get_allocated_width(w),0.0,1.0);
        p.y=clamp(e->y/gtk_widget_get_allocated_height(w),0.0,1.0);
        ui->drafts[p.kind]=p;
        gtk_widget_queue_draw(w);
        return TRUE;
    }),this);
}
}
