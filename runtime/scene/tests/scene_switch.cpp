// Headless, synthetic inputs. Exercise shared ball geometry and storage eviction
// in both directions (group -> individual -> group -> individual -> other).
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <psapi.h>
#include "../paw_scene.h"
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#pragma comment(lib,"gdi32.lib")
#pragma comment(lib,"user32.lib")
#pragma comment(lib,"psapi.lib")

static int acquired, returned, layers;
static void require(bool ok,const char *what) {
    if (ok) return;
    fprintf(stderr,"Switch test failed after %d layers: %s\n",layers,what);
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

static uint64_t digest=14695981039346656037ULL;
static uint64_t sample(const PawSurface &s) {
    require(s.hdc && s.pixels && s.w>0 && s.h>0 && s.stride>=4*s.w && s.alpha>0,"missing surface");
    auto hash=14695981039346656037ULL;
    // Group canvases reserve headroom. Ignore stale pixels outside the visible frame.
    for (int y=0;y<s.h;y++) for (int x=0;x<s.w*4;x++)
        hash=(hash^s.pixels[size_t(y)*s.stride+x])*1099511628211ULL;
    digest=(digest^hash)*1099511628211ULL;
    ++layers;
    return hash;
}
static DWORD report(const char *phase) {
    auto process=GetCurrentProcess();
    PROCESS_MEMORY_COUNTERS_EX memory{};
    require(GetProcessMemoryInfo(process,(PROCESS_MEMORY_COUNTERS*)&memory,sizeof(memory))!=0,"GetProcessMemoryInfo");
    constexpr DWORD size=1024*1024;
    auto ws=(PSAPI_WORKING_SET_INFORMATION*)VirtualAlloc(nullptr,size,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE);
    require(ws && QueryWorkingSet(process,ws,size),"QueryWorkingSet");
    size_t pages=0;
    for (size_t k=0;k<ws->NumberOfEntries;k++) if (!ws->WorkingSetInfo[k].Shared) ++pages;
    VirtualFree(ws,0,MEM_RELEASE);
    SYSTEM_INFO sys{};
    GetSystemInfo(&sys);
    DWORD gdi=GetGuiResources(process,GR_GDIOBJECTS);
    printf("%s,%.3f,%.3f,%.3f,%lu,%d,%d,%d,%016llx\n",phase,pages*sys.dwPageSize/1048576.,
        memory.PrivateUsage/1048576.,memory.WorkingSetSize/1048576.,gdi,acquired,acquired-returned,layers,digest);
    return gdi;
}

int wmain(int argc,wchar_t **argv) {
    if (argc!=2) return 2;
    auto path=std::filesystem::absolute(argv[1]);
    require(std::filesystem::create_directory(path),"a fresh profile directory is required");
    paw_scene_set_dib(create,release);
    auto scene=paw_scene_create((const uint16_t*)path.c_str(),nullptr);
    require(scene!=nullptr,"scene create");
    PawInput in{};
    in.work={-1920,-250,0,810}; in.x=-1000; in.y=320;
    in.dpi=1; in.time=12; in.dt=1./60; in.distance=1; in.policy=4;
    in.flags=PAW_PAINT|PAW_OUTLINE|PAW_KEEP_CLEAR|PAW_YARN|PAW_TOY_REACTION;
    auto step=[&] {
        PawOutput out{};
        in.time+=in.dt;
        require(paw_scene_step(scene,&in,&out)==1,"scene step");
        return out;
    };
    puts("phase,private_ws_mib,commit_mib,working_mib,gdi,allocated_dibs,live_dibs,layers,pixel_hash");
    // Same-length saves must invalidate cached tint even within one clock tick.
    uint64_t tints[2]{};
    for (int i=0;i<16;i++) {
        std::ofstream o(path/"outfits-v1.txt",std::ios::binary);
        o<<"0 Natural None None "<<(i%2?"ff653355":"ffacafa0")
         <<" 00000000 00000000 00000000 00000000 00000000 00000000 00000000 00000000\n";
        o.close();
        PawRole r{};
        require(o.good() && paw_scene_reload(scene,&r)==1,"tint reload");
        auto next=sample(step().cat);
        if (i<2) tints[i]=next;
        else require(tints[i%2]==next,"stale or inconsistent tint");
    }
    require(tints[0]!=tints[1],"tint did not change");
    report("wardrobe");
    constexpr int roles[][2]={{2,40},{2,26},{2,40},{2,29},{2,25},{1,0},{3,0},{0,0}};
    DWORD warm=0;
    for (int n=0;n<96;n++) {
        const auto &role=roles[n%8];
        require(paw_scene_config(scene,role[0],role[1],1,-1,0,0,0,nullptr)==1,"switch partner");
        for (int f=0;f<4;f++) {
            in.x=-1200+20*f;
            auto out=step();
            if (role[0]==0 || role[0]==3) sample(out.cat);
            if (role[0]!=0) sample(out.figures);
        }
        if (n==7) warm=report("switch8");
        if (n==31) report("switch32");
    }
    require(report("switch96")<=warm+2,"GDI growth after warm-up");
    paw_scene_destroy(scene);
    paw_scene_set_dib(nullptr,nullptr);
    report("destroy");
    require(acquired>0 && acquired==returned && layers==16+96*4+12*4,"DIB or layer count");
    return 0;
}
