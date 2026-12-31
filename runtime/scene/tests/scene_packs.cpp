// Measure catalogue costs in isolation. Neither rasterization nor sound playback
// runs here. Pass a new temporary profile, then the same one with --warm.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <psapi.h>
#include "../paw_scene.h"
#include <chrono>
#include <filesystem>
#include <fstream>
#include <cstdlib>
#include <cstdio>
#pragma comment(lib,"psapi.lib")
namespace fs=std::filesystem;
using Clock=std::chrono::steady_clock;

static void require(bool ok,const char* message){
    if(ok)return;
    const char *detail=paw_scene_error();
    fprintf(stderr,"%s %s\n",message,detail?detail:"");
    exit(1);
}
static void sample(const char *label,Clock::time_point start,int n=1){
    double ms=std::chrono::duration<double,std::milli>(Clock::now()-start).count()/n;
    PROCESS_MEMORY_COUNTERS_EX info{};
    auto h=GetCurrentProcess();
    require(GetProcessMemoryInfo(h,(PROCESS_MEMORY_COUNTERS*)&info,sizeof(info))!=0,"memory");
    constexpr DWORD bytes=1048576;
    auto ws=(PSAPI_WORKING_SET_INFORMATION*)VirtualAlloc(nullptr,bytes,MEM_COMMIT|MEM_RESERVE,PAGE_READWRITE);
    require(ws&&QueryWorkingSet(h,ws,bytes),"working set");
    size_t pages=0;
    for(size_t i=0;i<ws->NumberOfEntries;i++)pages+=!ws->WorkingSetInfo[i].Shared;
    VirtualFree(ws,0,MEM_RELEASE);
    printf("%s,%.4f,%zu,%zu\n",label,ms,pages*4,info.PrivateUsage/1024);
}
int wmain(int argc,wchar_t **argv){
    if(argc!=2&&argc!=3)return 2;
    fs::path profile=fs::absolute(argv[1]);
    bool warm=argc==3&&!wcscmp(argv[2],L"--warm");
    require(warm?fs::is_regular_file(profile/".isolated-catalogue"):!fs::exists(profile),"isolated profile");
    puts("stage,mean_ms,private_ws_kib,committed_kib");
    sample("base",Clock::now());
    auto start=Clock::now();
    PawRole role{};
    void *scene=paw_scene_create((const uint16_t*)profile.c_str(),&role);
    require(scene&&role.kind==0&&role.id==0,"initial role");
    sample("create",start);
    if(!warm)std::ofstream(profile/".isolated-catalogue")<<"1";
    const auto selected=profile/"partners.txt";
    std::ofstream(selected)<<"2,0,0,2,2,2,2\n0,0,1,-1,0,0@grove.axolotl-peach\n1,0,1,-1,0,0\n2,40,1,-1,0,0\n3,0,1,-1,0,0\n";
    start=Clock::now();
    require(paw_scene_reload(scene,&role)&&role.id>0,"external partner");
    sample("external",start);
    const int guest=role.id;
    start=Clock::now();
    for(int i=0;i<100;i++)
        require(paw_scene_config(scene,0,i%2==0?0:guest,1,-1,0,0,0,nullptr)!=0,"config");
    sample("switch_100",start,100);
    start=Clock::now();
    for(int i=0;i<20;i++)require(paw_scene_reload(scene,&role)&&role.id==guest,"preferences");
    sample("settings_20",start,20);
    start=Clock::now();
    for(int i=0;i<12;i++)require(paw_scene_reload_packs(scene,&role)&&role.id==guest,"rescan");
    sample("rescan_12",start,12);
    fs::remove(selected);
    start=Clock::now();
    require(paw_scene_reload_packs(scene,&role)&&role.id==0,"back to stock");
    sample("stock",start);
    start=Clock::now();
    paw_scene_destroy(scene);
    sample("destroy",start);
}
