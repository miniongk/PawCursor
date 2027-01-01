#include "paw.hpp"
#include <glib-unix.h>
#include <X11/Xlib.h>
#include <X11/keysym.h>
#include <X11/extensions/XInput2.h>
#include <X11/extensions/Xfixes.h>
#include <cstdio>

namespace paw {
namespace {
constexpr const char* tracking_name="io.github.miniongk.PawCursor.Tracking";
constexpr const char* tracking_path="/io/github/miniongk/PawCursor/Pointer";
constexpr const char* tracking_xml=R"xml(<node>
  <interface name="io.github.miniongk.PawCursor.Pointer1">
    <method name="Update"><arg type="s" direction="in"/></method>
  </interface></node>)xml";
void motion(GDBusConnection*,const gchar*,const gchar*,const gchar*,const gchar*,
            GVariant *params,GDBusMethodInvocation *reply,gpointer data) {
    const char *fields=nullptr;
    g_variant_get(params,"(&s)",&fields);
    static_cast<Desktop*>(data)->signal(fields);
    g_dbus_method_invocation_return_value(reply,nullptr);
}
const GDBusInterfaceVTable table={motion,nullptr,nullptr,{}};
int button(unsigned n) { return n==1 ? 1 : n==3 ? 2 : n==2 ? 4 : 0; }
bool unavailable=false;
int record_grab_error(Display*,XErrorEvent*) {unavailable=true;return 0;}
constexpr unsigned modifiers[]={Mod1Mask,Mod1Mask|Mod2Mask,Mod1Mask|LockMask,Mod1Mask|Mod2Mask|LockMask};
}

void Desktop::input_x11() {
    // Use a separate connection so GTK input, shortcuts and XI2 cookies
    // never consume one another's events. Motion wakes a resting animation,
    // but coordinates always come from the ordinary GDK position query.
    xd=XOpenDisplay(nullptr);
    if(!xd)return;
    root=DefaultRootWindow(xd);
    // Listen for named cursor changes only. No per-frame round trips or
    // screen reads. Unnamed cursors and Wayland fall back to drag protection.
    int base=0,fix_error=0,fix_major=2,fix_minor=0;
    if(!wayland && XFixesQueryExtension(xd,&base,&fix_error) &&
       XFixesQueryVersion(xd,&fix_major,&fix_minor) && fix_major>=2) {
        cursor_event=base+XFixesCursorNotify;
    }
    int event=0,error=0,major=2,minor=0;
    if(!XQueryExtension(xd,"XInputExtension",&xi,&event,&error) ||
       XIQueryVersion(xd,&major,&minor)==BadRequest)xi=-1;
    if(!wayland) {
        key=XKeysymToKeycode(xd,XK_p);
        if(key) {
            XSync(xd,False);
            auto old=XSetErrorHandler(record_grab_error);
            unavailable=false;
            for(auto mod:modifiers)XGrabKey(xd,key,mod,root,False,GrabModeAsync,GrabModeAsync);
            XSync(xd,False);
            if(unavailable) {
                for(auto mod:modifiers)XUngrabKey(xd,key,mod,root);
                key=0;
                XSync(xd,False);
            }
            XSetErrorHandler(old);
            a.has_hotkey=key!=0;
        }
    }
    x_source=g_unix_fd_add(ConnectionNumber(xd),G_IO_IN,[](gint,GIOCondition,gpointer data)->gboolean{
        static_cast<Desktop*>(data)->pump_x11();
        return G_SOURCE_CONTINUE;
    },this);
}
void Desktop::classify_cursor(const string& shape) {
    named_cursor=!shape.empty();
    text_cursor=shape=="xterm" || shape=="text" || shape=="vertical-text" ||
        shape=="vertical_text" || shape=="ibeam" || shape=="IBeam";
    precision_cursor=shape=="crosshair" || shape=="cross" || shape=="tcross" ||
        shape=="fleur" || shape=="move" || shape=="split_h" || shape=="split_v" ||
        shape.find("resize")!=string::npos || shape.find("double_arrow")!=string::npos ||
        shape.find("_side")!=string::npos || shape.find("_corner")!=string::npos;
}
void Desktop::pump_x11() {
    while(xd && XPending(xd)) {
        XEvent ev;
        XNextEvent(xd,&ev);
        if(ev.type==cursor_event) {
            if(!watching)continue;
            Atom id=reinterpret_cast<const XFixesCursorNotifyEvent*>(&ev)->cursor_name;
            char* name=id?XGetAtomName(xd,id):nullptr;
            string shape=name?name:"";
            if(name)XFree(name);
            classify_cursor(shape);
            a.wake(true);
            continue;
        }
        if (ev.type==KeyPress && key && int(ev.xkey.keycode)==key) {
            if(!a.suspended() && now()-prev_time>.35) {
                prev_time=now();
#ifdef PAW_PACKS
                if(a.home.visible)a.home.request_close();
                else
#endif
                if(a.preview)a.close();else a.open();
            }
            continue;
        }
        if(ev.type!=GenericEvent || ev.xcookie.extension!=xi)continue;
        if(ev.xcookie.evtype==XI_RawMotion || ev.xcookie.evtype==XI_RawButtonRelease){
            if(watching && (!bridge || bridge_mask<0))a.wake(true);
            continue;
        }
        if(!XGetEventData(xd,&ev.xcookie))continue;
        if(ev.xcookie.evtype==XI_RawButtonPress && watching && !a.menu_open && !bridge) {
            auto p=static_cast<XIRawEvent*>(ev.xcookie.data);
            int n=p->detail;
            if(n>=1 && n<=5)a.react(button(n),n==4?-120:n==5?120:0);
        }
        XFreeEventData(xd,&ev.xcookie);
    }
}
void Desktop::release_x11() {
    if(x_source)g_source_remove(x_source);
    x_source=0;
    if(xd)XCloseDisplay(xd);
    xd=nullptr;
}
void Desktop::listen(bool motion) {
    if(!xd || xi<0 || (raw==watching && raw_motion==motion))return;
    unsigned char mask[XIMaskLen(XI_RawMotion)]{};
    if(watching){
        XISetMask(mask,XI_RawButtonPress);
        XISetMask(mask,XI_RawButtonRelease);
        if(motion)XISetMask(mask,XI_RawMotion);
    }
    XIEventMask m{XIAllMasterDevices,int(sizeof(mask)),mask};
    raw=XISelectEvents(xd,root,&m,1)==Success && watching;
    raw_motion=raw && motion;
    XFlush(xd);
}
void Desktop::track(bool enable) {
    if(watching==enable)return;
    watching=enable;
    if(xd && cursor_event>=0){
        XFixesSelectCursorInput(xd,root,enable?XFixesDisplayCursorNotifyMask:0);
        if(!enable)classify_cursor("");
        XFlush(xd);
    }
    listen(false);
    if(!wayland)return;
    // Only advertise an endpoint while a following desktop companion needs
    // it. No access to input devices, screenshots, or remote services.
    auto conn=g_application_get_dbus_connection(G_APPLICATION(a.application));
    if(!enable) {
        if(bus_name)g_bus_unown_name(bus_name);
        if(conn && bridge_id)g_dbus_connection_unregister_object(conn,bridge_id);
        bus_name=bridge_id=0;
        bridge=false;bridge_mask=0;bridge_time=0;bridge_updates=0;
    } else if(conn) {
        if(!iface)iface=g_dbus_node_info_new_for_xml(tracking_xml,nullptr);
        bridge_id=g_dbus_connection_register_object(conn,tracking_path,iface->interfaces[0],
                                                    &table,this,nullptr,nullptr);
        if(bridge_id)bus_name=g_bus_own_name_on_connection(conn,tracking_name,G_BUS_NAME_OWNER_FLAGS_NONE,
                                                           nullptr,nullptr,nullptr,nullptr);
    }
}
void Desktop::signal(const char* data) {
    if(!watching || !wayland || !data || strlen(data)>40)return;
    int x,y,b;char extra;
    if(sscanf(data,"%7d,%7d,%3d%c",&x,&y,&b,&extra)!=3 ||
       std::abs(x)>65536 || std::abs(y)>65536 || b< -1 || b>7)return;
    if(!bridge){a.reset=true;bridge=true;listen(false);}
    if(b>=0) {
        if(!a.menu_open && bridge_time)a.react(b&~bridge_mask,0);
        bridge_mask=b;
    } else bridge_mask=-1;
    bridge_pos={double(x),double(y)};
    bridge_time=now();
    ++bridge_updates;
    a.wake(true);
}
bool Desktop::sample(Pick p,Point& local,int& buttons,int& display) {
    auto d=gdk_display_get_default();
    int total=gdk_display_get_n_monitors(d);
    if(total<=0)return false;
    GdkMonitor* primary=gdk_display_get_primary_monitor(d);
    if(!primary)primary=gdk_display_get_monitor(d,0);
    int gx=0,gy=0;
    buttons=0;
    bool valid=false;
    if(x11 && (!bridge || bridge_mask<0)) {
        auto seat=gdk_display_get_default_seat(d);
        auto mouse=seat?gdk_seat_get_pointer(seat):nullptr;
        if(mouse) {
            GdkModifierType mask{};
            auto root_window=gdk_get_default_root_window();
            gdk_window_get_device_position(root_window,mouse,&gx,&gy,&mask);
            buttons=((mask&GDK_BUTTON1_MASK)?1:0)|((mask&GDK_BUTTON3_MASK)?2:0)|((mask&GDK_BUTTON2_MASK)?4:0);
            valid=gx>=0 && gy>=0 && (!wayland || gx!=0 || gy!=0);
        }
    }
    if(bridge) {
        gx=int(bridge_pos.x); gy=int(bridge_pos.y);
        if(bridge_mask>=0)buttons=bridge_mask;
        valid=true;
    }
    pointer_valid=valid;
    if(xd && can_sample() && !a.testing && p.spot==-1 && a.prefs.find_space &&
       !a.prefs.reduced && now()>=next_focus) {
        Window focus=0;
        int revert=0;
        XGetInputFocus(xd,&focus,&revert);
        focus_id=static_cast<int>(focus);
        next_focus=now()+.25;
    }
    auto m=valid?gdk_display_get_monitor_at_point(d,gx,gy):primary;
    if(p.spot>=0)m=(p.monitor>=0 && p.monitor<total)?gdk_display_get_monitor(d,p.monitor):primary;
    if(!m)m=primary;
    for(int i=0;i<total;++i)if(gdk_display_get_monitor(d,i)==m)display=i;
    scale=clamp(gdk_monitor_get_scale_factor(m),1,2);
    if(layer)gdk_monitor_get_geometry(m,&bounds);else gdk_monitor_get_workarea(m,&bounds);
    const bool span=x11 && !layer && total>1 && (p.spot==-1 || p.spot==-2);
    const auto previousOutput=output;
    output=bounds;
    if(span) {
        // Query the other work areas only on topology changes or a slow
        // refresh. Rebuilding vectors on every input tick adds latency.
        double t=now();
        if(total!=layout_count || m!=monitor || t>=layout_check || a.reset ||
           !gdk_rectangle_equal(&output,&previousOutput)) {
            std::vector<GdkRectangle> work;
            work.reserve(total);
            bool changed=int(path.areas.size())!=total;
            for(int i=0;i<total;i++) {
                auto device=gdk_display_get_monitor(d,i);
                GdkRectangle area{};
                if(device==m)area=output;
                else if(device)gdk_monitor_get_workarea(device,&area);
                work.push_back(area);
                if(!changed) {
                    auto old=path.areas[i];old.x+=path.stage.x;old.y+=path.stage.y;
                    changed=!gdk_rectangle_equal(&area,&old);
                }
            }
            if(changed) {
                bool had=!path.areas.empty();
                if(path.layout(work) || had)a.reset=true;
            }
            layout_count=total;layout_check=t+1;
        }
        if(!path.areas.empty())bounds=path.stage;
    } else if(layout_count) {
        path.clear();layout_count=0;a.reset=true;
    }
    if(m!=monitor) {
        monitor=m;
        if(path.areas.empty())a.reset=true;
    }
    if(bounds.width<100 || bounds.height<100)return false;
    if(valid)pos={double(gx-bounds.x),double(gy-bounds.y)};
    else if(!prev_time || a.reset)pos={bounds.width*.83,bounds.height*.80};
    local=pos;
    return true;
}
}
