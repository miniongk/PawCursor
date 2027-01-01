#include "paw.hpp"

namespace paw {
namespace {
int mask(guint button) { return button==1?1:button==3?2:button==2?4:0; }
void clip(cairo_t* cr,double w,double h,double r) {
    cairo_new_sub_path(cr);
    cairo_arc(cr,w-r,r,r,-G_PI_2,0);
    cairo_arc(cr,w-r,h-r,r,0,G_PI_2);
    cairo_arc(cr,r,h-r,r,G_PI_2,G_PI);
    cairo_arc(cr,r,r,r,G_PI,G_PI+G_PI_2);
    cairo_close_path(cr);
    cairo_clip(cr);
}
void glow(cairo_t* cr,double x,double y,double outer) {
    cairo_save(cr);
    cairo_translate(cr,x,y);
    cairo_scale(cr,outer,outer);
    cairo_move_to(cr,0,-1);
    cairo_curve_to(cr,.08,-.2,.3,-.1,1,0);
    cairo_curve_to(cr,.3,.1,.08,.2,0,1);
    cairo_curve_to(cr,-.08,.2,-.3,.1,-1,0);
    cairo_curve_to(cr,-.3,-.1,-.08,-.2,0,-1);
    cairo_fill(cr);
    cairo_restore(cr);
}
}
void Studio::events(GtkWidget* area) {
    gtk_widget_add_events(area,GDK_ENTER_NOTIFY_MASK|GDK_LEAVE_NOTIFY_MASK|GDK_POINTER_MOTION_MASK|
        GDK_BUTTON_PRESS_MASK|GDK_BUTTON_RELEASE_MASK|GDK_SCROLL_MASK|GDK_SMOOTH_SCROLL_MASK);
    g_signal_connect(area,"draw",G_CALLBACK(+[](GtkWidget* w,cairo_t* cr,gpointer data)->gboolean{
        auto ui=static_cast<Studio*>(data);
        ui->draw(w,cr,w==ui->mini_canvas);
        return TRUE;
    }),this);
    g_signal_connect(area,"event",G_CALLBACK(+[](GtkWidget*,GdkEvent* e,gpointer data)->gboolean{
        auto& a=static_cast<Studio*>(data)->a;
        if(e->type==GDK_LEAVE_NOTIFY){a.inside=false;a.held=0;a.wake(true);return FALSE;}
        if(e->type!=GDK_ENTER_NOTIFY && e->type!=GDK_MOTION_NOTIFY && e->type!=GDK_BUTTON_PRESS &&
           e->type!=GDK_BUTTON_RELEASE && e->type!=GDK_SCROLL)return FALSE;
        a.inside=true;
        a.wake(true);
        gdk_event_get_coords(e,&a.pointer.x,&a.pointer.y);
        if(e->type==GDK_BUTTON_PRESS) {
            int b=mask(e->button.button);
            a.held|=b;
            a.react(b,0);
        }
        if(e->type==GDK_BUTTON_RELEASE)a.held&=~mask(e->button.button);
        if(e->type==GDK_SCROLL){
            double dy=e->scroll.direction==GDK_SCROLL_SMOOTH?e->scroll.delta_y:
                      e->scroll.direction==GDK_SCROLL_UP?-1:e->scroll.direction==GDK_SCROLL_DOWN?1:0;
            if(dy)a.react(0,dy>0?120:-120);
        }
        return TRUE;
    }),this);
}
void Studio::draw(GtkWidget* area,cairo_t* cr,bool small) {
    double w=gtk_widget_get_allocated_width(area),h=gtk_widget_get_allocated_height(area);
    cairo_save(cr);
    clip(cr,w,h,small?0:17);
    auto gradient=cairo_pattern_create_linear(0,0,w*.43,h);
    cairo_pattern_add_color_stop_rgb(gradient,0,.996,.955,.895);
    cairo_pattern_add_color_stop_rgb(gradient,1,.986,.882,.810);
    cairo_set_source(cr,gradient);cairo_paint(cr);
    cairo_pattern_destroy(gradient);
    cairo_set_source_rgba(cr,1,.998,.965,.46);
    cairo_move_to(cr,0,h*.81);
    cairo_curve_to(cr,w*.36,h*.68,w*.72,h*.87,w,h*.71);
    cairo_line_to(cr,w,h);cairo_line_to(cr,0,h);
    cairo_fill(cr);
    cairo_set_source_rgba(cr,.925,.525,.283,.48);
    glow(cr,.155*w,.26*h,9);
    glow(cr,.81*w,.185*h,6);
    cairo_set_source_rgba(cr,1,.996,.95,.95);
    glow(cr,.855*w,.355*h,11);
    glow(cr,.21*w,.165*h,5);
    if(a.picture.front.pixels && (a.request.flags&Stage) && a.preview!=small) {
        cairo_scale(cr,w/a.request.width,h/a.request.height);
        blit(cr,a.picture.front,0,0,1);
        a.desk->paint_toy(cr,{});
    }
    cairo_restore(cr);
}
void Studio::mini_title(){
    if(!mini_open)return;
    auto label=a.word("show");
#ifdef PAW_PACKS
    if(a.home.mini_offer)label=a.local("有新卡包 · 点击查看","有新卡包 · 點擊查看",
        "New pack · View","新しいパックを見る","새 카드 팩 보기");
#endif
    gtk_button_set_label(GTK_BUTTON(mini_open),label);
}
void Studio::show_mini() {
    if(!mini) {
        mini=gtk_application_window_new(a.application);
        a.watch_window(mini);
        gtk_style_context_add_class(gtk_widget_get_style_context(mini),"paw");
        gtk_window_set_title(GTK_WINDOW(mini),"PawCursor");
        gtk_window_set_default_size(GTK_WINDOW(mini),370,290);
        gtk_window_set_keep_above(GTK_WINDOW(mini),TRUE);
        auto v=gtk_box_new(GTK_ORIENTATION_VERTICAL,0);
        gtk_container_add(GTK_CONTAINER(mini),v);
        mini_canvas=gtk_drawing_area_new();
        gtk_widget_set_size_request(mini_canvas,230,190);
        gtk_box_pack_start(GTK_BOX(v),mini_canvas,TRUE,TRUE,0);
        events(mini_canvas);
        mini_open=gtk_button_new();
        gtk_box_pack_start(GTK_BOX(v),mini_open,FALSE,FALSE,0);
        g_signal_connect(mini_open,"clicked",G_CALLBACK(+[](GtkWidget*,gpointer p){
            auto& app=static_cast<Studio*>(p)->a;
#ifdef PAW_PACKS
            if(app.home.mini_offer&&!app.home.failed&&!app.preview){
                app.home.present(false,true);return;
            }
#endif
            app.open();
        }),this);
        g_signal_connect(mini,"delete-event",G_CALLBACK(+[](GtkWidget*,GdkEvent*,gpointer data)->gboolean{
            static_cast<Studio*>(data)->a.quit();
            return TRUE;
        }),this);
    }
    mini_title();
    gtk_widget_show_all(mini);
}
void Studio::clear() {
    if(win)gtk_widget_destroy(win);
    if(mini)gtk_widget_destroy(mini);
    win=mini=mini_open=nullptr;
}
}
