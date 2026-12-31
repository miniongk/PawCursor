// Only reads runtime content. Locks are short-lived, in the isolated test
// directory. Refuse any existing profile to protect caller-owned preferences.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "../paw_scene.h"
#include <filesystem>
#include <fstream>
#include <string>
#include <iterator>
#include <cstdio>
#include <cstdlib>
namespace fs=std::filesystem;
static void check(bool ok,const char* name){
    if(ok)return;
    auto error=paw_scene_error();
    fprintf(stderr,"%s: %s\n",name,error?error:"");
    exit(1);
}
struct Locked {
    HANDLE handle;
    explicit Locked(const fs::path &file) : handle(CreateFileW(file.c_str(),GENERIC_READ,0,nullptr,OPEN_EXISTING,0,nullptr)){
        check(handle!=INVALID_HANDLE_VALUE,"file lock");
    }
    ~Locked(){CloseHandle(handle);}
};
static std::string read(const fs::path& file){
    std::ifstream in(file,std::ios::binary);
    check(in.good(),"missing file");
    return {std::istreambuf_iterator<char>(in),std::istreambuf_iterator<char>()};
}
static void save(const fs::path& file,const std::string& data){
    std::ofstream out(file,std::ios::binary);
    out<<data;
    check(out.good(),"profile fixture");
}
static int clips;
static void audio(void*,const uint8_t* wav,int32_t n){if(wav&&n>44)clips++;}
int wmain(int argc,wchar_t** argv){
    if(argc!=2)return 2;
    auto root=fs::absolute(argv[1]);
    check(!fs::exists(root),"use a fresh profile");
    fs::create_directories(root);
    auto content=fs::absolute(argv[0]).parent_path()/"Content";
    auto partners=root/"partners.txt";
    auto settings=root/"settings.txt";
    auto packs=root/"Companions";
    auto outfits=root/"outfits-v1.txt";
    auto closet=root/"closet.v2";
    const std::string roles="0,4,1,-1,0,0\n1,0,1,-1,0,0\n2,40,1,-1,0,0\n3,0,1,-1,0,0\n";
    const auto cat="2,0,0,2,2,2,2\n"+roles;
    const auto bubu="2,1,0,2,2,2,2\n"+roles;
    const std::string guest="2,0,0,2,2,2,2\n0,0,1,-1,0,0@grove.axolotl-peach\n1,0,1,-1,0,0\n2,40,1,-1,0,0\n3,0,1,-1,0,0\n";
    void* h=nullptr;
    PawRole role{};
    PawInput in{};
    in.flags=PAW_PAINT|PAW_KEEP_CLEAR|PAW_OUTLINE;
    in.work={0,0,1600,900};in.x=700;in.y=370;in.time=12;in.dt=.02;in.dpi=1;
    auto frame=[&](bool figure=false){
        in.time+=in.dt;
        PawOutput out{};
        check(paw_scene_step(h,&in,&out)!=0,"step");
        check(figure?out.figures.pixels!=nullptr:out.cat.pixels!=nullptr,"missing output");
    };
    auto reload=[&](int id,bool retry,bool full=true){
        check((full?paw_scene_reload_packs(h,&role):paw_scene_reload(h,&role))!=0,"reload");
        check(role.kind==0&&role.id==id,"unexpected reload partner");
        check(paw_scene_retry(h,nullptr)==(int)retry,"unexpected retry");
        frame();
    };
    save(partners,cat);
    save(settings,"4,1,35,1");
    {
        Locked seed(content/"animals.pawbase");
        {
            Locked file(partners);
            h=paw_scene_create((const uint16_t*)root.c_str(),&role);
            check(h&&role.kind==0&&role.id==0&&paw_scene_retry(h,&role)==1,"black cat bootstrap");
            frame();
        }
        reload(4,true);
    }
    check(read(partners)==cat,"bootstrap rewrote the profile");
    reload(4,false);
    {Locked file(partners);reload(4,true,false);}
    reload(4,false);
    std::string utf16("\xff\xfe",2);
    for(auto c : cat){utf16.push_back(c);utf16.push_back(0);}
    save(partners,utf16);
    reload(4,false,false);
    save(partners,std::string(1025,'0'));
    reload(4,true,false);
    save(partners,"invalid");
    reload(4,true);
    check(read(partners)=="invalid","overwrote a malformed selection");
    fs::remove(partners);
    {Locked file(settings);reload(4,true);}
    reload(4,false);
    save(partners,cat);
    save(outfits,"");
    {Locked file(outfits);reload(4,true);}
    reload(4,false);
    save(closet,"D2|\n");
    reload(4,false,false);
    auto stamp=fs::last_write_time(closet);
    save(closet,"BAD\n");
    fs::last_write_time(closet,stamp);
    reload(4,true,false);
    save(closet,"D2|\n");
    reload(4,false,false);
    {Locked file(closet);reload(4,true,false);}
    reload(4,false,false);
    save(closet,"unreadable");
    reload(4,true);
    check(read(closet)=="unreadable","overwrote damaged closet");
    fs::remove(closet);
    auto saved=root/"moved";
    fs::rename(packs,saved);
    save(packs,"blocked");
    reload(4,true);
    check(read(packs)=="blocked","replaced a file at directory path");
    fs::remove(packs);
    fs::rename(saved,packs);
    reload(4,false);
    save(partners,bubu);
    {
        Locked art(content/"pocket.pawbase");
        reload(4,true);
        check(paw_scene_config(h,1,0,1,-1,0,0,0,nullptr)==1,"synthetic selection");
        frame();
        check(paw_scene_retry(h,&role)==1&&role.kind==0&&role.id==0,"step fallback");
    }
    check(read(partners)==bubu,"overwrote selected illustration");
    check(paw_scene_reload_packs(h,&role)&&role.kind==1&&paw_scene_retry(h,nullptr)==0,"art recovery");
    frame(true);
    save(partners,guest);
    check(paw_scene_reload_packs(h,&role)&&role.id>4,"guest setup");
    int id=role.id;
    {Locked file(packs/"grove.axolotl-peach.paw");reload(id,true);}
    {Locked file(packs/".verified"/"grove.axolotl-peach.verified");reload(id,true);}
    reload(id,false);
    check(read(partners)==guest,"overwrote pack key");
    save(partners,cat);
    {Locked file(packs/".verified"/"grove.axolotl-peach.verified");reload(4,false);}
    save(partners,guest);
    reload(id,false,false);
    save(partners,cat);
    paw_scene_audio(audio,nullptr);
    in.volume=60;
    auto exercise=[&](){
        check(paw_scene_config(h,0,0,1,-3,0,0,0,nullptr)==1,"audio selection");
        for(int j=0;j<100;j++){in.press=j==45?1:0;in.x++;frame();}
    };
    {
        Locked voices(content/"voices.pawbase"),effects(content/"effects.pawbase");
        exercise();
        check(paw_scene_retry(h,&role)==1&&role.id==0,"missing cues must suspend sound only");
    }
    reload(4,false);
    clips=0;
    exercise();
    check(clips>0&&!paw_scene_retry(h,nullptr),"audio recovery");
    paw_scene_audio(nullptr,nullptr);
    paw_scene_destroy(h);
    check(!paw_scene_retry(h,nullptr),"stale scene");
    puts("PASS locked base, settings, catalogue, wardrobe, figures, audio and signed files; profile intact");
    return 0;
}
