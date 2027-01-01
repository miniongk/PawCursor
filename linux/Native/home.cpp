#include "paw.hpp"
#ifdef PAW_PACKS
#include <gdk/gdkkeysyms.h>
#include <dlfcn.h>
#include <X11/Xatom.h>
#if __has_include(<X11/extensions/scrnsaver.h>)
#include <X11/extensions/scrnsaver.h>
#define PAW_XSS_HEADERS 1
#endif

namespace paw {
namespace {
void release_surface(cairo_surface_t*& target) {
    if(target)cairo_surface_destroy(target);
    target=nullptr;
}
bool update_surface(cairo_surface_t*& target,const StudioIO& io,int scale,GtkWidget* canvas=nullptr) {
    if(!io.pixels || io.pixel_width<1 || io.pixel_height<1 || io.pixel_width>4320 ||
       io.pixel_height>2880 || io.pixel_width*io.pixel_height>6800000 || io.stride<io.pixel_width*4 ||
       io.stride>65536 || scale<1 || scale>2)return false;
    if(target && (cairo_image_surface_get_width(target)!=io.pixel_width ||
                  cairo_image_surface_get_height(target)!=io.pixel_height))release_surface(target);
    if(target && !io.dirty)return true;
    bool fresh=!target;
    if(fresh)target=cairo_image_surface_create(CAIRO_FORMAT_ARGB32,io.pixel_width,io.pixel_height);
    if(cairo_surface_status(target)!=CAIRO_STATUS_SUCCESS){release_surface(target);return false;}
    if(fresh)cairo_surface_set_device_scale(target,scale,scale);
    cairo_surface_flush(target);
    auto dst=cairo_image_surface_get_data(target);
    int stride=cairo_image_surface_get_stride(target);
    int32_t rect[4]={0,0,io.pixel_width,io.pixel_height};
    if(fresh && stride==io.stride && stride==io.pixel_width*4)
        std::memcpy(dst,io.pixels,size_t(stride)*io.pixel_height);
    else {
        int changed=paw_pixels_update(dst,stride,io.pixels,io.stride,io.pixel_width,io.pixel_height,
                                      fresh?nullptr:rect);
        if(changed<0){if(fresh)release_surface(target);return false;}
        if(!changed && !fresh)return true;
    }
    cairo_surface_mark_dirty_rectangle(target,rect[0],rect[1],rect[2],rect[3]);
    if(canvas){
        int x=rect[0]/scale,y=rect[1]/scale;
        gtk_widget_queue_draw_area(canvas,x,y,(rect[0]+rect[2]+scale-1)/scale-x,
                                             (rect[1]+rect[3]+scale-1)/scale-y);
    }
    return true;
}
gboolean paint(GtkWidget* widget,cairo_t* cr,gpointer data){
    auto& h=*static_cast<Home*>(data);
    bool toast=widget==h.toast;
    auto image=toast?h.gift:h.view;
    cairo_set_operator(cr,CAIRO_OPERATOR_SOURCE);
    if(toast)cairo_set_source_rgba(cr,0,0,0,0);
    else cairo_set_source_rgb(cr,1,.984,.945);
    cairo_paint(cr);
    if(image){
        cairo_set_operator(cr,CAIRO_OPERATOR_OVER);
        cairo_set_source_surface(cr,image,0,0);
        cairo_paint_with_alpha(cr,toast?h.opacity:1.);
    }
    return TRUE;
}
int modifiers(guint flags){
    return (flags&GDK_CONTROL_MASK?StudioControl:0) | (flags&GDK_SHIFT_MASK?StudioShift:0) |
           (flags&GDK_MOD1_MASK?StudioAlt:0);
}
int key_code(guint v){
    switch(v){
        case GDK_KEY_Tab:case GDK_KEY_ISO_Left_Tab:return 9;
        case GDK_KEY_BackSpace:return 8;
        case GDK_KEY_KP_Enter:case GDK_KEY_Return:return 13;
        case GDK_KEY_Escape:return 27;
        case GDK_KEY_space:return 32;
        case GDK_KEY_Page_Up:return 33;
        case GDK_KEY_Page_Down:return 34;
        case GDK_KEY_End:return 35;
        case GDK_KEY_Home:return 36;
        case GDK_KEY_Left:return 37;
        case GDK_KEY_Up:return 38;
        case GDK_KEY_Right:return 39;
        case GDK_KEY_Down:return 40;
        case GDK_KEY_F2:return 113;
        case GDK_KEY_question:case GDK_KEY_slash:return 191;
        default:
            if(v>=GDK_KEY_KP_1 && v<=GDK_KEY_KP_5)return 97+int(v-GDK_KEY_KP_1);
            v=gdk_keyval_to_upper(v);
            return (v>='0'&&v<='9')||(v>='A'&&v<='Z')?int(v):0;
    }
}
void set_cursor(GtkWidget* w,int code){
    auto window=gtk_widget_get_window(w);
    if(!window)return;
    const char* names[]={"default","pointer","ew-resize","move","text"};
    auto c=gdk_cursor_new_from_name(gtk_widget_get_display(w),names[clamp(code,0,4)]);
    gdk_window_set_cursor(window,c);
    if(c)g_object_unref(c);
}
void events(GtkWidget* widget,Home* h){
    gtk_widget_add_events(widget,GDK_BUTTON_PRESS_MASK|GDK_BUTTON_RELEASE_MASK|GDK_POINTER_MOTION_MASK|
        GDK_LEAVE_NOTIFY_MASK|GDK_SCROLL_MASK|GDK_SMOOTH_SCROLL_MASK);
    g_signal_connect(widget,"draw",G_CALLBACK(paint),h);
    g_signal_connect(widget,"button-press-event",G_CALLBACK(+[](GtkWidget* w,GdkEventButton* e,gpointer data)->gboolean{
        if(e->button!=1||e->type!=GDK_BUTTON_PRESS)return FALSE;
        static_cast<Home*>(data)->pointer(w,2,e->x,e->y,0,e->state,e);return TRUE;
    }),h);
    g_signal_connect(widget,"button-release-event",G_CALLBACK(+[](GtkWidget* w,GdkEventButton* e,gpointer data)->gboolean{
        if(e->button!=1)return FALSE;
        static_cast<Home*>(data)->pointer(w,3,e->x,e->y,0,e->state,e);return TRUE;
    }),h);
    g_signal_connect(widget,"motion-notify-event",G_CALLBACK(+[](GtkWidget* w,GdkEventMotion* e,gpointer data)->gboolean{
        static_cast<Home*>(data)->pointer(w,1,e->x,e->y,0,e->state);return TRUE;
    }),h);
    g_signal_connect(widget,"leave-notify-event",G_CALLBACK(+[](GtkWidget* w,GdkEventCrossing* e,gpointer data)->gboolean{
        static_cast<Home*>(data)->pointer(w,4,e->x,e->y,0,e->state);return TRUE;
    }),h);
    g_signal_connect(widget,"scroll-event",G_CALLBACK(+[](GtkWidget* w,GdkEventScroll* e,gpointer data)->gboolean{
        int d=e->direction==GDK_SCROLL_SMOOTH?int(std::round(-120.*(std::abs(e->delta_y)>=std::abs(e->delta_x)?e->delta_y:e->delta_x))):
            (e->direction==GDK_SCROLL_UP||e->direction==GDK_SCROLL_LEFT?120:-120);
        if(d)static_cast<Home*>(data)->pointer(w,5,e->x,e->y,d,e->state);
        return TRUE;
    }),h);
}
}
void Home::build(){
    if(window)return;
    window=gtk_application_window_new(a->application);
    a->watch_window(window);
    auto win=GTK_WINDOW(window);
    gtk_window_set_title(win,"PawCursor Studio");
    gtk_window_set_resizable(win,FALSE);
    gtk_window_set_position(win,GTK_WIN_POS_CENTER);
    gtk_window_set_decorated(win,FALSE);
    auto display=gtk_widget_get_display(window);
    auto monitor=gdk_display_get_primary_monitor(display);
    if(!monitor)monitor=gdk_display_get_monitor(display,0);
    GdkRectangle bounds{0,0,1280,800};
    if(monitor)gdk_monitor_get_workarea(monitor,&bounds);
    int u=clamp(min((bounds.width-24)/3,(bounds.height-36)/2),120,360);
    width=3*u;height=2*u;
    gtk_window_set_default_size(win,width,height);
    auto fixed=gtk_fixed_new();
    gtk_container_add(GTK_CONTAINER(window),fixed);
    canvas=gtk_drawing_area_new();
    gtk_widget_set_size_request(canvas,width,height);
    gtk_widget_set_can_focus(canvas,TRUE);
    gtk_fixed_put(GTK_FIXED(fixed),canvas,0,0);
    entry=gtk_entry_new();
    gtk_widget_set_no_show_all(entry,TRUE);
    gtk_entry_set_has_frame(GTK_ENTRY(entry),FALSE);
    gtk_entry_set_width_chars(GTK_ENTRY(entry),1);
    auto css=gtk_css_provider_new();
    gtk_css_provider_load_from_data(css,"entry { padding: 0; margin: 0; min-width: 0; min-height: 0; border: none; background: #fff; color: #302e38; box-shadow: none; font-size: 14px; }",-1,nullptr);
    gtk_style_context_add_provider(gtk_widget_get_style_context(entry),GTK_STYLE_PROVIDER(css),GTK_STYLE_PROVIDER_PRIORITY_APPLICATION+1);
    g_object_unref(css);
    gtk_fixed_put(GTK_FIXED(fixed),entry,0,0);
    events(canvas,this);
    g_signal_connect(entry,"changed",G_CALLBACK(+[](GtkEditable* box,gpointer data){
        auto& h=*static_cast<Home*>(data);
        if(h.changing||!h.visible)return;
        auto io=h.state();
        g_strlcpy(io.text,gtk_entry_get_text(GTK_ENTRY(box)),sizeof(io.text));
        h.send(StudioText,io);h.activity=now();h.tick_at=0;h.a->wake(true);
    }),this);
    g_signal_connect(window,"key-press-event",G_CALLBACK(+[](GtkWidget*,GdkEventKey* e,gpointer data)->gboolean{
        bool used=false;static_cast<Home*>(data)->keys(e,used);return used;
    }),this);
    auto focus=+[](GtkWidget*,GdkEventFocus* e,gpointer data)->gboolean {
        auto& h=*static_cast<Home*>(data);
        if(h.visible){
            auto io=h.state();io.action=e->in!=0;h.send(StudioFocus,io);h.tick_at=0;
            h.a->wake();
        }
        return FALSE;
    };
    g_signal_connect(window,"focus-in-event",G_CALLBACK(focus),this);
    g_signal_connect(window,"focus-out-event",G_CALLBACK(focus),this);
    g_signal_connect(window,"delete-event",G_CALLBACK(+[](GtkWidget*,GdkEvent*,gpointer data)->gboolean{
        static_cast<Home*>(data)->request_close();return TRUE;
    }),this);
}
StudioIO Home::state(){
    StudioIO io{};
    auto& p=a->prefs;
    io.size=sizeof(io);io.scale=density;
    io.kind=p.active;io.id=p.current().art();
    io.width=width;io.height=height;
    io.volume=p.gain[p.active];io.source=p.update_source;io.region=a->updates.preferred;
    io.flags=(p.paused?StudioPaused:0)|(p.muted?StudioMuted:0)|(p.reduced?StudioReduced:0)|
        (!p.outline?StudioHideEdge:0)|(p.check_updates?StudioAutomatic:0)|
        (a->save_error?StudioSaveFault:0)|(login?StudioStartedAtLogin:0)|
        (locked||sleeping?StudioLocked:0);
    io.idle=clamp(int(std::min(3600000.,(now()-activity)*1000)),0,3600000);
    return io;
}
void Home::edit(const StudioIO& io){
    if(!io.edit_max){
        if(gtk_widget_get_visible(entry)){
            gtk_widget_hide(entry);
            gtk_widget_grab_focus(canvas);
        }
        return;
    }
    changing=true;
    gtk_fixed_move(GTK_FIXED(gtk_widget_get_parent(entry)),entry,io.edit_x,io.edit_y);
    gtk_widget_set_size_request(entry,max(1,io.edit_width),max(1,io.edit_height));
    gtk_entry_set_max_length(GTK_ENTRY(entry),io.edit_max);
    if(std::strcmp(gtk_entry_get_text(GTK_ENTRY(entry)),io.text))gtk_entry_set_text(GTK_ENTRY(entry),io.text);
    if(!gtk_widget_get_visible(entry)){gtk_widget_show(entry);gtk_widget_grab_focus(entry);}
    if(io.select_all)gtk_editable_select_region(GTK_EDITABLE(entry),0,-1);
    changing=false;
}
void Home::keys(GdkEventKey* e,bool& used){
    activity=now();
    if(!visible)return;
    int code=key_code(e->keyval);
    if(!code||(gtk_widget_get_visible(entry)&&code!=13&&code!=27&&code!=9))return;
    auto io=state();io.key=code;io.mods=modifiers(e->state);tick_at=0;
    if(send(StudioKey,io))used=io.accepts_input!=0;
    a->wake(true);
}
void Home::pointer(GtkWidget* w,int action,double px,double py,int delta,guint mods,GdkEventButton* mouse){
    bool notification=w==toast;
    if(notification?!selectable:!visible)return;
    activity=now();
    auto io=state();io.action=action;io.x=int(px);io.y=int(py);io.delta=delta;io.mods=modifiers(mods);
    send(notification?StudioDropInput:StudioPointer,io,mouse);
    tick_at=0;
    if(notification)pulse_at=0;
    a->wake(true);
}
void Home::photo(const char* filename){
    if(choosing)return;
    choosing=true;
    auto picker=gtk_file_chooser_native_new("保存图片",GTK_WINDOW(window),GTK_FILE_CHOOSER_ACTION_SAVE,
        "_Save","_Cancel");
    auto files=GTK_FILE_CHOOSER(picker);
    gtk_file_chooser_set_current_name(files,filename);
    gtk_file_chooser_set_do_overwrite_confirmation(files,TRUE);
    auto filter=gtk_file_filter_new();
    gtk_file_filter_add_mime_type(filter,"image/png");
    gtk_file_chooser_add_filter(files,filter);
    auto answer=gtk_native_dialog_run(GTK_NATIVE_DIALOG(picker));
    auto io=state();
    if(answer==GTK_RESPONSE_ACCEPT){
        auto path=gtk_file_chooser_get_filename(files);
        if(path&&std::strlen(path)<sizeof(io.text))g_strlcpy(io.text,path,sizeof(io.text));
        g_free(path);
    }
    g_object_unref(picker);
    choosing=false;send(StudioPhoto,io);tick_at=0;a->wake();
}
void Home::sync(){
    if(!visible)return;
    auto io=state();send(StudioSync,io);tick_at=0;a->wake();
}
bool Home::send(int op,StudioIO& io,GdkEventButton* mouse){
    if(!api||!a||failed)return false;
    if(api(op,&io)!=0){
        if(op==StudioPulse||op==StudioRotate){
            hide_gift();pulse_at=now()+5;return false;
        }
        g_warning("PawCursor Studio request %d failed; retaining the native settings window",op);
        failed=true;
        if(visible||op==StudioOpen||op==StudioResume){
            close(false);
            a->editor();
        }
        return false;
    }
    // Studio owns its output only until the next callback. Consume the
    // borrowed image before a command can enter a nested GTK/Studio call.
    if(visible && (op==StudioOpen || op==StudioResume || op==StudioFrame) && io.pixels){
        if((io.dirty || !view) && !update_surface(view,io,density,canvas))return false;
        io.pixels=nullptr;
    }
    int c=io.commands;
    if(!c)return true;
    if((c&StudioMove)&&mouse&&window)
        gtk_window_begin_move_drag(GTK_WINDOW(window),1,int(mouse->x_root),int(mouse->y_root),mouse->time);
    if(c&StudioSavePhoto)photo(io.text);
    if(c&StudioShow){hide_gift();present();return true;}
    if(c&StudioRotationReady)return send_stock()&&send(StudioRotate,io);
    if(c&StudioApply){
        if(io.kind<0||io.kind>Duo)return false;
        Pick pick=a->prefs.slots[io.kind];
        pick.index=io.id-(io.kind==Balls?25:io.kind==Bubu&&io.id>=4?2:0);
        if(pick.index<0||pick.index>=a->res.size(io.kind)||pick.art()!=io.id)return false;
        a->prefs.choose(pick);
        a->prefs.paused=false;
        a->save();
        if(op==StudioRotate){
            a->restart();
            a->menu();
            return true;
        }
    }
    if(c&StudioClose){close();return true;}
    if(c&StudioSaveUpdate)a->updates.configure(io.flags&StudioAutomatic,io.source);
    if(c&StudioOutline)a->prefs.outline=!a->prefs.outline;
    if(c&StudioMotion)a->prefs.reduced=!a->prefs.reduced;
    if(c&(StudioOutline|StudioMotion|StudioSaveUpdate)){a->change();sync();}
    if(c&(StudioSettings|StudioAppUpdate|StudioPetUpdate)){
        a->ui->page=3;
        a->editor();
        if(c&StudioAppUpdate)a->updates.action(Updates::Application);
        if(c&StudioPetUpdate)a->updates.action(Updates::Companions);
    }
    return true;
}
void Home::sound(){
    if(!visible)return;
    StudioIO io{};io.size=sizeof(io);
    for(int i=0;i<3;++i){
        io.action=i;
        if(api(StudioSound,&io)==0 && io.audio_flags)
            a->audio.play(io.audio_flags,a->prefs.muted||a->prefs.paused?0:100,io.audio,io.audio_length);
    }
}
void Home::frame(){
    if(!visible||choosing||failed||a->suspended())return;
    density=clamp(gtk_widget_get_scale_factor(window),1,2);
    auto begin=g_get_monotonic_time();
    auto io=state();
    tick_at=begin/1e6+.25;
    if(!send(StudioFrame,io)||!visible)return;
    if(a->measuring){++a->studio_frames;a->studio_us+=g_get_monotonic_time()-begin;}
    tick_at=begin/1e6+clamp(io.next_ms,12,250)*.001;
    if(io.dirty)edit(io);
    if(cursor!=io.cursor){cursor=io.cursor;set_cursor(canvas,cursor);}
    sound();
}
bool Home::send_stock(){
    auto stock=state();
    stock.id=-1;
    if(!send(StudioStock,stock))return false;
    for(const auto& pair:a->prefs.looks){
        stock.id=pair.first;
        std::memcpy(stock.text,pair.second.data(),sizeof(Look));
        if(!send(StudioStock,stock))return false;
    }
    return true;
}
void Home::present(bool resume,bool offer){
    if(visible){gtk_window_present(GTK_WINDOW(window));return;}
    if(!parked && a->prefs.paused)a->poll_packs();
    hide_gift();build();
    a->desk->hide();a->restart();
    visible=true;parked=false;
    activity=now();
    density=clamp(gtk_widget_get_scale_factor(window),1,2);
    auto io=state();
    if(!send_stock())return;
    if(offer)io.flags|=StudioMini;
    mini_offer=false;
    if(!send(resume?StudioResume:StudioOpen,io)||!visible)return;
    gtk_widget_show_all(window);
    gtk_window_present(GTK_WINDOW(window));
    gtk_widget_grab_focus(canvas);
    cursor=-1;tick_at=0;
    frame();
    gtk_widget_queue_draw(canvas);
    a->wake();
}
void Home::park(){
    if(!visible)return;
    auto io=state();send(StudioPark,io);
    visible=false;parked=true;
    gtk_widget_hide(window);
    gtk_widget_hide(entry);
    release_surface(view);a->audio.stop();
}
void Home::request_close(){
    if(!visible||choosing)return;
    auto io=state();send(StudioClosing,io);tick_at=0;a->wake();
}
void Home::close(bool restore){
    visible=parked=false;
    if(window){gtk_widget_hide(window);gtk_widget_hide(entry);}
    auto io=state();api(StudioDispose,&io);
    release_surface(view);
    a->audio.stop();
    if(restore)a->close();
}
void Home::hide_gift(){
    if(toast){
        auto w=toast;toast=nullptr;
        gtk_widget_destroy(w);
    }
    release_surface(gift);
    notice=false;selectable=false;drop_screen=nullptr;tx=ty=-1;tw=th=0;
}
void Home::show_gift(const StudioIO& io){
    if(!io.pixels){hide_gift();return;}
    auto& desk=*a->desk;
    if(toast && drop_screen!=desk.monitor)hide_gift();
    if(!update_surface(gift,io,io.scale)){hide_gift();return;}
    bool setup=!toast;
    bool active=io.accepts_input!=0;
    int w=io.pixel_width/io.scale,h=io.pixel_height/io.scale;
    if(setup){
        toast=gtk_window_new(desk.layer?GTK_WINDOW_TOPLEVEL:GTK_WINDOW_POPUP);
        auto win=GTK_WINDOW(toast);
        gtk_window_set_default_size(win,w,h);
        gtk_window_set_title(win,"PawCursor · 陪伴卡包");
        gtk_window_set_decorated(win,FALSE);
        gtk_window_set_accept_focus(win,FALSE);
        gtk_window_set_focus_on_map(win,FALSE);
        gtk_window_set_skip_pager_hint(win,TRUE);
        gtk_window_set_skip_taskbar_hint(win,TRUE);
        gtk_window_set_keep_above(win,TRUE);
        gtk_widget_set_app_paintable(toast,TRUE);
        auto visual=gdk_screen_get_rgba_visual(gtk_widget_get_screen(toast));
        if(visual)gtk_widget_set_visual(toast,visual);
        events(toast,this);
        drop_screen=desk.monitor;
        g_signal_connect(toast,"destroy",G_CALLBACK(+[](GtkWidget*,gpointer data){
            static_cast<Home*>(data)->toast=nullptr;
        }),this);
    }
    if(setup||tx!=io.draw_x||ty!=io.draw_y){
        tx=io.draw_x;ty=io.draw_y;
        desk.place_gift(toast,tx,ty,setup);
    }
    if(setup||tw!=w||th!=h){
        tw=w;th=h;
        gtk_window_resize(GTK_WINDOW(toast),w,h);
    }
    if(setup)gtk_widget_realize(toast);
    if(setup||selectable!=active){
        selectable=active;
        auto win=gtk_widget_get_window(toast);
        if(win)gdk_window_set_pass_through(win,!active);
        auto empty=active?nullptr:cairo_region_create();
        gtk_widget_input_shape_combine_region(toast,empty);
        if(empty)cairo_region_destroy(empty);
    }
    if(setup)gtk_widget_show(toast);
    if(io.dirty||opacity!=io.alpha||setup)gtk_widget_queue_draw(toast);
    opacity=io.alpha;
    if(active&&gtk_widget_get_mapped(toast)){
        set_cursor(toast,io.cursor);
        if(!notice){
            auto ack=state();send(StudioLanded,ack);notice=true;
        }
    }else notice=false;
}
namespace {
// Optional XScreenSaver extension returns only a duration, not the input.
int idle_ms(Desktop& d,int fallback){
#ifdef PAW_XSS_HEADERS
    if(!d.xd||d.wayland)return fallback;
    static void* lib=dlopen("libXss.so.1",RTLD_LAZY|RTLD_LOCAL);
    static auto query=lib?reinterpret_cast<decltype(&XScreenSaverQueryInfo)>(dlsym(lib,"XScreenSaverQueryInfo")):nullptr;
    XScreenSaverInfo reply{};
    if(query&&query(d.xd,d.root,&reply))return int(std::min(reply.idle,3600000UL));
#else
    (void)d;
#endif
    return fallback;
}
// Query the foreground application's EWMH state at low frequency. A window
// can close during the query, so scope X errors to this single transaction.
bool fullscreen_window(Desktop& d){
    if(!d.x11||d.wayland)return false;
    auto display=gdk_display_get_default();
    auto x11=gdk_x11_display_get_xdisplay(display);
    gdk_x11_display_error_trap_push(display);
    auto property=[x11](Window w,const char* name,Atom type,Atom want)->unsigned long{
        auto key=XInternAtom(x11,name,True);
        if(!key)return 0;
        Atom actual=0;
        int format=0;
        unsigned long n=0,after=0,value=0;
        unsigned char* out=nullptr;
        if(XGetWindowProperty(x11,w,key,0,64,False,type,&actual,&format,&n,&after,&out)==Success
                &&out&&actual==type&&format==32){
            auto items=reinterpret_cast<unsigned long*>(out);
            for(unsigned long i=0;i<n;i++)if(!want||items[i]==want){value=items[i];break;}
        }
        if(out)XFree(out);
        return value;
    };
    Window active=property(DefaultRootWindow(x11),"_NET_ACTIVE_WINDOW",XA_WINDOW,0);
    Atom full=XInternAtom(x11,"_NET_WM_STATE_FULLSCREEN",True);
    bool result=active&&full&&property(active,"_NET_WM_STATE",XA_ATOM,full);
    gdk_x11_display_error_trap_pop_ignored(display);
    return result;
}
}
void Home::init(App& app,bool autostart){
    a=&app;activity=now();login=autostart;
    if(a->testing)return;
    session=g_bus_get_sync(G_BUS_TYPE_SESSION,nullptr,nullptr);
    system=g_bus_get_sync(G_BUS_TYPE_SYSTEM,nullptr,nullptr);
    if(session)watch_lock=g_dbus_connection_signal_subscribe(session,nullptr,nullptr,
        "ActiveChanged",nullptr,nullptr,G_DBUS_SIGNAL_FLAGS_NONE,
        [](GDBusConnection*,const gchar*,const gchar*,const gchar* name,const gchar*,GVariant* v,gpointer p){
            if(!g_str_has_suffix(name,".ScreenSaver")||!g_variant_is_of_type(v,G_VARIANT_TYPE("(b)")))return;
            auto& h=*static_cast<Home*>(p);
            gboolean value=FALSE;g_variant_get(v,"(b)",&value);h.locked=value;
            h.suspend();
        },this,nullptr);
    if(system)watch_sleep=g_dbus_connection_signal_subscribe(system,"org.freedesktop.login1",
        "org.freedesktop.login1.Manager","PrepareForSleep","/org/freedesktop/login1",nullptr,G_DBUS_SIGNAL_FLAGS_NONE,
        [](GDBusConnection*,const gchar*,const gchar*,const gchar*,const gchar*,GVariant* v,gpointer p){
            auto& h=*static_cast<Home*>(p);
            gboolean value=FALSE;g_variant_get(v,"(b)",&value);h.sleeping=value;
            h.suspend();
        },this,nullptr);
}
void Home::suspend(){
    activity=now();tick_at=pulse_at=0;
    auto io=state();send(StudioSuspend,io);
    hide_gift();
    if(a->suspended()){
        if(!visible && !a->preview && !a->desk->mini())a->desk->hide();
        // Drop all borrowed frame pointers. StudioFrame supplies a complete
        // image on wake even when nothing in the model changed while asleep.
        release_surface(view);
        a->restart();
    }
    a->wake();
}
void Home::poll(){
    if(!a||failed||a->suspended())return;
    double time=now();
    if(visible && time>=tick_at && drawable(canvas))frame();
    if(a->testing || (a->prefs.paused && !visible))return;
    auto& d=*a->desk;
    if(!visible&&(x!=a->request.x||y!=a->request.y||a->request.buttons||a->request.scroll)){
        activity=time;x=a->request.x;y=a->request.y;
    }
    if(time<pulse_at)return;
    auto io=state();
    bool hidden=visible?!drawable(canvas):!a->scene_visible();
    if(hidden)io.flags|=StudioHidden;
    bool suppressed=visible||parked||a->preview||a->pack_dialog||a->menu_open||a->updates.dialog||
        (!d.mini()&&(!d.pointer_valid||!a->picture.front.pixels||a->picture.alpha<=0));
    if(suppressed)io.flags|=StudioBlocked;
    if(d.mini())io.flags|=StudioMini;
    if(a->drag||a->down||d.text_cursor||d.precision_cursor)io.flags|=StudioBusy;
    if(time>=check_at){
        if(!suppressed)fullscreen=!d.mini()&&fullscreen_window(d);
        check_at=time+.75;
    }
    if(fullscreen)io.flags|=StudioFullScreen;
    if(!toast)io.idle=idle_ms(d,io.idle);
    io.scale=d.scale;
    // A delivery stays on the pointer's output even on a spanning scene.
    const auto area=d.path.areas.empty()?d.bounds:d.output;
    int ox=d.bounds.x-area.x,oy=d.bounds.y-area.y;
    io.screen=a->last_monitor;io.width=area.width;io.height=area.height;
    io.x=int(d.pos.x)+ox;io.y=int(d.pos.y)+oy;
    auto p=a->picture.front;
    if(p.pixels){
        // Transparent margins in the scene buffer are much larger than the
        // animal. Reserve its centre so the gift can remain within reach.
        io.pet_x=int(p.left+p.width*.25+d.plane_shift.x)+ox;
        io.pet_y=int(p.top+p.height*.22+d.plane_shift.y)+oy;
        io.pet_width=int(p.width*.5);io.pet_height=int(p.height*.58);
    }
    if(send(StudioPulse,io)){
        bool pending=(io.commands&StudioNewPack)!=0;
        if(pending!=mini_offer){
            mini_offer=pending;
            a->ui->mini_title();
        }
        // Minimized windows still earn active companion time. Only the
        // one-second ledger heartbeat is needed until they are mapped again.
        pulse_at=time+(io.pixels?clamp(io.next_ms,12,120)*.001:hidden?1.:.25);
        show_gift(io);
    }
}
void Home::clear(){
    if(!a)return;
    if(watch_lock)g_dbus_connection_signal_unsubscribe(session,watch_lock);
    if(watch_sleep)g_dbus_connection_signal_unsubscribe(system,watch_sleep);
    g_clear_object(&session);g_clear_object(&system);
    if(visible||parked)close(false);
    hide_gift();release_surface(view);
    if(window)gtk_widget_destroy(window);
    window=canvas=entry=nullptr;a=nullptr;
}
bool Home::verify(){
    if(!a||!a->testing)return false;
    auto packet=state();
    packet.width=1024;packet.height=680;packet.x=405;packet.y=290;
    packet.flags=StudioReduced;packet.idle=1200;
    packet.scale=clamp(gdk_monitor_get_scale_factor(gdk_display_get_monitor(gdk_display_get_default(),0)),1,2);
    if(a->desk->mini()){
        packet.flags|=StudioMini|StudioBlocked;
        if(!send(StudioPulse,packet)||!(packet.commands&StudioNewPack)||packet.pixels)return false;
        mini_offer=true;
        a->ui->show_mini();
        if(!a->ui->mini_open||!g_str_has_prefix(gtk_button_get_label(GTK_BUTTON(a->ui->mini_open)),"有新卡包"))return false;
        a->desk->hide();
    }else{
        if(!send(StudioPulse,packet)||!packet.pixels||!packet.accepts_input)return false;
        show_gift(packet);
        if(!toast||!gift||!selectable||gtk_window_get_accept_focus(GTK_WINDOW(toast))||
           !gtk_widget_get_visible(toast)||(a->desk->x11&&!notice)||
           cairo_surface_write_to_png(gift,(a->qa+"/album-delivery.png").c_str())!=CAIRO_STATUS_SUCCESS)return false;
        hide_gift();
        if(toast||gift)return false;
    }
    g_print("PASS native delivery (%s), no focus change\n",a->desk->mini()?"local window":"desktop");
    present();frame();
    if(failed||!visible||!window||!view||!gtk_widget_get_visible(window))return false;
    bool ok=cairo_image_surface_get_width(view)==width*density&&
        cairo_image_surface_get_height(view)==height*density&&
        cairo_surface_write_to_png(view,(a->qa+"/album-home.png").c_str())==CAIRO_STATUS_SUCCESS;
    pointer(canvas,1,width*.51,height*.4,0,0);
    auto io=state();io.key=9;
    ok=send(StudioKey,io)&&ok;
    frame();
    sleeping=true;suspend();
    ok=ok && !view && !a->picture.front.pixels && !a->advance(true) && g_source_get_ready_time(a->clock)<0;
    sleeping=false;suspend();frame();
    ok=ok && view && g_source_get_ready_time(a->clock)>=0;
    gtk_widget_hide(window);a->schedule();
    ok=ok && !drawable(canvas) && g_source_get_ready_time(a->clock)<0;
    gtk_widget_show_all(window);
    park();
    ok=ok && !view && parked;
    present(true);
    ok=ok&&visible&&!parked&&view;
    close(false);
    g_print("GTK Studio main surface, pointer, keyboard, settings roundtrip and close: %s\n",ok?"pass":"fail");
    return ok&&!visible&&!view;
}
}
#endif
