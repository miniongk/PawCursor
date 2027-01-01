#pragma once

#include <gtk/gtk.h>
#include <gdk/gdkx.h>
#include <gdk/gdkwayland.h>
#include <json-c/json.h>
#include <algorithm>
#include <array>
#include <cstddef>
#include <cstdint>
#include <cmath>
#include <cstring>
#include <memory>
#include <map>
#include <string>
#include <vector>
#include "monitor_path.hpp"
#include "../../native/PawHost.h"
#ifdef PAW_PACKS
#include "../../native/StudioBridge.h"
#include <atomic>
#include <thread>
#endif

namespace paw {
using std::string;
using std::to_string;
using std::array;
using std::max;
using std::min;
using std::clamp;

// Layout shared with the scene renderer in macos/Engine/Simulation.cs.
// Print, long hair, hat, collar, then nine ARGB overrides (zero inherits).
using Look=array<int32_t,13>;
using Looks=std::map<int,Look>;
struct Tick {
    double width,height,scale,x,y,dt,pin_x,pin_y;
    int kind,id,size,spot,flags,buttons,scroll,action,toy,volume;
    int display,left,top,foreground;
    array<Look,5> look{};
};
struct Plane {
    unsigned char* pixels;
    double left,top,width,height;
    int w,h,stride;
};
struct Frame {
    Plane front,back;
    double alpha;
    int sounds,rest,holding,samples,sample_tenths,sample_state;
    const uint8_t* wav;
    int32_t wav_length;
};
using Step = PawSceneStep;
#ifdef PAW_PACKS
using PackHook = int (*)(int op,const char* path,char* out,int capacity);
#endif
static_assert(sizeof(Tick)==384 && sizeof(Plane)==56 && sizeof(Frame)==160);
static_assert(offsetof(Tick,look)==120 && offsetof(Frame,wav)==144);
enum Flag { Stage=1, Reset=2, Inside=4, Grab=8, ToyPlay=16,
            Drag=32, Reduced=64, NoPointer=128, MenuOpen=256, LeftHeld=512,
            DistanceBit=1024, SampleSpace=4096, Precision=8192, NoOutline=16384, HasLook=32768,
            TextPointer=65536, PointerPolicy=131072, AllowOverlap=1<<21, YarnEnabled=1<<22,
            ShapeUnavailable=1<<23, ReservedArea=1<<24 };
enum AudioEvent { StopVoice=1<<16, WavVoice=1<<17 };
enum Kind { Cats, Bubu, Balls, Duo };
constexpr int count[]={89,23,16,1};
constexpr int panda=12, cameo=13;
constexpr int test_voice=99;
inline double now() { return g_get_monotonic_time()/1e6; }
inline bool env(const char* name) { auto v=g_getenv(name); return v && *v; }
inline string take(gchar *s) { string r=s?s:"";g_free(s);return r; }
inline json_object* get(json_object* obj,const char* key) {
    return json_object_is_type(obj,json_type_object)?json_object_object_get(obj,key):nullptr;
}
inline int items(json_object* arr) {
    return json_object_is_type(arr,json_type_array)?int(json_object_array_length(arr)):0;
}
inline json_object* at(json_object* arr,int i) { return i>=0 && i<items(arr)?json_object_array_get_idx(arr,i):nullptr; }
inline const char* str(json_object* s) { return s ? json_object_get_string(s) : ""; }

struct Pick {
    int kind=0,index=0,size=1,spot=-1,monitor=-1;
    double x=.74,y=.72;
    int choice() const { return spot==-3 ? 7 : spot==-2 ? 6 : spot+1; }
    void choose_spot(int mode) { spot=mode==7 ? -3 : mode==6 ? -2 : mode-1; }
    int art() const { return kind==Bubu && index>=2 ? index+2 : kind==Balls ? index+25 : index; }
    bool band() const { return kind==Balls && index==15; }
    int style_id() const { return kind==Duo?-1:kind==Cats?index:256+art(); }
    bool operator==(const Pick& r) const {
        return kind==r.kind && index==r.index && size==r.size && spot==r.spot &&
            monitor==r.monitor && x==r.x && y==r.y;
    }
};
#ifdef PAW_PACKS
// Added cats have dense drawing indices 89..255. Persist only their stable
// package names. Indices >=256 remain reserved for the original figure art.
struct PackKeys {
    std::vector<string> keys;
    int id(const string& key) const;
    string key(int id) const;
    int remap(int id,const PackKeys& next) const;
    static bool valid(const string& key);
    bool parse(json_object* table,int total);
};
struct Resources;
#endif
struct Settings {
    string dir;
    array<Pick,4> slots{{{Cats},{Bubu},{Balls,15},{Duo}}};
    Pick previous;
    array<int,4> gain{{35,35,35,35}};
    int active=0,lang=2,toy=0,distance=0;
    bool reduced=false,find_space=false,outline=true;
    bool keep_clear=true;
    int pointer_policy=4;
    Looks looks;
    bool has_previous=false,muted=false,paused=false,trail=true,play=true,yarn=true,windowed=false;
    const Pick& current() const { return slots[active]; }
    void choose(Pick p);
    void load(string directory);
    bool save() const;
#ifdef PAW_PACKS
    bool check_updates=true;
    int update_source=0;
    int64_t update_stamp=0;
    PackKeys packs;
    string selected_pack,previous_pack;
    std::map<string,Look> unavailable;
    void load_packs(GKeyFile* file);
    void save_packs(GKeyFile* file) const;
    void bind(const Resources& next);
#endif
};
struct Style {
    Look original{};
    array<int32_t,9> palette{};
    std::vector<int> parts,patterns;
    bool hair=false;
    bool allows(int part) const { return std::find(parts.begin(),parts.end(),part)!=parts.end(); }
    bool valid(const Look& look) const;
};
struct Line {
    string zh,en;
    std::vector<int> ids;
};
struct Group {
    string key,zh,en;
    std::vector<Line> lines;
};
struct Resources {
    string root;
    json_object* catalog=nullptr;
    std::vector<GdkPixbuf*> thumbs[3];
    GdkPixbuf *toys[7]{},*icon=nullptr;
    std::vector<Group> groups;
    std::map<int,Style> styles;
    std::vector<int> group_of,line_of;
    int size(int kind) const { return kind==Cats?int(group_of.size()):count[kind]; }
#ifdef PAW_PACKS
    PackKeys packs;
    // Indexed by Pick::style_id(), including the gaps in the figure artwork.
    // Keep a marker only. Each slot owns exactly one current thumbnail.
    array<bool,256+25+count[Balls]> stock_views{};
    bool stage(const Resources& live,const string& dir,Settings& next);
    void publish(Resources& next);
#endif
    ~Resources();
    bool init(string dir,Settings &s);
    bool load_catalog(Settings &s);
    void bind(Settings& s) const;
    GdkPixbuf* thumb(Pick p) const { return p.kind==Duo?nullptr:thumbs[p.kind][p.index]; }
    bool custom(const string& path, const string& save_to={});
};
class Sound {
    struct Impl;
    std::unique_ptr<Impl> impl;
public:
    Sound();
    ~Sound();
    bool init(Resources& art);
    void play(int bits,int gain,const uint8_t* wav=nullptr,int length=0);
    void stop();
    int requests() const;
    int written() const;
    int waves() const;
};
struct Studio;
struct Desktop;
#ifdef PAW_PACKS
struct App;
static_assert(sizeof(StudioIO)==8376 && offsetof(StudioIO,text)==184);
struct Home {
    App* a=nullptr;
    StudioCallback api=nullptr;
    GtkWidget *window=nullptr,*canvas=nullptr,*entry=nullptr,*toast=nullptr;
    cairo_surface_t *view=nullptr,*gift=nullptr;
    GdkMonitor* drop_screen=nullptr;
    double tick_at=0,pulse_at=0,check_at=0,activity=0,x=0,y=0;
    double opacity=1;
    int tx=-1,ty=-1,tw=0,th=0,cursor=-1;
    int width=1080,height=720,density=1;
    bool visible=false,parked=false,changing=false,selectable=false,choosing=false;
    bool locked=false,sleeping=false,login=false,fullscreen=false;
    bool failed=false,notice=false,mini_offer=false;
    GDBusConnection *session=nullptr,*system=nullptr;
    guint watch_lock=0,watch_sleep=0;
    void init(App& app,bool autostart);
    void build();
    StudioIO state();
    bool send_stock();
    bool send(int op,StudioIO& io,GdkEventButton* mouse=nullptr);
    void present(bool resume=false,bool offer=false);
    void park();
    void request_close();
    void close(bool restore=true);
    void sync();
    void frame();
    void edit(const StudioIO& io);
    void photo(const char* name);
    void pointer(GtkWidget*,int action,double px,double py,int delta,guint mods,GdkEventButton* mouse=nullptr);
    void keys(GdkEventKey* key,bool& used);
    void sound();
    void suspend();
    void poll();
    void show_gift(const StudioIO& io);
    void hide_gift();
    void clear();
    bool verify();
};
// Checks and confirmed downloads run on a single worker. Cancellation and
// progress are non-blocking bridge operations invoked on GTK's main thread.
using UpdateCall=int (*)(int op,int source,int format,int ticket,uint8_t* out,int capacity);
struct Updates {
    enum class Phase { Idle, Checking, Latest, Available, Downloading, Verified, Installed, CheckFailed, Retry };
    enum Scope { Automatic=1, Companions=5, Application=6 };
    App* host=nullptr;
    UpdateCall call=nullptr;
    Phase phase=Phase::Idle;
    Scope scope=Automatic;
    int preferred=2,package=4,actual=0,ticket=0,progress=-1,total=0,added=0;
    int64_t bytes=0;
    string version,filename,download;
    bool offline=true,background=false,cancelled=false,app_available=false;
    guint timer=0,poll=0;
    GtkWidget *dialog=nullptr,*bar=nullptr;
    std::thread worker;
    std::atomic<bool> finished{false};
    array<uint8_t,8192> output{};
    int length=0;
    bool busy() const {return phase==Phase::Checking || phase==Phase::Downloading;}
    void init(App& app,const string& exe);
    void clear();
    void schedule(int seconds);
    void cancel();
    void check(Scope request);
    void run(bool fetch);
    void complete();
    void dismiss();
    void confirm();
    void action(Scope request);
    void present(Scope request);
    void configure(bool enabled,int source);
    string status() const;
    const char* caption(Scope request,bool dynamic=true) const;
    static int region(const string& locale);
    static int target(const string& exe,bool deb,const string& distro);
    static bool due(const Settings& s,int64_t stamp);
};
#endif
struct App {
    Step step;
    GtkApplication *application=nullptr;
    Settings prefs;
    Resources res;
    Sound audio;
    Studio *ui=nullptr;
    Desktop *desk=nullptr;
    GtkWidget *tray_menu=nullptr;
    GtkStatusIcon *tray=nullptr;
    GObject *indicator=nullptr;
    bool started=false,testing=false,failed=false,menu_open=false,has_hotkey=false;
    bool preview=false,inside=false,reset=true,drag=false,save_error=false;
    int pressed=0,wheel=0,action=0,held=0,down=0,frames=0,last_monitor=-1;
    double last_wheel=0;
    PawTimeline timeline{};
    Point pointer{},anchor{},old{};
    Frame picture{};
    Tick request{};
    Pick draft;
    Looks fitting;
    bool outline=true;
    GSource* clock=nullptr;
    gint64 last_wake=0;
    guint save_id=0;
    bool measuring=false,output_unavailable=false;
    guint64 wakes=0,scene_us=0,studio_frames=0,studio_us=0;
    string mode,qa;
    const char* word(const char* key,int index=-1) const;
    const char* local(const char* cn,const char* tw,const char* en,const char* jp,const char* kr) const {
        const char* a[]={cn,tw,en,jp,kr}; return a[prefs.lang];
    }
    const char* name(Pick p) const;
    const char* move(Pick p,int action) const;
    void change();
    void save();
    void restart();
    void watch_window(GtkWidget* window);
    void wake(bool motion=false);
    void schedule();
    bool suspended() const;
    bool scene_visible() const;
    void react(int buttons,int scroll);
    bool advance(bool force=false);
    void open();
    void close(bool apply=false);
    void pause(bool pause);
    void mute();
    void back();
    void quit();
    void menu();
    void install_tray();
    int command(GApplicationCommandLine* line,const string& cmd);
    bool init();
    void dispose();
    void smoke();
#ifdef PAW_PACKS
    Updates updates;
    Home home;
    void editor();
    PackHook pack_hook=nullptr;
    double pack_at=0;
    bool pack_dialog=false;
    string preview_key,test_wave_hash;
    int pack_call(int op,const string& path,string& out);
    int poll_packs();
    bool import_pack(const string& path,string& error);
    void choose_pack();
    void open_packs();
    const char* pack_label(bool folder) const;
#endif
};
using Handler=void(*)(App&);
struct Studio {
    App &a;
    GtkWidget *win=nullptr,*root=nullptr,*canvas=nullptr,*badge=nullptr,*title=nullptr,*subtitle=nullptr;
    GtkWidget *gain=nullptr,*percent=nullptr,*content=nullptr,*tabs=nullptr,*sizes=nullptr,*main_button=nullptr;
    GtkWidget *mini=nullptr,*mini_canvas=nullptr,*mini_open=nullptr,*mute_box=nullptr,*pause_text=nullptr,*backend=nullptr;
    int page=0,section=0;
#ifdef PAW_PACKS
    GtkWidget *update_text=nullptr,*update_app=nullptr,*update_companions=nullptr,*update_list=nullptr;
    void update_controls(GtkWidget* parent);
    bool autostart_enabled() const;
    bool autostart(bool enable);
    bool verify_autostart();
    void update_status();
    int gallery_page=0,preset_page=0;
    string draft_pack;
    void locate(int kind,int index);
    void catalog_changed(const PackKeys& old);
#endif
    bool detail=false;
    GtkWidget* voice=nullptr;
    std::map<int,int> last_preset;
    std::map<int,std::vector<Look>> undo,redo;
    array<Pick,4> drafts;
    explicit Studio(App& host):a(host){}
    void build();
    void view();
    void select(int kind,int index);
    void pick(Pick p);
    void partners(GtkWidget* box);
    void gallery(GtkWidget* box);
    void customize(GtkWidget* box);
    Look current_look() const;
    void edit(Look look,bool history=true);
    void restore(bool forward);
    void outline_control(GtkWidget* box);
    void actions(GtkWidget* box);
    void toys(GtkWidget* box);
    void settings(GtkWidget* box);
    void pose(int action);
    void title_text();
    void refresh_volume();
    void events(GtkWidget* canvas);
    void import_toy();
    void show_mini();
    void mini_title();
    void clear();
    void draw(GtkWidget* area,cairo_t* cr,bool mini);
};
struct Desktop {
    App &a;
    explicit Desktop(App& host):a(host){}
    bool x11=false,wayland=false,layer=false,raw=false,bridge=false,watching=false;
    bool pointer_valid=false,raw_motion=false;
    int focus_id=0;
    double next_focus=0;
    GtkWidget* planes[3]{};
    GtkWidget* sheet=nullptr;
    GdkMonitor* monitor=nullptr;
    GdkRectangle bounds{};
    int scale=1,bridge_mask=0;
    unsigned bridge_updates=0;
    double prev_time=0,bridge_time=0,last_motion=0;
    Point pos{},bridge_pos{},toy_pos{};
    int toy=0;
    std::vector<Point> trail;
    guint bridge_id=0,bus_name=0;
    GDBusNodeInfo *iface=nullptr;
    Display* xd=nullptr;
    int cursor_event=-1;
    bool text_cursor=false,precision_cursor=false,named_cursor=false;
    Window root=0;
    int xi=-1,key=0;
    guint x_source=0;
    GdkMonitor* mapped_monitor=nullptr;
    double raised=0;
    GdkRectangle damage[3]{};
    cairo_surface_t* masks[3]{};
    cairo_region_t* shapes[3]{};
    MonitorPath path;
    GdkRectangle output{}; // selected monitor, for the courier and its input region
    double layout_check=0;
    int layout_count=0;
    Point plane_shift{};
    Point toy_origin{};
    int toy_width=0,toy_height=0;
    bool init();
    void clear();
    void hide();
    void conceal();
    void track(bool enable);
    void listen(bool motion);
    bool mini() const {return a.prefs.windowed || (!x11 && !layer);}
    bool can_sample() const {return x11 && !wayland && !mini();}
    bool follow() const {return !wayland || bridge;}
    bool sample(Pick p,Point& local,int& down,int& display);
    void present();
    void paint(cairo_t* cr,int part);
    void paint_toy(cairo_t* cr,Point origin);
    void accessory(Point p,int id);
    void input_x11();
    void classify_cursor(const string& shape);
    void pump_x11();
#ifdef PAW_PACKS
    void place_gift(GtkWidget* w,int x,int y,bool initialize);
#endif
    void release_x11();
    void signal(const char* data);
    void describe();
};
void image(cairo_t* cr,GdkPixbuf* b,double x,double y,double size,bool cache=false);
void blit(cairo_t* cr,const Plane& p,double x,double y,double alpha);
void style();
bool drawable(GtkWidget* widget);
void preferred_backend();
}
