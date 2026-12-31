// Long-running scene-only replay. The external baseline observer supplies a
// private desktop, an isolated working directory and memory samples.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <algorithm>
#include <cmath>
#include <string>
#include "../paw_scene.h"
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#pragma comment(lib,"gdi32.lib")
#pragma comment(lib,"user32.lib")

static int acquired, returned, layers;
static void require(bool ok,const char *what) {
    if (ok) return;
    fprintf(stderr,"Soak failed after %d layers: %s (%s)\n",layers,what,paw_scene_error()?paw_scene_error():"");
    exit(1);
}

struct Lease { HDC dc; HBITMAP bitmap; HGDIOBJ old; };
static intptr_t create(int w,int h,uint8_t **pixels,intptr_t *dc) {
    BITMAPINFO info{};
    auto &b=info.bmiHeader;
    b.biSize=sizeof(b); b.biWidth=w; b.biHeight=-h; b.biPlanes=1; b.biBitCount=32;
    auto p=new Lease{};
    p->dc=CreateCompatibleDC(nullptr);
    require(p->dc!=nullptr,"CreateCompatibleDC");
    p->bitmap=CreateDIBSection(p->dc,&info,DIB_RGB_COLORS,(void**)pixels,nullptr,0);
    require(p->bitmap && *pixels,"CreateDIBSection");
    p->old=SelectObject(p->dc,p->bitmap);
    require(p->old!=nullptr,"SelectObject");
    *dc=(intptr_t)p->dc;
    ++acquired;
    return (intptr_t)p;
}
static void release(intptr_t handle) {
    auto p=(Lease*)handle;
    require(SelectObject(p->dc,p->old)==p->bitmap,"DIB was deselected");
    require(DeleteObject(p->bitmap) && DeleteDC(p->dc),"DIB release");
    delete p;
    ++returned;
}

namespace fs=std::filesystem;
struct Info { int stage,cycle; uintptr_t address; double elapsed; int side; };
static Info *data;
static HANDLE ready,ack;
static int serial,frames,rounds;
static long long sample_ticks[1200];
static int samples;
static double tick_us;
static double cpu_ms() {
    FILETIME created{},exited{},kernel{},user{};
    require(GetProcessTimes(GetCurrentProcess(),&created,&exited,&kernel,&user),"process times");
    auto ticks=[](FILETIME t){return (uint64_t(t.dwHighDateTime)<<32)|t.dwLowDateTime;};
    return (ticks(kernel)+ticks(user))/10000.;
}
static void checkpoint(const char *name){
    DWORD handles=0;
    require(GetProcessHandleCount(GetCurrentProcess(),&handles),"process handles");
    ++serial;
    std::sort(sample_ticks,sample_ticks+samples);
    auto time=[&](int pct){return samples?sample_ticks[std::min(samples-1,samples*pct/100)]*tick_us:0.;};
    printf("%d,%s,%d,%d,%d,%d,%d,%lu,%d,%.1f,%.1f,%.1f,%.1f,%.3f\n",serial,name,rounds,frames,layers,acquired,acquired-returned,handles,
        samples,time(50),time(95),time(99),time(100),cpu_ms());
    samples=0;
    fflush(stdout);
    *data={7,serial,0,0,0};
    require(SetEvent(ready)&&WaitForSingleObject(ack,20000)==0,"observer");
}
static bool visible(const PawSurface &s){
    if(!s.hdc||!s.pixels||s.w<1||s.h<1||s.w*4>s.stride||s.alpha<=0)return false;
    for(int y=0;y<s.h;y++)
        for(int x=3;x<s.w*4;x+=4)if(s.pixels[y*s.stride+x])return true;
    return false;
}
static void save(const fs::path& f,const std::string& content){
    std::ofstream out(f,std::ios::binary);
    out<<content;out.close();
    require(out.good(),"write sandbox fixture");
}

int wmain(int argc,wchar_t **argv){
    if(argc!=5)return 2;
    ready=(HANDLE)_wcstoui64(argv[2],nullptr,10);
    ack=(HANDLE)_wcstoui64(argv[3],nullptr,10);
    auto mapping=(HANDLE)_wcstoui64(argv[4],nullptr,10);
    data=(Info*)MapViewOfFile(mapping,FILE_MAP_WRITE,0,0,4096);
    require(data!=nullptr,"private observer required");
    int passes=_wtoi(argv[1]);
    require(passes>0&&passes<=128,"cycles");
    auto root=fs::absolute(L"profile");
    require(fs::create_directory(root),"new profile");
    auto fixtures=fs::absolute(argv[0]).parent_path()/L"fixtures";
    auto file=root/L"partners.txt";
    auto closet=root/L"outfits-v1.txt";
    auto selected=root/L"Companions"/L"paw.fennec-dune.paw";
    LARGE_INTEGER freq{};QueryPerformanceFrequency(&freq);tick_us=1e6/freq.QuadPart;
    checkpoint("startup");
    paw_scene_set_dib(create,release);
    PawRole role{};
    auto h=paw_scene_create((const uint16_t*)root.c_str(),&role);
    require(h&&role.kind==0&&role.id==0,"create black cat");
    PawInput in{};
    in.flags=PAW_PAINT|PAW_OUTLINE|PAW_KEEP_CLEAR|PAW_YARN|PAW_TOY_REACTION;
    in.x=-1250;in.y=512; in.time=12.; in.dt=1./60;in.distance=0;in.policy=4;
    PawMonitor screens[]={{{-1920,-140,0,920},1.f},{{0,0,2560,1400},1.5f}};
    in.monitor_count=2;in.monitors=screens;
    auto monitor=[&](int n){in.work=screens[n].work;in.dpi=screens[n].dpi;};
    monitor(0);
    auto load=[&](int kind,bool external,bool full){
        std::string line="2,"+std::to_string(kind)+",1,2,2,2,2\n0,0,1,-1,0,0";
        if(external)line+="@paw.fennec-dune";
        save(file,line+"\n1,0,1,-1,0,0\n2,40,1,-1,0,0\n3,0,1,-1,0,0\n");
        require((full?paw_scene_reload_packs(h,&role):paw_scene_reload(h,&role))!=0,"reload");
        require(!paw_scene_retry(h,nullptr)&&role.kind==kind&&(!external||role.id>0),"role resolved");
    };
    auto park=[&](){
        PawRole current{};
        require(paw_scene_park(h)&&paw_scene_park(h),"idempotent park");
        require(acquired==returned,"park retained DIB");
        require(!paw_scene_retry(h,&current)&&current.kind==role.kind&&current.id==role.id,"park changed role");
        in.time+=3.;
        checkpoint("parked");
    };
    auto batch=[&](int n,bool moving,bool jewelry){
        int trails=0;
        require(n>0&&n<=1200&&!samples,"corrupt batch");
        for(int j=0;j<n;j++){
            in.time+=in.dt;
            in.x=in.work.left+950+(moving?(int)(560*sin(.056*j)):0);
            in.y=in.work.top+520+(moving?(int)(286*cos(.04*j)):0);
            in.press=!moving||!j||jewelry?0:j%73==2?1:j%97==3?2:0;
            in.scroll=moving&&!jewelry&&j%120==9?120:0;
            PawOutput out{};
            LARGE_INTEGER begin{},end{};
            QueryPerformanceCounter(&begin);
            require(paw_scene_step(h,&in,&out)!=0,"paint");
            QueryPerformanceCounter(&end);
            sample_ticks[samples++]=end.QuadPart-begin.QuadPart;
            frames++;
            require((out.flags&PAW_RASTER)&&(out.flags&PAW_DRAWN)&&out.alpha>0,"native visible frame");
            const bool cat=role.kind==0||role.kind==3,figure=role.kind!=0;
            require(!!out.cat.pixels==cat&&!!out.figures.pixels==figure,"surface leakage");
            if(j==0||j==n-1){
                require(!cat||visible(out.cat),"empty restored animal");
                require(!figure||visible(out.figures),"empty restored figure");
            }
            if(out.trail.pixels){
                require(jewelry&&out.trail.hdc&&!(out.flags&PAW_TRAIL_STOP),"trail carried over");
                if(trails||visible(out.trail))trails++;
            }
            layers+=cat+figure+!!out.trail.pixels;
        }
        require(!jewelry||trails>0,"no track after resume");
        require(!paw_scene_retry(h,nullptr),"unexpected scene retry");
    };
    checkpoint("create");
    for(int i=0;i<3;i++){batch(1200,true,false);checkpoint("black");}
    batch(1200,false,false);checkpoint("static");park();
    fs::copy_file(fixtures/"packs"/selected.filename(),selected);
    load(0,true,true);batch(90,true,false);checkpoint("guest_v1");park();
    fs::copy_file(fixtures/"packs-v2"/selected.filename(),selected,fs::copy_options::overwrite_existing);
    load(0,true,true);batch(90,true,false);checkpoint("guest_v2");
    const char* gear="0 Natural 0 0 00000000 00000000 00000000 00000000 00000000 00000000 00000000 00000000 00000000 pc2-01010100000101\n";
    for(rounds=1;rounds<=passes;rounds++){
        save(closet,gear);
        monitor(0);load(0,false,false);
        batch(140,true,true);checkpoint("trail");park();
        monitor(1);batch(140,true,true);checkpoint("trail_resume");
        fs::remove(closet);
        load(3,false,false);batch(64,true,false);checkpoint("duo");park();
        monitor(0);batch(36,true,false);checkpoint("duo_resume");
        load(2,false,false);batch(90,true,false);checkpoint("five");park();
        batch(45,true,false);checkpoint("five_resume");
        load(1,false,false);batch(45,true,false);checkpoint("bubu");park();
        batch(20,true,false);checkpoint("bubu_resume");
        load(0,true,rounds%4==0);batch(65,true,false);checkpoint("guest");park();
        batch(35,true,false);checkpoint("guest_resume");
        load(0,false,rounds%4==0);batch(60,true,false);checkpoint("stock");park();
    }
    --rounds;
    load(0,false,true);batch(1200,true,false);checkpoint("end_black");park();
    paw_scene_destroy(h);
    paw_scene_set_dib(nullptr,nullptr);
    require(acquired==returned,"lease balance");
    checkpoint("destroy");UnmapViewOfFile(data);
}
