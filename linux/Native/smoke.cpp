#include "paw.hpp"
#include <X11/extensions/shape.h>
#ifdef PAW_PACKS
#include <glib/gstdio.h>
#endif

namespace paw {
namespace {
void expect(App& a,bool ok,const char* what) {
    if(!ok){a.failed=true;g_printerr("FAIL [%s] %s\n",a.mode.c_str(),what);}
}
// Deterministic GTK logical coordinates, including a left-hand display,
// an offset work area, a dock, a vertical pair and an empty corner.
void monitor_checks(App& a) {
    MonitorPath path;
    expect(a,path.layout({{-1000,0,1000,700},{0,100,1100,750}}) &&
        path.stage.x==-1000 && path.stage.width==2100 && path.seams.size()==1,
        "spanning stage retains negative origins");
    auto missing=path.correction({1590,32});
    expect(a,missing.y>=68 && path.correction({990,360}).x==0,"off-screen corner correction");
    auto travel=[&](bool vertical,bool reverse,double side,double goal) {
        path.reset();
        double peak=0;
        for(int i=0;i<110;++i){
            double line=reverse?1370-7*i:630+7*i;
            Point p=vertical?Point{line,side}:Point{side,line};
            Point cursor=vertical?Point{goal,side}:Point{side,goal};
            peak=min(peak,path.lift(p,cursor,1.+i/60.,true));
        }
        return peak;
    };
    expect(a,travel(true,false,310,1550)<-62 && travel(true,true,500,510)<-62,
           "bidirectional seam hop");
    expect(a,travel(true,false,310,940)==0 && travel(true,false,45,1500)==0,
           "no hop for same display targets or beyond a shared edge");
    expect(a,path.layout({{0,0,1000,958},{0,1000,1000,900}}) &&
        travel(false,false,400,1300)<-62,"stacked monitors with panel gap");
    path.reset();
    path.lift({400,900},{400,1200},1,true);
    path.lift({400,935},{400,1200},1.02,true);
    expect(a,path.lift({400,960},{400,1200},1.08,true)<0 &&
        path.lift({400,960},{400,1200},1.09,false)==0 && !path.tracking,
        "interrupt leap immediately for drag, reset or reduced motion");
    expect(a,!path.layout({{0,0,1100,900},{1100,900,1000,750}}) && path.areas.empty() &&
           !path.layout({{0,0,1100,900}}),"no paths through corner-only or unplugged monitors");
}
void snapshot(App& a,GtkWidget* w,string name) {
    if(!w || !gtk_widget_get_mapped(w)){expect(a,false,"snapshot target not mapped");return;}
    gtk_container_check_resize(GTK_CONTAINER(w));
    int width=gtk_widget_get_allocated_width(w),height=gtk_widget_get_allocated_height(w);
    cairo_surface_t* surface=cairo_image_surface_create(CAIRO_FORMAT_ARGB32,width,height);
    auto cr=cairo_create(surface);
    gtk_widget_draw(w,cr);
    cairo_destroy(cr);
    cairo_surface_flush(surface);
    auto data=cairo_image_surface_get_data(surface);
    int stride=cairo_image_surface_get_stride(surface),visible=0;
    if(data)for(int y=0;y<height;y+=8)for(int x=0;x<width;x+=8)
        if(data[y*stride+x*4+3]>96)++visible;
    expect(a,visible>12,"preview image contains visible pixels");
    auto result=cairo_surface_write_to_png(surface,(a.qa+"/"+name+".png").c_str());
    cairo_surface_destroy(surface);
    expect(a,result==CAIRO_STATUS_SUCCESS,"write studio preview");
}
bool transparent_to_input(GtkWidget* w) {
    if(!w || !gtk_widget_get_mapped(w))return false;
    auto window=gtk_widget_get_window(w);
    if(!gdk_window_get_pass_through(window))return false;
    if(!GDK_IS_X11_WINDOW(window))return true;
    int count=-1,order=0;
    auto areas=XShapeGetRectangles(GDK_WINDOW_XDISPLAY(window),GDK_WINDOW_XID(window),
                                    ShapeInput,&count,&order);
    if(areas)XFree(areas);
    return count==0;
}
bool has_pixels(Plane p) {
    if(!p.pixels || p.stride<4*p.w || p.h<=0)return false;
    for(int y=0;y<p.h;y+=3)for(int x=0;x<p.w;x+=3)if(p.pixels[y*p.stride+4*x+3]>90)return true;
    return false;
}
#ifdef PAW_PACKS
// Smoke starts with the real callback detached. This local fixture uses the
// same worker and GTK prompts but cannot reach a feed, installer or user store.
std::atomic<int> checks{0},downloads{0},stops{0};
int fake_update(int op,int source,int format,int ticket,uint8_t* out,int capacity) {
    if(op==3){++stops;return 0;}
    if(op==4)return 35;
    if(!out || capacity<1024 || format!=2)return -1;
    string data;
    if(op==2){
        ++downloads;
        if(source==2 && ticket==71)
            data=R"({"status":"installed","kind":"companions","source":"github","count":1,"newCount":0,"name":"Dusk fennec","version":"","bytes":1024,"ticket":71})";
        if(source==2 && ticket==72)
            data=R"({"status":"downloaded","kind":"app","source":"github","name":"test.deb","version":"9.0.0","bytes":789,"ticket":72,"path":"/tmp/test.deb"})";
        if(source==2 && ticket==73)data=R"({"status":"error"})";
    }else if(!ticket){
        int n=++checks;
        if(n==1 && op==1 && source==1)
            data=R"({"status":"available","kind":"companions","source":"github","count":1,"newCount":0,"name":"Dusk fennec","version":"","bytes":1024,"ticket":71,"appAvailable":true})";
        if(n==2 && op==6 && source==2)
            data=R"({"status":"available","kind":"app","source":"github","name":"test.deb","version":"9.0.0","bytes":789,"ticket":72})";
        if(n==3 && op==5 && source==2)
            data=R"({"status":"available","kind":"companions","source":"github","count":2,"newCount":1,"name":"Dusk fennec, Moon fox","version":"2","bytes":2048,"ticket":73})";
        if(n==4 && op==5 && source==2)
            data=R"({"status":"current","kind":"companions","source":"github"})";
        if(n>=5)data=R"({"status":"error"})";
    }
    if(data.empty())return -1;
    memcpy(out,data.c_str(),data.size()+1);
    return int(data.size());
}
void update_smoke(App& a,int step) {
    auto& u=a.updates;
    auto& ui=*a.ui;
    using Phase=Updates::Phase;
    auto respond=[&](int response){
        expect(a,u.dialog!=nullptr,"expected a confirmation dialog");
        if(u.dialog)gtk_dialog_response(GTK_DIALOG(u.dialog),response);
    };
    switch(step){
    case 20:{
        expect(a,u.offline && !u.call && !u.timer,"real network disabled from startup");
        expect(a,Updates::region("zh_CN.UTF-8")==1 && Updates::region("en-CN")==1 &&
               Updates::region("zh-Hans-CN")==1 && Updates::region("zh_TW.UTF-8")==2 &&
               Updates::region("zh-Hant-HK")==2 && Updates::region("zh_MO")==2 &&
               Updates::region("zh")==2 && Updates::region("C.UTF-8")==2,"country selects default source");
        string installed="/opt/pawcursor/PawCursor";
        expect(a,Updates::target(installed,true,"debian")==2 && Updates::target(installed,false,"fedora rhel")==3 &&
               Updates::target("/home/test/PawCursor",false,"ubuntu debian")==4,"native package format");
        Settings old;
        old.load(a.qa+"/legacy");
        expect(a,old.check_updates && !old.update_stamp && !old.update_source,"legacy update defaults");
        old.dir=a.qa+"/update-settings";old.update_stamp=1234;old.update_source=2;
        expect(a,!Updates::due(old,1234+86399) && Updates::due(old,1234+86400),"daily cooldown");
        old.check_updates=false;
        expect(a,old.save(),"write update settings");
        Settings loaded;
        loaded.load(old.dir);
        expect(a,!loaded.check_updates && loaded.update_source==2 && loaded.update_stamp==1234 &&
               !Updates::due(loaded,1234+86400),"persist source, disable and timestamp");
        if(a.failed)return;
        u.call=fake_update;u.offline=false;u.package=2;
        u.configure(true,1);
        ui.page=3;ui.view();
        u.check(Updates::Automatic);
        expect(a,u.busy() && !downloads,"automatic check without download");
        break;
    }
    case 21:
        expect(a,u.phase==Phase::Available && u.actual==2 && u.scope==Updates::Companions &&
               u.total==1 && !u.added && u.app_available && !downloads && checks==1,"companions first with app reminder");
        if(a.failed)return;
        snapshot(a,ui.win,"updates");
        snapshot(a,u.dialog,"updates-companions");
        respond(GTK_RESPONSE_CANCEL);
        u.check(Updates::Automatic);
        expect(a,!u.dialog && !u.busy() && checks==1 && !downloads,"decline and suppress daily repeat");
        gtk_button_clicked(GTK_BUTTON(ui.update_companions));
        respond(GTK_RESPONSE_ACCEPT);
        break;
    case 22:
        expect(a,u.phase==Phase::Installed && u.download.empty() && downloads==1 && !u.ticket,
               "companion consent and install without package handoff");
        if(a.failed)return;
        respond(GTK_RESPONSE_CANCEL);
        gtk_combo_box_set_active(GTK_COMBO_BOX(ui.update_list),2);
        u.configure(false,a.prefs.update_source);
        u.check(Updates::Automatic);
        expect(a,!u.timer && !u.busy() && checks==1,"disable daily checks");
        gtk_button_clicked(GTK_BUTTON(ui.update_app));
        break;
    case 23:
        expect(a,u.phase==Phase::Available && u.scope==Updates::Application && checks==2 && downloads==1,
               "manual app check with daily checks off");
        if(a.failed)return;
        snapshot(a,u.dialog,"updates-app");
        respond(GTK_RESPONSE_ACCEPT);
        break;
    case 24:
        expect(a,u.phase==Phase::Retry && downloads==2 && u.download.empty() && !u.ticket,
               "reject application outside private cache");
        if(a.failed)return;
        respond(GTK_RESPONSE_CANCEL);
        gtk_button_clicked(GTK_BUTTON(ui.update_companions));
        break;
    case 25:
        expect(a,u.phase==Phase::Available && u.scope==Updates::Companions && u.total==2 && u.added==1 &&
               checks==3 && downloads==2,"manual companion check includes optional additions");
        if(a.failed)return;
        respond(GTK_RESPONSE_ACCEPT);
        break;
    case 26:
        expect(a,u.phase==Phase::Retry && downloads==3 && !u.ticket,"failed install consumes the offer");
        if(a.failed)return;
        respond(GTK_RESPONSE_ACCEPT);
        break;
    case 27:
        expect(a,u.phase==Phase::Latest && checks==4 && downloads==3,"retry checks before asking again");
        u.configure(true,0);
        a.prefs.update_stamp=0;
        u.check(Updates::Automatic);
        break;
    case 28:
        expect(a,u.phase==Phase::Idle && !u.dialog && checks==5,"background failure stays silent");
        expect(a,a.advance(true) && has_pixels(a.picture.front),"render continues during offline checks");
        gtk_button_clicked(GTK_BUTTON(ui.update_app));
        break;
    case 29:
        expect(a,u.phase==Phase::CheckFailed && !u.dialog && gtk_widget_get_sensitive(ui.update_app),
               "manual failure can retry");
        gtk_button_clicked(GTK_BUTTON(ui.update_app));
        u.cancel();
        break;
    case 30:
        expect(a,!u.busy() && !u.dialog && stops>0 && checks==7 && downloads==3,"cancel request");
        u.call=nullptr;u.offline=true;
        u.configure(true,0);
        a.prefs.update_stamp=0;
        ui.page=0;ui.view();
        if(!a.failed)g_print("PASS daily and manual updates, companion priority, consent, path checks and cancellation\n");
        break;
    }
}
#endif
void legacy_settings(App& a) {
    string dir=a.qa+"/legacy";
    const char* ini="[studio]\nactive=0\nlanguage=4\ndistance=2\nfind_space=1\n"
        "[pets]\nindex=13\nspot=4\nvolume=61\nx=3271\ny=7542\n"
        "[previous]\nkind=1\nindex=22\n"
        "[looks]\n34=1;0;\n77=0;0;0;0;1;0;0;0;0;0;0;0;0;\n";
    expect(a,!g_mkdir_with_parents(dir.c_str(),0700) &&
           g_file_set_contents((dir+"/settings.ini").c_str(),ini,-1,nullptr),"legacy fixture");
    Settings s;
    s.load(dir);
    expect(a,a.res.load_catalog(s) && s.looks.empty(),"invalid partial and transparent looks ignored");
    expect(a,s.current().index==cameo && s.current().spot==4 && s.lang==4 &&
           std::abs(s.current().x-.3271)<.0001 && s.gain[Cats]==61 && s.outline && s.distance==2 &&
           s.find_space && s.has_previous && s.previous.art()==24,"2.2 settings migration");
}
void check_voice(App& a) {
    int before=a.audio.waves();
    gtk_button_clicked(GTK_BUTTON(a.ui->voice));
    expect(a,a.request.action==test_voice && (a.picture.sounds&WavVoice) &&
           a.picture.wav_length>44 && a.audio.waves()==before+1,"selected partner test WAV");
    a.mute();
    int requests=a.audio.requests();
    a.action=test_voice;
    a.advance(true);
    expect(a,!(a.picture.sounds&~StopVoice) && !a.picture.wav_length &&
           a.audio.requests()==requests && !gtk_widget_get_sensitive(a.ui->voice),"mute test and no stale wave");
    a.mute();
}
GtkWidget* find_check(GtkWidget* widget,const char* label) {
    if(GTK_IS_CHECK_BUTTON(widget) && !g_strcmp0(gtk_button_get_label(GTK_BUTTON(widget)),label))
        return widget;
    if(!GTK_IS_CONTAINER(widget))return nullptr;
    auto children=gtk_container_get_children(GTK_CONTAINER(widget));
    GtkWidget* result=nullptr;
    for(auto it=children;it && !result;it=it->next)
        result=find_check(GTK_WIDGET(it->data),label);
    g_list_free(children);
    return result;
}
void run(App& a,int step) {
    auto& ui=*a.ui;
    auto& d=*a.desk;
    switch(step) {
    case 0:
        expect(a,a.preview && a.frames>0 && has_pixels(a.picture.front),"first native preview");
        if(env("PAW_REQUIRE_HIDPI"))
            expect(a,a.request.scale==2 && a.picture.front.w==2*a.request.width,"HiDPI preview");
        expect(a,!a.prefs.find_space && !a.prefs.reduced && a.prefs.distance==0,"private by default");
        expect(a,!d.wayland || !d.can_sample(),"no capture in Wayland or XWayland");
        expect(a,int(a.res.styles.size())==a.res.size(Cats)+38 && a.res.groups.size()>=14,"group and style coverage");
        snapshot(a,ui.win,"partners");
        legacy_settings(a);
        for(int id=0;id<a.res.size(Cats);id++){
            auto& group=a.res.groups[a.res.group_of[id]];
            auto& set=group.lines[a.res.line_of[id]].ids;
            expect(a,std::find(set.begin(),set.end(),id)!=set.end(),"all presets reachable from gallery");
            for(int j=0;j<13;j++)expect(a,*a.move(Pick{Cats,id},j),"animal action label");
        }
        for(int kind=0;kind<4;++kind)for(int mode=0;mode<8;++mode) {
            Pick p{kind};p.choose_spot(mode);
            expect(a,p.choice()==mode && p.spot==(mode==7?-3:mode==6?-2:mode-1),"picker mode mapping");
        }
        ui.select(Cats,panda);
        break;
    case 1:
        // Also exercise a quiet interval after selecting the red panda.
        for(int i=0;i<43;++i){a.timeline.last=now()-.05;a.advance(true);}
        snapshot(a,ui.win,"studio");
        ui.page=1;ui.view();
        ui.pose(3);
        expect(a,a.request.action==4 && a.request.id==panda,"red panda chirp");
        break;
    case 2:
        snapshot(a,ui.win,"actions");
        a.mute();
        expect(a,a.prefs.muted && !gtk_widget_get_sensitive(ui.gain),"global mute");
        a.mute();
        gtk_range_set_value(GTK_RANGE(ui.gain),42);
        expect(a,a.prefs.gain[Cats]==42,"volume");
        a.prefs.toy=3;
        a.inside=true;a.pointer={160,140};a.held=1;a.react(1,0);a.advance(true);
        expect(a,(a.request.flags&LeftHeld) && !(a.request.flags&Drag),"press before movement");
        a.pointer.x+=33;a.advance(true);
        expect(a,(a.request.flags&Drag) && (a.request.flags&LeftHeld),"drag without delay");
        expect(a,a.picture.holding && !d.toy,"only the held toy during drag");
        a.held=0;
        expect(a,a.advance() && !(a.request.flags&(Drag|LeftHeld)),"release at same position");
        expect(a,!a.picture.holding && d.toy==3,"restore the pointer toy on release");
        a.prefs.toy=0;
        ui.page=2;ui.view();
        expect(a,a.res.custom(a.res.root+"toy-3.png",a.qa+"/toy.png"),"custom toy decode");
        a.prefs.toy=1;
        a.inside=true;a.pointer={120,145};
        a.react(1,-120);a.advance(true);
        expect(a,a.request.buttons==1 && a.request.scroll==-120 && d.toy==1,"pointer and wheel");
        break;
    case 3:
        snapshot(a,ui.win,"toys");
        a.prefs.lang=2;
        ui.page=0; ui.build();
        ui.select(Cats,cameo);
        break;
    case 4:
        for(int i=0;i<43;++i){a.timeline.last=now()-.05;a.advance(true);}
        snapshot(a,ui.win,"cameo");
        ui.select(Bubu,22);
        break;
    case 5:
        expect(a,a.request.kind==Bubu && a.request.id==24,"Bubu gallery addresses");
        snapshot(a,ui.win,"bubu");
        ui.select(Balls,15);
        break;
    case 6:
        expect(a,a.request.kind==Balls && a.request.id==40,"five balls");
        snapshot(a,ui.win,"balls");
        a.draft.spot=4; a.draft.x=.28; a.draft.y=.63;
        ui.page=3; ui.view();
        break;
    case 7:
        snapshot(a,ui.win,"settings");
        ui.page=0;ui.select(Duo,0);
        break;
    case 8:
        snapshot(a,ui.win,"duo");
        gtk_button_clicked(GTK_BUTTON(ui.main_button));
        break;
    case 9:
        expect(a,!a.preview && a.prefs.active==Duo && has_pixels(a.picture.front),"apply partner");
        if(d.mini()) {
            snapshot(a,ui.mini,"mini");
            expect(a,!d.watching,"window only input");
        } else {
            expect(a,has_pixels(a.picture.back),"two independent desktop planes");
            if(env("PAW_REQUIRE_HIDPI"))
                expect(a,a.request.scale==2 && a.picture.back.w==int(2*a.picture.back.width),"HiDPI desktop");
            if(d.x11) {
                expect(a,transparent_to_input(d.planes[1]) && transparent_to_input(d.planes[0]),
                       "empty X input shapes for BOTH partners");
                expect(a,d.raw || d.xi<0,"XI2 events");
            }
            if(d.layer) {
                expect(a,transparent_to_input(d.sheet),"transparent Wayland input");
                expect(a,gtk_widget_get_allocated_width(d.sheet)>=d.bounds.width-2,"full layer width");
                snapshot(a,d.sheet,"layer");
            }
            if(d.wayland) {
                d.signal("oops");
                expect(a,!d.bridge,"invalid bridge data");
                d.signal("404,299,0");
                d.signal("422,300,1");
                a.advance(true);
                expect(a,d.bridge && a.request.x==422-d.bounds.x && a.request.buttons==1,
                       "Wayland pointer injection from optional extension");
            }
        }
        a.save();
        {
            Settings loaded;
            loaded.load(a.prefs.dir);
            expect(a,loaded.active==Duo && loaded.has_previous && loaded.gain[Cats]==42 &&
                   loaded.lang==2 && loaded.toy==1,"settings round trip");
            loaded.dir=a.qa+"/placement";
            loaded.slots[Cats].spot=-3;loaded.pointer_policy=12;loaded.keep_clear=false;loaded.slots[Duo].spot=4;
            loaded.distance=2;loaded.find_space=true;loaded.reduced=true;
            expect(a,loaded.save(),"save modes");
            Settings restored;
            restored.load(loaded.dir);
            expect(a,restored.slots[Cats].spot==-3 && restored.pointer_policy==12 && !restored.keep_clear && restored.slots[Duo].spot==4 &&
                   restored.find_space && restored.reduced && restored.distance==2,"restore modes");
        }
        a.pause(true);
        expect(a,!d.watching && !d.bridge && !a.advance(true),"pause removes tracking");
        expect(a,g_source_get_ready_time(a.clock)<0 && !a.picture.front.pixels &&
               !d.masks[0] && !d.masks[1] && !d.masks[2],"pause releases frames and disarms clock");
        a.pause(false);a.back();
        expect(a,g_source_get_ready_time(a.clock)>=0,"resume arms clock");
        break;
    case 10:
        expect(a,a.prefs.active==Cats && a.prefs.previous.kind==Duo,"previous");
        if(d.x11)expect(a,transparent_to_input(d.planes[2]),"pass through toy");
        if(!d.mini()) {
            auto p=a.prefs.slots[Bubu];p.spot=4;p.x=.32;p.y=.68;
            a.prefs.choose(p);a.close();
            expect(a,a.request.spot==4 && !d.watching,"fixed desktop location");
        }
        a.prefs.windowed=true;
        a.close();
        break;
    case 11:
        expect(a,ui.mini && gtk_widget_get_mapped(ui.mini) && (a.request.flags&Stage),"window fallback");
        a.open();
        ui.page=3;ui.select(Cats,panda);
        break;
    case 12:
        snapshot(a,ui.win,"window-settings");
        expect(a,a.frames>18 && a.audio.requests()>0,"native sound playback requested");
        if(env("PAW_REQUIRE_SOUND"))expect(a,a.audio.written()>0,"PCM data reached the sound server");
        for(int k=0;k<4;k++)for(int i=0;i<a.res.size(k);++i){
            a.draft=Pick{k,i};a.reset=true;
            expect(a,a.advance(true) && has_pixels(a.picture.front),"render each selectable partner");
        }
        a.prefs.windowed=false;
        ui.page=3;ui.select(Cats,panda);
        break;
    case 13:
        snapshot(a,ui.win,"smart");
        if(!d.mini()){a.draft.spot=-3;ui.view();}
        break;
    case 14: {
        if(!d.mini()) {
            snapshot(a,ui.win,"classic");
            d.classify_cursor("vertical-text");
            expect(a,d.named_cursor && d.text_cursor && !d.precision_cursor,"vertical text cursor");
            for(auto name:{"crosshair","bottom_right_corner","ew-resize","sb_v_double_arrow"}) {
                d.classify_cursor(name);
                expect(a,!d.text_cursor && d.precision_cursor,"precision cursor");
            }
            d.classify_cursor("left_ptr");
            expect(a,d.named_cursor && !d.text_cursor && !d.precision_cursor,"arrow cursor");
            d.classify_cursor("");
            expect(a,!d.named_cursor && !d.text_cursor && !d.precision_cursor,"unnamed cursor");
            auto clearance=find_check(ui.win,a.word("keepClear"));
            expect(a,clearance && gtk_toggle_button_get_active(GTK_TOGGLE_BUTTON(clearance)) &&
                   a.prefs.pointer_policy==4,"classic pointer defaults");
            if(clearance) {
                gtk_button_clicked(GTK_BUTTON(clearance));
                expect(a,!a.prefs.keep_clear && a.prefs.pointer_policy==4,"classic clearance switch");
                gtk_button_clicked(GTK_BUTTON(clearance));
            }
            auto drag=find_check(ui.win,a.word("dragGuard"));
            auto mark=find_check(ui.win,a.word("markClick"));
            expect(a,drag && mark && gtk_toggle_button_get_active(GTK_TOGGLE_BUTTON(drag)) &&
                   gtk_toggle_button_get_active(GTK_TOGGLE_BUTTON(mark)),"classic default interaction guards");
            if(drag && mark){
                gtk_button_clicked(GTK_BUTTON(drag));
                gtk_button_clicked(GTK_BUTTON(mark));
                expect(a,a.prefs.pointer_policy==13,"classic guard and marker controls");
                gtk_button_clicked(GTK_BUTTON(mark));
                gtk_button_clicked(GTK_BUTTON(drag));
                expect(a,a.prefs.pointer_policy==4 && a.prefs.keep_clear,"classic controls restored");
            }
            int x=0,y=0;
            if(gtk_widget_get_allocated_height(ui.win)>=660)
                expect(a,gtk_widget_translate_coordinates(ui.main_button,ui.win,0,0,&x,&y) &&
                       y+gtk_widget_get_allocated_height(ui.main_button)<=gtk_widget_get_allocated_height(ui.win),
                       "classic leaves the apply button in view");
        }
        ui.page=0;ui.section=1;ui.select(Cats,34);
        auto initial=ui.current_look(),changed=initial;
        changed[0]=a.res.styles.at(34).patterns.at(1);
        changed[1]=1;changed[4]=int32_t(0xff36ab83);changed[12]=int32_t(0xffc28ad8);
        ui.edit(changed);
        expect(a,(a.request.flags&HasLook) && a.request.look[0]==changed &&
               !a.prefs.looks.count(34),"draft hamster pattern and long hair");
        ui.restore(false);
        expect(a,ui.current_look()==initial && !(a.request.flags&HasLook),"undo back to native pattern");
        ui.restore(true);
        expect(a,ui.current_look()==changed,"redo look");
        check_voice(a);
        break;
    }
    case 15:
        snapshot(a,ui.win,"hamster");
        a.close(false);
        expect(a,!a.prefs.looks.count(34),"cancel look");
        a.open();ui.section=2;ui.select(Cats,75);
        break;
    case 16: {
        ui.section=2;
        auto v=ui.current_look();
        v[2]=3;v[3]=1;v[10]=int32_t(0xffce5b41);v[11]=int32_t(0xff45858d);
        a.outline=false;
        ui.edit(v);
        expect(a,a.request.look[0]==v && (a.request.flags&NoOutline) &&
               a.prefs.outline && a.prefs.looks.empty(),"clothes and outline preview");
        check_voice(a);
        break;
    }
    case 17: {
        snapshot(a,ui.win,"accessories");
        ui.section=0;ui.select(Balls,0);
        auto one=ui.current_look();
        one[4]=int32_t(0xff14788a);one[3]=2;
        ui.edit(one);
        ui.select(Balls,4);
        auto five=ui.current_look();
        five[2]=1;
        ui.edit(five);
        ui.select(Balls,15);
        a.advance(true);
        expect(a,a.request.id==40 && (a.request.flags&HasLook) && a.request.look[0]==one &&
               a.request.look[1]==Look{} && a.request.look[4]==five,"independent styles on five-ball stage");
        ui.select(Bubu,22);
        auto bubu=ui.current_look();
        bubu[0]=7;bubu[12]=int32_t(0xff66aabb);
        ui.edit(bubu);
        expect(a,a.fitting.count(280) && a.request.look[0]==bubu && a.request.look[4]==Look{},"Bubu artwork id");
        ui.select(Cats,80);
        ui.page=1;ui.view();
        check_voice(a);
        break;
    }
    case 18: {
        snapshot(a,ui.win,"duck-actions");
        ui.page=0;ui.select(Cats,75);
        a.close(true);
        a.save();
        Settings loaded;
        loaded.load(a.prefs.dir);
        expect(a,a.res.load_catalog(loaded) && loaded.looks.size()==4 && loaded.looks==a.prefs.looks &&
               !loaded.outline && loaded.current().art()==75,"apply and reload all edited looks");
        a.open();ui.page=0;ui.select(Cats,88);
        break;
    }
    case 19:
        snapshot(a,ui.win,"crow");
        g_print("Native check %s: x11=%d wayland=%d layer=%d frames=%d audio=%d/%d\n",
            a.failed?"FAILED":"passed",d.x11,d.wayland,d.layer,a.frames,a.audio.written(),a.audio.requests());
        break;
    }
}
#ifdef PAW_PACKS
// Exercise the real watcher between GTK frames. Only move fixtures installed
// by this test into its initially empty private Companions directory.
struct PackSmoke {
    App& a;
    const string fixtures,moon="paw.moon-fox",fennec="paw.fennec-dune";
    const string black="stock.slot-0",shelf="stock.slot-256";
    struct Portrait {
        Look look;
        string name,hash;
        bool operator==(const Portrait& other) const {
            return look==other.look && name==other.name && hash==other.hash;
        }
        bool revised(const Portrait& base) const {
            return look[2]==2 && look!=base.look && name==base.name && hash!=base.hash;
        }
    };
    Portrait cat_base{},bubu_base{},cat_hat{},bubu_hat{};
    string folder,first_voice,second_voice,first_name;
    int phase=0,waiting=-1;
    double deadline=now()+25;
    Look moon_look{},dune_look{};
    Settings offline;
    explicit PackSmoke(App& app):a(app),fixtures(g_getenv("PAWCURSOR_PACK_TEST_DIR")){}
    string path(const string& key) const {return folder+"/"+key+".paw";}
    Portrait inspect(int kind) const {
        Pick p{kind,0};
        auto image=a.res.thumb(p);
        auto bytes=gdk_pixbuf_read_pixels(image);
        auto digest=g_checksum_new(G_CHECKSUM_SHA256);
        int row=gdk_pixbuf_get_width(image)*gdk_pixbuf_get_n_channels(image);
        for(int y=0;y<gdk_pixbuf_get_height(image);y++)
            g_checksum_update(digest,bytes+y*gdk_pixbuf_get_rowstride(image),row);
        string hash=g_checksum_get_string(digest);
        g_checksum_free(digest);
        return {a.res.styles.at(p.style_id()).original,a.name(p),hash};
    }
    bool install(const string& key,bool second=false) {
        string error;
        auto group=key==black || key==shelf?"/stock/":second?"/packs-v2/":"/packs/";
        bool ok=a.import_pack(fixtures+group+key+".paw",error);
        if(!ok)g_printerr("Import failed: %s\n",error.c_str());
        expect(a,ok && a.preview_key==key,"signed companion import");
        return !a.failed;
    }
    void toggle(const string& key,bool present) {
        string src=path(key),dst=src+".disabled";
        if(present)std::swap(src,dst);
        expect(a,!g_file_test(dst.c_str(),G_FILE_TEST_EXISTS) && !g_rename(src.c_str(),dst.c_str()),
               "temporarily move the installed fixture");
    }
    void report(const char* reason,int id) const {
        auto canvas=a.ui->canvas;
        g_print("Pack smoke %s phase=%d expected=%d draft=%d request=%d action=%d frame=%d "
                "reset=%d mapped=%d canvas=%dx%d volume=%d sounds=%d wav=%d\n",
                reason,phase,id,a.draft.index,a.request.id,a.request.action,a.frames,a.reset,
                canvas && gtk_widget_get_mapped(canvas),canvas?gtk_widget_get_allocated_width(canvas):0,
                canvas?gtk_widget_get_allocated_height(canvas):0,a.request.volume,a.picture.sounds,a.picture.wav_length);
    }
    bool ready(int id,int kind=Cats) {
        // Publishing a catalog calls restart() and rebuilds the GTK canvas.
        // The 150 ms smoke timer can run before GTK allocates that new widget.
        // Wait for a real post-reset frame, never retry a click or an assertion.
        auto canvas=a.ui->canvas;
        if(a.reset || !canvas || !gtk_widget_get_mapped(canvas) ||
           min(gtk_widget_get_allocated_width(canvas),gtk_widget_get_allocated_height(canvas))<80){
            if(waiting!=phase){waiting=phase;report("waiting for preview",id);}
            return false;
        }
        bool valid=a.preview && a.draft.kind==kind && a.draft.index==id &&
                   a.request.kind==kind && a.request.id==Pick{kind,id}.art() &&
                   (a.request.flags&Stage) && a.picture.front.pixels;
        if(!valid)report("wrong preview",id);
        expect(a,valid,"post-update frame has the selected companion");
        return valid;
    }
    bool voice(int id) {
        int frame=a.frames,waves=a.audio.waves();
        a.test_wave_hash.clear();
        gtk_button_clicked(GTK_BUTTON(a.ui->voice));
        bool valid=a.frames==frame+1 && a.request.action==test_voice && a.request.id==id &&
                   a.request.volume>0 && has_pixels(a.picture.front) && (a.picture.sounds&WavVoice) &&
                   a.picture.wav_length>44 && a.test_wave_hash.size()==64 && a.audio.waves()==waves+1;
        if(!valid)report("failed voice frame",id);
        else g_print("Pack smoke phase=%d id=%d frame=%d wav=%d sha256=%s\n",
                     phase,id,a.frames,a.picture.wav_length,a.test_wave_hash.c_str());
        expect(a,valid,"added companion rendering and WAV");
        return valid;
    }
    bool advance() {
        if(now()>deadline){
            report("timed out",a.res.packs.id(phase==1?moon:fennec));
            expect(a,false,"companion watcher deadline");
        }
        if(a.failed)return false;
        auto& ui=*a.ui;
        auto& prefs=a.prefs;
        int m=a.res.packs.id(moon),f=a.res.packs.id(fennec);
        switch(phase){
        case 0:
            expect(a,a.pack_call(4,"",folder)==1 && g_path_is_absolute(folder.c_str()) &&
                   a.res.packs.keys.empty() && !g_file_test(path(moon).c_str(),G_FILE_TEST_EXISTS) &&
                   !g_file_test(path(fennec).c_str(),G_FILE_TEST_EXISTS),"isolated smoke pack folder");
            if(a.failed || !install(moon))return false;
            break;
        case 1:
            if(m<0 || !a.preview_key.empty() || !ready(m))return !a.failed;
            expect(a,m==89 && a.preview && a.draft.index==m && prefs.current().index==75,
                   "import previews without switching desktop partner");
            moon_look=ui.current_look();
            moon_look[2]=2;
            ui.edit(moon_look);
            expect(a,a.request.id==m && a.request.look[0]==moon_look,"edit added companion");
            a.close(true);
            a.save();
            if(a.failed || !install(fennec))return false;
            break;
        case 2:
            if(f<0 || !a.preview_key.empty() || !ready(f))return !a.failed;
            expect(a,f==89 && m==90 && prefs.current().index==m && prefs.selected_pack==moon &&
                   prefs.looks.count(m) && prefs.looks.at(m)==moon_look && !prefs.looks.count(f) &&
                   a.draft.index==f,"stable selection and clothing after insertion");
            if(a.failed)return false;
            first_name=a.name(a.draft);
            if(!voice(f))return false;
            first_voice=a.test_wave_hash;
            snapshot(a,ui.win,"pack-v1");
            ui.detail=false;ui.gallery_page=1;ui.view();
            expect(a,ui.gallery_page==1,"second companion gallery page");
            snapshot(a,ui.win,"pack-gallery");
            ui.select(Cats,f);
            dune_look=ui.current_look();
            dune_look[2]=3;
            ui.edit(dune_look);
            ui.restore(false);
            expect(a,ui.current_look()!=dune_look,"added companion undo");
            ui.restore(true);
            expect(a,ui.current_look()==dune_look,"added companion redo");
            a.close(true);a.save();
            if(a.failed || !install(fennec,true))return false;
            break;
        case 3:
            if(f<0 || !a.preview_key.empty() || first_name==a.name(Pick{Cats,f}) || !ready(f))return !a.failed;
            expect(a,prefs.current().index==f && prefs.selected_pack==fennec && a.draft.index==f &&
                   ui.current_look()==dune_look && prefs.has_previous && prefs.previous.index==m,
                   "same-key replacement preserved selection, outfit and previous");
            if(a.failed || !voice(f))return false;
            second_voice=a.test_wave_hash;
            expect(a,first_voice!=second_voice && a.request.look[0]==dune_look,"updated WAV and old outfit");
            snapshot(a,ui.win,"pack-v2");
            if(a.failed)return false;
            toggle(fennec,false);
            break;
        case 4:
            if(f>=0)return true;
            expect(a,m==89 && prefs.current().index==0 && prefs.selected_pack==fennec &&
                   prefs.looks.count(m) && prefs.looks.at(m)==moon_look && prefs.previous.index==m,
                   "removal did not substitute the occupant of a recycled index");
            a.save();
            offline.load(prefs.dir);a.res.bind(offline);
            expect(a,offline.selected_pack==fennec && offline.current().index==0,"remember missing pack");
            toggle(fennec,true);
            break;
        case 5:
            if(f<0 || !ready(f))return !a.failed;
            a.res.bind(offline);
            expect(a,offline.current().index==f && prefs.current().index==f &&
                   offline.looks==prefs.looks && ui.current_look()==dune_look,"reinstall restored saved outfit");
            if(a.failed || !voice(f))return false;
            expect(a,a.test_wave_hash==second_voice,"reinstalled voice");
            toggle(moon,false);
            break;
        case 6:
            if(m>=0)return true;
            expect(a,!prefs.has_previous && prefs.previous_pack==moon,"hide missing previous companion");
            toggle(moon,true);
            break;
        case 7:
            if(m<0)return true;
            expect(a,prefs.has_previous && prefs.previous.index==m && prefs.looks.count(m) &&
                   prefs.looks.at(m)==moon_look,"restored previous companion and look");
            if(!a.failed)g_print("PASS native pack import, preview, pagination, reorder, clothes, hot WAV replacement and reinstall\n");
            cat_base=inspect(Cats);bubu_base=inspect(Bubu);
            expect(a,!prefs.looks.count(0) && !prefs.looks.count(256) &&
                   !a.res.stock_views[0] && !a.res.stock_views[256],"unmodified stock presets");
            if(a.failed || !install(black))return false;
            break;
        case 8:
            if(!a.preview_key.empty() || !ready(0))return !a.failed;
            cat_hat=inspect(Cats);
            expect(a,a.res.stock_views[0] && cat_hat.revised(cat_base) && inspect(Bubu)==bubu_base &&
                   ui.current_look()==cat_hat.look && !(a.request.flags&HasLook) && has_pixels(a.picture.front) &&
                   f==89 && m==90 && a.res.size(Cats)==91 && prefs.current().index==f,
                   "stock cat preview changed without occupying or switching slots");
            if(a.failed)return false;
            snapshot(a,ui.win,"stock-cat");
            if(a.failed || !install(shelf))return false;
            break;
        case 9:
            if(!a.preview_key.empty() || !ready(0,Bubu))return !a.failed;
            bubu_hat=inspect(Bubu);
            expect(a,a.res.stock_views[256] && bubu_hat.revised(bubu_base) && inspect(Cats)==cat_hat &&
                   ui.current_look()==bubu_hat.look && !(a.request.flags&HasLook) && has_pixels(a.picture.front) &&
                   a.res.size(Cats)==91 && prefs.selected_pack==fennec && prefs.current().index==f,
                   "revised Bubu and cat coexist alongside external companions");
            if(a.failed)return false;
            snapshot(a,ui.win,"stock-bubu");
            toggle(black,false);
            break;
        case 10:
            if(a.res.stock_views[0] || !ready(0,Bubu))return !a.failed;
            expect(a,inspect(Cats)==cat_base && inspect(Bubu)==bubu_hat &&
                   !prefs.looks.count(0) && !prefs.looks.count(256),"selective stock thumbnail rollback");
            if(a.failed)return false;
            // Explicitly wear the same outfit as the next revision. Saving
            // and reloading while it matches must preserve that choice.
            ui.select(Cats,0);
            ui.edit(cat_hat.look);
            ui.select(Cats,f);
            a.close(true);a.save();a.open();ui.select(Cats,0);
            expect(a,prefs.looks.count(0) && prefs.looks.at(0)==cat_hat.look,"saved custom stock look");
            toggle(black,true);
            break;
        case 11:
            if(!a.res.stock_views[0] || !ready(0))return !a.failed;
            a.save();offline.load(prefs.dir);a.res.bind(offline);
            expect(a,inspect(Cats)==cat_hat && inspect(Bubu)==bubu_hat && offline.looks.count(0) &&
                   offline.looks.at(0)==cat_hat.look && (a.request.flags&HasLook) && a.request.look[0]==cat_hat.look,
                   "matching default did not erase a chosen outfit");
            if(a.failed)return false;
            toggle(black,false);toggle(shelf,false);
            break;
        case 12:
            if(a.res.stock_views[0] || a.res.stock_views[256] || !ready(0))return !a.failed;
            expect(a,inspect(Cats)==cat_base && inspect(Bubu)==bubu_base && ui.current_look()==cat_hat.look &&
                   (a.request.flags&HasLook) && a.request.look[0]==cat_hat.look && prefs.selected_pack==fennec &&
                   f==89 && m==90 && a.res.size(Cats)==91 && prefs.current().index==f,
                   "restored base images and retained chosen stock outfit and external IDs");
            if(a.failed)return false;
            ui.edit(cat_base.look);
            expect(a,!(a.request.flags&HasLook) && !a.fitting.count(0),"stock reset follows the current default");
            ui.select(Cats,f);
            break;
        case 13:
            if(!ready(f))return !a.failed;
            if(!voice(f))return false;
            expect(a,a.test_wave_hash==second_voice && ui.current_look()==dune_look &&
                   prefs.has_previous && prefs.previous.index==m && prefs.looks.count(m) &&
                   prefs.looks.at(m)==moon_look,"stock reload preserved external audio, outfits and history");
            if(!a.failed)g_print("PASS stock cat and Bubu revisions, original thumbnail recovery and explicit outfits\n");
            return false;
        }
        ++phase;
        return !a.failed;
    }
};
#endif
// Schedule the next capture from the end of each step. A periodic timer
// can be due again before GTK has allocated newly selected controls.
gboolean next_capture(gpointer data) {
    auto& a=*static_cast<App*>(data);
    static int step=0;
#ifdef PAW_PACKS
    constexpr int last=30;
    if(step<=19)run(a,step++);
    else if(!a.updates.busy())update_smoke(a,step++);
    if(!a.failed && step>last && env("PAWCURSOR_PACK_TEST_DIR")){
        g_timeout_add_full(G_PRIORITY_DEFAULT,150,[](gpointer data)->gboolean{
            auto& check=*static_cast<PackSmoke*>(data);
            if(check.advance())return G_SOURCE_CONTINUE;
            check.a.quit();
            return G_SOURCE_REMOVE;
        },new PackSmoke(a),[](gpointer data){delete static_cast<PackSmoke*>(data);});
        return G_SOURCE_REMOVE;
    }
#else
    constexpr int last=19;
    run(a,step++);
#endif
    if(a.failed || step>last)a.quit();
    else g_timeout_add(360,next_capture,data);
    return G_SOURCE_REMOVE;
}
}
void App::smoke() {
    monitor_checks(*this);
    prefs=Settings{};
#ifdef PAW_PACKS
    res.bind(prefs);
#endif
    prefs.lang=0;
    prefs.dir=qa+"/settings";
#ifdef PAW_PACKS
    expect(*this,home.verify(),"native Studio window");
    expect(*this,ui->verify_autostart(),"isolated sign-in setting");
#endif
    open();
    g_timeout_add(360,next_capture,this);
}
}
