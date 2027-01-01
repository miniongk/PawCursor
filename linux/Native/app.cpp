#include "paw.hpp"
#include <glib-unix.h>
#include <dlfcn.h>
#include <cstdio>
#include <csignal>

namespace paw {
namespace {
constexpr const char* app_id="io.github.miniongk.PawCursor";
bool has_owner(GDBusConnection* bus,const char* name) {
    gboolean active=FALSE;
    if(bus) {
        auto owner=g_dbus_connection_call_sync(bus,"org.freedesktop.DBus","/org/freedesktop/DBus",
            "org.freedesktop.DBus","NameHasOwner",g_variant_new("(s)",name),
            G_VARIANT_TYPE("(b)"),G_DBUS_CALL_FLAGS_NO_AUTO_START,300,nullptr,nullptr);
        if(owner){g_variant_get(owner,"(b)",&active);g_variant_unref(owner);}
    }
    return active;
}
constexpr const char* help=
    "PawCursor " PAW_VERSION "\n"
    "  pawcursor [--studio | --desktop | --previous | --pause | --resume |\n"
    "             --toggle | --mute | --status | --quit | --version | --help]\n"
    "Open the studio again with the application launcher or pawcursor --studio.\n"
    "Use --desktop to start your selected partner without opening the studio.\n";
// This source is attached once. A negative deadline leaves it asleep until
// a GTK, X11 or D-Bus event schedules work, without allocating a timer/frame.
GSourceFuncs clock_functions{nullptr,nullptr,
    [](GSource*,GSourceFunc callback,gpointer data)->gboolean{return callback(data);},
    nullptr,nullptr,nullptr};
gboolean tick(gpointer data) {
    auto& a=*static_cast<App*>(data);
    g_source_set_ready_time(a.clock,-1);
    a.last_wake=g_get_monotonic_time();
    if(a.measuring)++a.wakes;
    // Xlib may already have dequeued events from the fd while waiting for
    // a synchronous reply. Its normal fd watcher handles all other events.
    if(a.desk->xd && XEventsQueued(a.desk->xd,QueuedAlready))a.desk->pump_x11();
    if(a.failed || a.suspended())return G_SOURCE_CONTINUE;
#ifdef PAW_PACKS
    if(!a.home.visible && !a.home.parked && now()>=a.pack_at && a.scene_visible()){
        a.pack_at=now()+.5;
        a.poll_packs();
    }
    if(!a.home.visible)a.advance();
    if(!a.failed)a.home.poll();
#else
    a.advance();
#endif
    a.schedule();
    return G_SOURCE_CONTINUE;
}
void tray_show(GtkStatusIcon*,gpointer data){static_cast<App*>(data)->open();}
void tray_popup(GtkStatusIcon* tray,guint n,guint time,gpointer data) {
    auto& a=*static_cast<App*>(data);
    gtk_menu_popup(GTK_MENU(a.tray_menu),nullptr,nullptr,gtk_status_icon_position_menu,tray,n,time);
}
}

bool drawable(GtkWidget* widget) {
    if(!widget || !gtk_widget_get_mapped(widget))return false;
    auto window=gtk_widget_get_window(gtk_widget_get_toplevel(widget));
    return window && !(gdk_window_get_state(window)&(GDK_WINDOW_STATE_ICONIFIED|GDK_WINDOW_STATE_WITHDRAWN));
}
void App::watch_window(GtkWidget* window) {
    auto changed=+[](GtkWidget*,gpointer data){static_cast<App*>(data)->wake();};
    g_signal_connect(window,"map",G_CALLBACK(changed),this);
    g_signal_connect(window,"unmap",G_CALLBACK(changed),this);
    g_signal_connect(window,"window-state-event",G_CALLBACK(+[](GtkWidget*,GdkEventWindowState*,gpointer data)->gboolean{
        static_cast<App*>(data)->wake();
        return FALSE;
    }),this);
}
bool App::suspended() const {
#ifdef PAW_PACKS
    return home.locked || home.sleeping;
#else
    return false;
#endif
}
bool App::scene_visible() const {
    if(preview)return drawable(ui->canvas);
    return !prefs.paused && (!desk->mini() || drawable(ui->mini_canvas));
}
void App::wake(bool motion) {
    if(!clock)return;
    bool sleeping=suspended() || (!preview && prefs.paused
#ifdef PAW_PACKS
        && !home.visible
#endif
    );
    if(sleeping || failed){g_source_set_ready_time(clock,-1);return;}
    // Coalesce a burst of motion into one sample at the active frame rate.
    gint64 due=motion?last_wake+15000:0;
    auto current=g_source_get_ready_time(clock);
    if(current<0 || due<current)g_source_set_ready_time(clock,due);
}
void App::schedule() {
    if(!clock || failed || suspended())return;
    gint64 stamp=g_get_monotonic_time(),due=-1;
    auto include=[&](gint64 at){if(due<0 || at<due)due=at;};
#ifdef PAW_PACKS
    if(!home.failed && !testing && (!prefs.paused || (home.visible && drawable(home.canvas))))
        include(gint64(home.pulse_at*1e6));
    if(home.visible) {
        if(!home.choosing && drawable(home.canvas))include(gint64(home.tick_at*1e6));
    } else
#endif
    if(scene_visible()) {
#ifdef PAW_PACKS
        // The managed catalog cannot publish while Studio is browsing.
        if(!home.parked)include(gint64(pack_at*1e6));
#endif
        auto wait=paw_host_wait_us(&timeline,stamp/1e6,picture.rest);
        if(!preview && !desk->mini() && desk->x11 && (!desk->bridge || desk->bridge_mask<0)){
            // XI2 wakes a resting scene on the first motion. Retain the
            // polling fallback when the server only supports queries.
            if(desk->raw)desk->listen(picture.rest>0 && stamp/1e6-desk->last_motion>.15);
            if(picture.rest && !desk->raw_motion)wait=min(wait,16667);
        }
        // A temporarily missing output must not spin on an expired clock.
        include(stamp+(output_unavailable?100000:wait));
    }
    g_source_set_ready_time(clock,due);
}

void App::save() {
    if(save_id) {g_source_remove(save_id);save_id=0;}
    if(!prefs.save() && !save_error) {
        g_warning("Unable to save PawCursor preferences to %s",prefs.dir.c_str());
        save_error=true;
    }
}
void App::change() {
    if(!save_id)save_id=g_timeout_add(450,[](gpointer p)->gboolean{
        auto a=static_cast<App*>(p);
        a->save_id=0;
        a->save();
        return G_SOURCE_REMOVE;
    },this);
}
void App::restart() {
    picture={}; request={};
    pressed=wheel=action=held=down=0;
    drag=inside=false;
    reset=true;
    timeline={};
    audio.stop();
    desk->accessory({},0);
    wake();
}
void App::react(int buttons,int scroll) {
    pressed|=buttons;
    if(scroll && now()-last_wheel>.044) {wheel=scroll;last_wheel=now();}
    if(buttons || scroll)wake(true);
}
bool App::advance(bool force) {
    if(suspended() || (!preview && prefs.paused))return false;
    output_unavailable=true;
    double t=now();
    const bool stage=preview || desk->mini();
    auto p=preview?draft:prefs.current();
    auto area=preview?ui->canvas:ui->mini_canvas;
    int w,h,scale;
    Point xy=pointer;
    int buttons=held;
    if(stage) {
        if(!drawable(area))return false;
        w=gtk_widget_get_allocated_width(area);
        h=gtk_widget_get_allocated_height(area);
        scale=gtk_widget_get_scale_factor(area);
        if(min(w,h)<80)return false;
        // A maximised companion window still uses a bounded Skia surface.
        int factor=max(1,int(ceil(max(w/1500.0,h/1200.0))));
        w=max(80,w/factor); h=max(80,h/factor);
        xy.x/=factor; xy.y/=factor;
        scale=clamp(scale,1,w*h>990000?1:2);
    } else {
        desk->track(p.spot<0);
        if(!desk->sample(p,xy,buttons,last_monitor))return false;
        if(old.x!=xy.x || old.y!=xy.y)desk->last_motion=t;
        w=desk->bounds.width;
        h=desk->bounds.height;
        scale=desk->scale;
        if(menu_open)buttons=0;
        if(!reset && !menu_open && (!desk->raw || (desk->bridge && desk->bridge_mask<0)))
            react(buttons&~down,0);
    }
    output_unavailable=false;
    const bool changed=down!=buttons;
    if((buttons&1) && (!(down&1) || reset))anchor=xy;
    if(!(buttons&1))drag=false;
    else if(hypot(xy.x-anchor.x,xy.y-anchor.y)>8)drag=true;
    down=buttons;
    bool reduce=prefs.reduced && !preview;
    bool grab=drag && prefs.yarn && p.kind==Cats && !reduce;
    bool sample=!stage && !testing && prefs.find_space && !reduce && p.spot==-1 && desk->can_sample();
    int id=p.kind==Cats?prefs.toy:0;
    int flags=(stage?Stage:0)|(reset?Reset:0)|((!stage||inside)?Inside:0)|
              (grab?Grab:0)|(prefs.play?ToyPlay:0)|(drag?Drag:0)|(reduce?Reduced:0)|
              (!stage && !desk->pointer_valid?NoPointer:0)|(menu_open?MenuOpen:0)|
              ((buttons&1)?LeftHeld:0)|(prefs.distance*DistanceBit)|(sample?SampleSpace:0);
    if(!stage && (p.spot==-3 || (p.spot==-1 && p.kind==Cats && prefs.yarn && (buttons&1)))) {
        flags|=prefs.pointer_policy*PointerPolicy;
        if(!prefs.keep_clear)flags|=AllowOverlap;
        if(prefs.yarn)flags|=YarnEnabled;
        // X11 positions are relative to the work area, excluding panels.
        if(desk->pointer_valid && !desk->wayland && (xy.x<0 || xy.y<0 || xy.x>=w || xy.y>=h))
            flags|=ReservedArea;
        if(desk->wayland || desk->cursor_event<0 || !desk->named_cursor)flags|=ShapeUnavailable;
        else if(desk->text_cursor)flags|=TextPointer;
        else if(desk->precision_cursor)flags|=Precision;
    }
    constexpr int input_flags=Inside|Drag|NoPointer|MenuOpen|LeftHeld|Precision|TextPointer|ReservedArea|ShapeUnavailable;
    bool urgent=force || reset || changed || pressed || wheel || action || old.x!=xy.x || old.y!=xy.y ||
        request.width!=w || request.height!=h || request.scale!=scale || ((request.flags^flags)&input_flags);
    double dt=paw_host_tick(&timeline,t,picture.rest,urgent);
    if(!dt)return false;
    old=xy;
    auto& q=request;
    q=Tick{double(w),double(h),double(scale),xy.x,xy.y,dt,
           p.x*w,p.y*h,p.kind,p.art(),p.size,stage?-1:p.spot,flags,pressed,wheel,action,id,
           prefs.muted?0:prefs.gain[p.kind],last_monitor,desk->bounds.x,desk->bounds.y,desk->focus_id};
    if(!(preview?outline:prefs.outline))q.flags|=NoOutline;
#ifdef PAW_PACKS
    if(stage&&(!preview||ui->page==3))q.flags|=1<<25; // Local desktop or settings preview.
#endif
    const auto& looks=preview?fitting:prefs.looks;
    // On the shared stage the five solo styles occupy independent slots.
    // Keep unedited members zeroed so their original pigments are used.
    for(int i=0;i<(p.band()?5:1);i++){
        int style=p.band()?Pick{Balls,i}.style_id():p.style_id();
        if(auto it=looks.find(style);it!=looks.end()){
            q.look[i]=it->second;
            q.flags|=HasLook;
        }
#ifdef PAW_PACKS
        // HasLook applies to the whole group. Another member's custom style
        // must not replace a revised solo default with an all-zero look.
        else if(p.band() && res.stock_views[style])q.look[i]=res.styles.at(style).original;
#endif
    }
    auto& f=picture;
    auto begin=measuring?g_get_monotonic_time():0;
    if(paw_host_render(step,&q,&f) || !f.front.pixels) {
        picture={};
        failed=true;
        g_warning("PawCursor could not draw the selected partner.");
        quit();
        return false;
    }
    if(measuring)scene_us+=g_get_monotonic_time()-begin;
    ++frames;
    action=pressed=wheel=0;
    reset=false;
    audio.play(f.sounds,q.volume,f.wav,f.wav_length);
#ifdef PAW_PACKS
    if(testing && q.action==test_voice && f.wav && f.wav_length>44 && f.wav_length<=4004096)
        test_wave_hash=take(g_compute_checksum_for_data(G_CHECKSUM_SHA256,f.wav,f.wav_length));
#endif
    // The managed renderer can recycle the clip on its next call.
    picture.wav=nullptr;
    bool can_point=stage?inside:(desk->pointer_valid && f.alpha>0 && !menu_open);
    // The rendered pet already carries its own toy during the drag.
    desk->accessory(xy,can_point && !f.holding ? id : 0);
    if(stage)gtk_widget_queue_draw(area);
    else desk->present();
    return true;
}
void App::open() {
#ifdef PAW_PACKS
    if(!testing&&!preview&&!home.failed){home.present();return;}
    editor();
}
void App::editor() {
    if(home.visible)home.park();
#endif
    if(!preview) {
        desk->hide();
        preview=true;
        restart();
        draft=prefs.current();
        fitting=prefs.looks;
        outline=prefs.outline;
        ui->undo.clear();
        ui->redo.clear();
        ui->section=0;
        ui->detail=false;
        ui->drafts=prefs.slots;
#ifdef PAW_PACKS
        ui->draft_pack=prefs.selected_pack;
        ui->locate(draft.kind,draft.index);
#endif
        ui->build();
    }
    gtk_window_present(GTK_WINDOW(ui->win));
}
void App::close(bool apply) {
#ifdef PAW_PACKS
    if(home.visible){home.request_close();return;}
    preview_key.clear();
#endif
    if(apply && preview) {
        prefs.choose(draft);
        prefs.looks=fitting;
        prefs.outline=outline;
        prefs.paused=false;
        change();
    }
    if(ui->win)gtk_widget_hide(ui->win);
    preview=false;
    restart();
    desk->hide();
    desk->describe();
#ifdef PAW_PACKS
    if(home.parked){home.present(true);menu();return;}
#endif
    if(!prefs.paused) {
        if(desk->mini())ui->show_mini();
        advance(true);
    }
    menu();
}
void App::pause(bool value) {
    prefs.paused=value;
    change();
#ifdef PAW_PACKS
    if(value)home.suspend();
    else home.pulse_at=0;
    if(home.visible){home.sync();menu();return;}
#endif
    if(!preview)close();
    else {ui->title_text();menu();}
}
void App::mute() {
    prefs.muted=!prefs.muted;
    if(prefs.muted)audio.stop();
    change();
    if(preview)ui->refresh_volume();
#ifdef PAW_PACKS
    if(home.visible)home.sync();
#endif
    menu();
}
void App::back() {
    if(!prefs.has_previous)return;
    Pick previous=prefs.previous;
    prefs.choose(previous);
    prefs.paused=false;
    change();
    close();
}
void App::quit() {
    if(started)desk->hide();
    g_application_quit(G_APPLICATION(application));
}
void App::menu() {
    if(!tray_menu)return;
    auto old=gtk_container_get_children(GTK_CONTAINER(tray_menu));
    for(auto l=old;l;l=l->next)gtk_widget_destroy(GTK_WIDGET(l->data));
    g_list_free(old);
    auto item=[this](string label,Handler action,bool enabled=true) {
        auto b=gtk_menu_item_new_with_label(label.c_str());
        gtk_widget_set_sensitive(b,enabled);
        g_object_set_data(G_OBJECT(b),"app",this);
        auto h=new Handler(action);
        g_signal_connect_data(b,"activate",G_CALLBACK(+[](GtkWidget* b,gpointer v){
            App& a=*static_cast<App*>(g_object_get_data(G_OBJECT(b),"app"));
            auto fn=*static_cast<Handler*>(v);
            fn(a);
        }),h,[](gpointer p,GClosure*){delete static_cast<Handler*>(p);},GConnectFlags(0));
        gtk_menu_shell_append(GTK_MENU_SHELL(tray_menu),b);
    };
    item(word("show"),[](App& a){a.open();});
    item(word(prefs.paused?"resume":"pause"),[](App& a){a.pause(!a.prefs.paused);});
    item(string(prefs.muted?"✓ ":"")+word("mute"),[](App& a){a.mute();});
    if(prefs.has_previous)item(string(word("back"))+" · "+name(prefs.previous),[](App& a){a.back();});
#ifdef PAW_PACKS
    gtk_menu_shell_append(GTK_MENU_SHELL(tray_menu),gtk_separator_menu_item_new());
    item(pack_label(false),[](App& a){a.choose_pack();});
    item(pack_label(true),[](App& a){a.open_packs();});
    gtk_menu_shell_append(GTK_MENU_SHELL(tray_menu),gtk_separator_menu_item_new());
    item(updates.caption(Updates::Companions,false),[](App& a){a.updates.present(Updates::Companions);});
    item(updates.caption(Updates::Application,false),[](App& a){a.updates.present(Updates::Application);});
#endif
    gtk_menu_shell_append(GTK_MENU_SHELL(tray_menu),gtk_separator_menu_item_new());
    item(word("quit"),[](App& a){a.quit();});
    gtk_widget_show_all(tray_menu);
}
void App::install_tray() {
    tray_menu=gtk_menu_new();
    g_object_ref_sink(tray_menu);
    menu();
    g_signal_connect(tray_menu,"map",G_CALLBACK(+[](GtkWidget*,gpointer p){
        auto app=static_cast<App*>(p);app->menu_open=true;app->wake();
    }),this);
    g_signal_connect(tray_menu,"unmap",G_CALLBACK(+[](GtkWidget*,gpointer p){
        auto app=static_cast<App*>(p);app->menu_open=false;app->wake();
    }),this);
    // Some indicators emulate a GtkStatusIcon when no watcher is present.
    // That XEmbed fallback cannot work on a native Wayland connection.
    auto bus=g_application_get_dbus_connection(G_APPLICATION(application));
    bool watcher=has_owner(bus,"org.kde.StatusNotifierWatcher");
    if(watcher)for(const auto lib:{"libayatana-appindicator3.so.1","libappindicator3.so.1"}) {
        auto so=dlopen(lib,RTLD_NOW|RTLD_LOCAL);
        if(!so)continue;
        auto create=reinterpret_cast<GObject*(*)(const char*,const char*,int)>(dlsym(so,"app_indicator_new"));
        auto status=reinterpret_cast<void(*)(GObject*,int)>(dlsym(so,"app_indicator_set_status"));
        auto attach=reinterpret_cast<void(*)(GObject*,GtkMenu*)>(dlsym(so,"app_indicator_set_menu"));
        if(create && status && attach) {
            indicator=create("pawcursor",(res.root+"AppIcon.png").c_str(),0);
            if(indicator) {
                attach(indicator,GTK_MENU(tray_menu));
                status(indicator,1);
                return;
            }
        }
    }
    if(desk->x11) {
        tray=gtk_status_icon_new_from_pixbuf(res.icon);
        gtk_status_icon_set_tooltip_text(tray,"PawCursor");
        g_signal_connect(tray,"activate",G_CALLBACK(tray_show),this);
        g_signal_connect(tray,"popup-menu",G_CALLBACK(tray_popup),this);
        gtk_status_icon_set_visible(tray,TRUE);
    }
}
bool App::init() {
    string exe=take(g_file_read_link("/proc/self/exe",nullptr));
    string dir=take(g_path_get_dirname(exe.c_str()));
    if(testing) {
        qa=env("PAW_QA_DIR")?g_getenv("PAW_QA_DIR"):take(g_dir_make_tmp("pawcursor-XXXXXX",nullptr));
        if(qa.empty() || g_mkdir_with_parents(qa.c_str(),0700))return false;
    }
#ifndef PAW_PACKS
    prefs.load(testing?qa+"/settings":string(g_get_user_config_dir())+"/pawcursor");
#endif
    if(!res.init(dir+"/resources",prefs) || !audio.init(res)) {
        g_printerr("PawCursor: keep the resources directory beside the program.\n");
        return false;
    }
#ifdef PAW_PACKS
    // Resolve saved pack keys against the installed catalog from the outset.
    poll_packs();
    // The QA output folder may contain snapshots from a previous smoke run.
    // Start with fresh defaults even before desktop/backend initialization.
    if(testing)prefs.dir=qa+"/settings";
    else {
        prefs.load(string(g_get_user_config_dir())+"/pawcursor");
        if(!res.custom(prefs.dir+"/toy.png") && prefs.toy==6)
            prefs.toy=0;
    }
    res.bind(prefs);
#endif
    gtk_window_set_default_icon(res.icon);
    style();
    if(!desk->init())return false;
#ifdef PAW_PACKS
    updates.init(*this,exe);
#endif
    if(!testing)install_tray();
    started=true;
    g_application_hold(G_APPLICATION(application));
    measuring=env("PAW_QA_TIMING");
    clock=g_source_new(&clock_functions,sizeof(GSource));
    g_source_set_priority(clock,G_PRIORITY_HIGH_IDLE+30); // Allow GTK resize and paint before the next step.
    g_source_set_callback(clock,tick,this,nullptr);
    g_source_attach(clock,nullptr);
#ifdef PAW_PACKS
    pack_at=now()+.5;
#endif
    return true;
}
void App::dispose() {
    if(clock){g_source_destroy(clock);g_source_unref(clock);clock=nullptr;}
#ifdef PAW_PACKS
    home.clear();
    updates.clear();
#endif
    desk->clear();
    ui->clear();
    if(save_id)save();
    g_clear_object(&tray);
    g_clear_object(&indicator);
    if(tray_menu){gtk_widget_destroy(tray_menu);g_object_unref(tray_menu);}
    if(started)g_application_release(G_APPLICATION(application));
}
int App::command(GApplicationCommandLine* line,const string& cmd) {
    if(!started) {
        if(cmd=="quit" || cmd=="status") {
            g_application_command_line_print(line,"PawCursor stopped\n");
            quit();
            return cmd=="status"?3:0;
        }
        if(!init()){failed=true;quit();return 1;}
    }
#ifdef PAW_PACKS
    if(!home.a)home.init(*this,cmd=="desktop");
#endif
    if(cmd=="status") {
        desk->describe();
        string metrics;
        if(measuring)metrics=" wakes="+to_string(wakes)+" scene_us="+to_string(scene_us)+
            " studio_frames="+to_string(studio_frames)+" studio_us="+to_string(studio_us)+
            " suspended="+to_string(suspended());
        g_application_command_line_print(line,
            "PawCursor " PAW_VERSION " mode=%s state=%s partner=%d/%d frames=%d muted=%d bridge=%d hotkey=%d sounds=%d updates=%u samples=%d sample_state=%d%s\n",
            mode.c_str(),(preview
#ifdef PAW_PACKS
            ||home.visible
#endif
            )?"studio":prefs.paused?"paused":"desktop",prefs.active,prefs.current().art(),
            frames,prefs.muted,desk->bridge,has_hotkey,audio.written(),desk->bridge_updates,
            picture.samples,picture.sample_state,metrics.c_str());
    } else if(cmd=="studio")open();
    else if(cmd=="desktop") {
        prefs.paused=false;
        change();
        close();
    } else if(cmd=="previous") {if(prefs.has_previous)back();else open();}
    else if(cmd=="pause" || cmd=="resume" || cmd=="toggle")pause(cmd=="toggle"?!prefs.paused:cmd=="pause");
    else if(cmd=="mute"){
        mute();
        if(!preview && !frames
#ifdef PAW_PACKS
           && !home.visible
#endif
        )close();
    }
    else if(cmd=="quit")quit();
    else if(cmd=="smoke-test" && testing)smoke();
    else return 2;
    return 0;
}
}
extern "C" __attribute__((visibility("default")))
int paw_run(paw::Step next,int tick_size,int frame_size,int argc,char** argv
#ifdef PAW_PACKS
            ,paw::PackHook pack_hook,paw::UpdateCall update,StudioCallback studio_call
#endif
            ) {
    using namespace paw;
    if(!next || tick_size!=sizeof(Tick) || frame_size!=sizeof(Frame))return 2;
    string cmd=argc==1?"--studio":argv[1];
    if(cmd=="--help" || cmd=="-h"){g_print("%s",help);return 0;}
    bool known=false;
    for(auto value:{"--studio","--desktop","--status","--pause","--resume","--toggle","--previous",
                    "--mute","--quit","--smoke-test"})if(cmd==value)known=true;
    if(argc>2 || !known){g_printerr("%s",help);return 2;}
    g_set_prgname("pawcursor");
    g_set_application_name("PawCursor");
    // A read-only query must not claim the application ID during startup.
    // In particular a second process must never displace the real launcher.
    if(cmd=="--status" || cmd=="--quit") {
        auto bus=g_bus_get_sync(G_BUS_TYPE_SESSION,nullptr,nullptr);
        bool running=has_owner(bus,app_id);
        g_clear_object(&bus);
        if(!running) {
            g_print("PawCursor stopped\n");
            return cmd=="--status"?3:0;
        }
    }
    preferred_backend();
    if(!gtk_init_check(nullptr,nullptr)){
        g_printerr("PawCursor needs a graphical session. Check DISPLAY or WAYLAND_DISPLAY.\n");
        return 1;
    }
    App app{};
    app.step=next;
#ifdef PAW_PACKS
    if(!pack_hook||!studio_call)return 2;
    app.home.api=studio_call;
    app.pack_hook=pack_hook;
    app.updates.call=update;
#endif
    app.testing=cmd=="--smoke-test";
    Studio studio(app);
    Desktop desk(app);
    app.ui=&studio;
    app.desk=&desk;
    auto flags=GApplicationFlags(G_APPLICATION_HANDLES_COMMAND_LINE |
        (app.testing?G_APPLICATION_NON_UNIQUE:0));
    app.application=gtk_application_new(app_id,flags);
    g_signal_connect(app.application,"command-line",G_CALLBACK(+[](GApplication*,GApplicationCommandLine* line,gpointer data)->int{
        int count=0;
        auto args=g_application_command_line_get_arguments(line,&count);
        string command=count==2?args[1]:"studio";
        g_strfreev(args);
        return static_cast<App*>(data)->command(line,command);
    }),&app);
    auto cancel=[](gpointer p)->gboolean{static_cast<App*>(p)->quit();return G_SOURCE_CONTINUE;};
    guint stop=g_unix_signal_add(SIGTERM,cancel,&app);
    guint interrupt=g_unix_signal_add(SIGINT,cancel,&app);
    char* args[]={argv[0],cmd.data()+2,nullptr};
    int code=g_application_run(G_APPLICATION(app.application),2,args);
    g_source_remove(stop);
    g_source_remove(interrupt);
    app.dispose();
    g_object_unref(app.application);
    return app.failed?1:code;
}
