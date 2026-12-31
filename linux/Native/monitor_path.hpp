#pragma once
#include <algorithm>
#include <cmath>
#include <vector>

namespace paw {
struct Point { double x=0,y=0; };

// All coordinates here are logical, relative to the shared work area.
// The scene keeps a single origin even when GTK changes the active output.
struct MonitorPath {
    struct Seam { bool vertical; int line,lo,hi; };
    std::vector<Seam> seams;
    std::vector<GdkRectangle> areas;
    GdkRectangle stage{};
    Point previous{},velocity{};
    bool tracking=false;
    double stamp=0,takeoff=-10;

    void reset() {
        tracking=false; velocity={}; takeoff=-10;
    }
    void clear() {
        reset(); areas.clear(); seams.clear(); stage={};
    }
    bool layout(const std::vector<GdkRectangle>& work) {
        clear();
        if(work.size()<2)return false;
        int l=work[0].x,t=work[0].y,r=l,bottom=t;
        for(auto m:work) {
            if(m.width<100 || m.height<100)return false;
            l=std::min(l,m.x);t=std::min(t,m.y);
            r=std::max(r,m.x+m.width);bottom=std::max(bottom,m.y+m.height);
        }
        if(r-l>65536 || bottom-t>65536)return false;
        stage={l,t,r-l,bottom-t};
        for(auto m:work)areas.push_back({m.x-l,m.y-t,m.width,m.height});
        // Keep just the shared part of each edge. Panels can leave a small
        // gap, but a corner contact or a disconnected display isn't a seam.
        for(auto a:areas)for(auto b:areas) {
            int dx=b.x-(a.x+a.width),dy=b.y-(a.y+a.height);
            int x0=std::max(a.x,b.x), x1=std::min(a.x+a.width,b.x+b.width);
            int y0=std::max(a.y,b.y), y1=std::min(a.y+a.height,b.y+b.height);
            if(dx>=0 && dx<=128 && y0<y1)seams.push_back({true,b.x,y0,y1});
            if(dy>=0 && dy<=128 && x0<x1)seams.push_back({false,b.y,x0,x1});
        }
        if(seams.empty()){clear();return false;}
        return true;
    }
    // Don't let a companion disappear into the missing corner of an
    // L-shaped desktop. Inside a real work area, leave the path untouched.
    Point correction(Point c) const {
        Point best{};
        double distance=1e20;
        for(auto m:areas) {
            if(c.x>=m.x && c.x<m.x+m.width && c.y>=m.y && c.y<m.y+m.height)return {};
            double dx=std::clamp(c.x,m.x+1.,m.x+m.width-1.)-c.x;
            double dy=std::clamp(c.y,m.y+1.,m.y+m.height-1.)-c.y;
            double sq=dx*dx+dy*dy;
            if(sq<distance){distance=sq;best={dx,dy};}
        }
        return best;
    }
    double lift(Point c,Point pointer,double time,bool enabled) {
        double dt=time-stamp;
        if(!enabled || seams.empty()){reset();return 0;}
        if(!tracking || dt<=0 || dt>.25){
            reset();tracking=true;previous=c;stamp=time;return 0;
        }
        double blend=1-std::exp(-26*dt);
        velocity.x+=((c.x-previous.x)/dt-velocity.x)*blend;
        velocity.y+=((c.y-previous.y)/dt-velocity.y)*blend;
        previous=c;stamp=time;
        if(time-takeoff>.9)for(auto edge:seams) {
            double pos=edge.vertical?c.x:c.y;
            double vel=edge.vertical?velocity.x:velocity.y;
            double target=edge.vertical?pointer.x:pointer.y;
            double dist=edge.line-pos;
            if(std::abs(vel)<120 || dist*vel<=0 || (target-edge.line)*vel<0)continue;
            double lead=std::min(std::abs(vel)*.275+30,360.);
            if(std::abs(dist)>lead)continue;
            // Predict the point of intersection, not the infinite line.
            double at=edge.vertical?c.y+velocity.y*dist/vel:c.x+velocity.x*dist/vel;
            if(at>=edge.lo && at<edge.hi){takeoff=time;break;}
        }
        double phase=(time-takeoff)/.55;
        if(phase<0 || phase>=1)return 0;
        double height=std::min(64.,std::max(0.,c.y-38));
        return -height*std::sin(3.141592653589793*phase);
    }
};
}
