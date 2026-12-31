// Unthrottled, off-screen controller+raster throughput; no window presentation.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <psapi.h>
#include "../paw_scene.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <filesystem>
#include <cstdlib>
#pragma comment(lib,"gdi32.lib")
#pragma comment(lib,"user32.lib")
#pragma comment(lib,"psapi.lib")
struct Lease {HDC dc;HBITMAP image;HGDIOBJ old;};
static intptr_t alloc(int w,int h,uint8_t **pixels,intptr_t *dc) {
    BITMAPINFO bi{};
    bi.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);
    bi.bmiHeader.biWidth=w; bi.bmiHeader.biHeight=-h;
    bi.bmiHeader.biPlanes=1; bi.bmiHeader.biBitCount=32;
    auto lease = new Lease{};
    lease->dc=CreateCompatibleDC(nullptr);
    lease->image=CreateDIBSection(lease->dc,&bi,DIB_RGB_COLORS,(void**)pixels,nullptr,0);
    lease->old=SelectObject(lease->dc,lease->image);
    *dc=(intptr_t)lease->dc;
    return (intptr_t)lease;
}
static void release(intptr_t address) {
    auto p=(Lease*)address;
    SelectObject(p->dc,p->old);DeleteObject(p->image);DeleteDC(p->dc);delete p;
}
static void check(bool value) {
    if(!value){fprintf(stderr,"Native failure: %s\n",paw_scene_error());exit(1);}
}
static long long timestamp(){LARGE_INTEGER t;QueryPerformanceCounter(&t);return t.QuadPart;}
static double to_us=0;
static double cpu_us() {
    FILETIME creation,exit,kernel,user;
    GetProcessTimes(GetCurrentProcess(),&creation,&exit,&kernel,&user);
    auto read=[](FILETIME t){return t.dwLowDateTime+4294967296.*t.dwHighDateTime;};
    return (read(kernel)+read(user))*.1;
}
static void memory(const char *name,double median=0,double p95=0,double cpu=0) {
    auto h=GetCurrentProcess();
    PROCESS_MEMORY_COUNTERS_EX info{};
    GetProcessMemoryInfo(h,(PROCESS_MEMORY_COUNTERS*)&info,sizeof(info));
    constexpr DWORD n=1048576;
    auto ws=(PSAPI_WORKING_SET_INFORMATION*)VirtualAlloc(nullptr,n,MEM_COMMIT|MEM_RESERVE,PAGE_READWRITE);
    check(QueryWorkingSet(h,ws,n));
    size_t pages=0;
    for(size_t k=0;k<ws->NumberOfEntries;k++)if(!ws->WorkingSetInfo[k].Shared)pages++;
    VirtualFree(ws,0,MEM_RELEASE);
    printf("%s,%.3f,%.3f,%.3f,%.1f,%.1f,%.1f\n",name,pages/256.,info.PrivateUsage/1048576.,info.WorkingSetSize/1048576.,median,p95,cpu);
}
static void *h;
static PawInput f{};
static void run(const char *name,int kind,int id,int spot,int size,float dpi,bool paint=true) {
    check(paw_scene_config(h,kind,id,size,spot,0,0,0,nullptr)!=0);
    f.dpi=dpi;
    f.flags=PAW_OUTLINE|PAW_KEEP_CLEAR|(paint?PAW_PAINT:0);
    constexpr int n=360;
    std::array<double,n> samples{};
    double start=0;
    for(int j=-60;j<n;j++){
        f.time+=f.dt;
        f.x=(int)(1700+720*sin(f.time*2.6));f.y=(int)(1100+360*cos(f.time*3.1));
        if(!j)start=cpu_us();
        PawOutput out{};
        auto a=timestamp();
        check(paw_scene_step(h,&f,&out)!=0);
        auto b=timestamp();
        check(!paint || out.cat.hdc || out.figures.hdc);
        if(j>=0)samples[j]=(b-a)*to_us;
    }
    double cpu=(cpu_us()-start)/n;
    std::sort(samples.begin(),samples.end());
    memory(name,samples[n/2],samples[n*95/100],cpu);
}
int wmain(int argc,wchar_t **argv) {
    if(argc<2||argc>3)return 2;
    auto path=std::filesystem::absolute(argv[1]);
    bool warm=argc==3&&!wcscmp(argv[2],L"--warm");
    check(warm?std::filesystem::is_regular_file(path/".isolated-benchmark"):!std::filesystem::exists(path));
    LARGE_INTEGER frequency;QueryPerformanceFrequency(&frequency);to_us=1000000./frequency.QuadPart;
    puts("phase,private_ws_mib,commit_mib,working_mib,median_us,p95_us,cpu_us");
    memory("startup");
    paw_scene_set_dib(alloc,release);memory("aot");
    h=paw_scene_create((const uint16_t*)path.c_str(),nullptr);check(h!=nullptr);
    memory("profile");
    if(!warm)CloseHandle(CreateFileW((path/".isolated-benchmark").c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,0,nullptr));
    f.work={0,0,3840,2160};f.time=1;f.dt=1./60;f.distance=1;f.policy=4;
    run("classic_logic",0,0,-3,1,1.5f,false);
    run("classic_cat",0,0,-3,1,1.5f);
    run("classic_41",0,41,-3,1,1.5f);
    run("smart_cat",0,0,-1,1,1.0f);
    run("smart_large",0,0,-1,2,1.5f);
    run("pack",0,100,-1,1,1.25f);
    run("bubu",1,0,-1,1,1.25f);
    run("balls",2,40,-1,1,1.25f);
    run("pair",3,0,-1,1,1.25f);
    run("cat_again",0,0,-3,1,1.5f);
    for(int k=0;k<20;k++)check(paw_scene_reload(h,nullptr)!=0);
    memory("reload_20");
    paw_scene_destroy(h);paw_scene_set_dib(nullptr,nullptr);
    memory("destroy");
}
