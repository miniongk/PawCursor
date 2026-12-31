// Consume the shipped ABI from a process with no managed runtime or GUI.
#include "../paw_scene.h"
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <cmath>
#include <cassert>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <string>
namespace fs=std::filesystem;
static_assert(sizeof(PawInput)==120 && sizeof(PawOutput)==264 && sizeof(PawSurface)==40);
static int frames, clips;
static void require(bool pass,const char *why) {
    if(!pass) {
        auto error=paw_scene_error();
        fprintf(stderr,"%s at frame %d: %s\n",why,frames,error?error:"no scene error");
        exit(1);
    }
}
static void audio(void*,const uint8_t *wav,int32_t n) {
    if(wav) {
        require(n>44 && !memcmp(wav,"RIFF",4) && !memcmp(wav+8,"WAVE",4),"PCM clip");
        clips++;
    }
}
static bool opaque(const PawSurface &s) {
    if(!s.pixels) return false;
    require(s.w>0 && s.h>0 && s.stride>=4*s.w && s.alpha>0,"surface bounds");
    for(int y=0;y<s.h;y++)
        for(int x=0;x<s.w;x++)
            if(s.pixels[y*s.stride+x*4+3]>0)return true;
    return false;
}
static PawOutput tick(void *h,PawInput &i) {
    PawOutput o{};
    ++frames;
    i.time+=i.dt;
    require(paw_scene_step(h,&i,&o)==1,"step");
    require((o.flags&PAW_RASTER)!=0,"authenticated Rust raster missing");
    return o;
}
static uint64_t capture(void* h,PawInput i) {
    i.time=100;
    i.flags|=PAW_RESET;
    const auto frame=tick(h,i);
    const auto s=frame.cat;
    require(opaque(s),"profile render");
    uint64_t value=14695981039346656037ULL;
    for(int y=0;y<s.h;y++)for(int x=0;x<s.w*4;x++)value=(value^s.pixels[y*s.stride+x])*1099511628211ULL;
    return value;
}
static std::string bytes(const fs::path& file){
    std::ifstream input(file,std::ios::binary);
    require(input.good(),"missing pack");
    return {std::istreambuf_iterator<char>(input),std::istreambuf_iterator<char>()};
}
static void corrupt_copy(const fs::path &path){
    auto stamp=fs::last_write_time(path);
    auto data=bytes(path);
    require(data.size()>400,"invalid fixture");
    data.back()^=1;
    std::ofstream(path,std::ios::binary).write(data.data(),data.size());
    fs::last_write_time(path,stamp);
}
static void check_packs(void *h,PawInput i,const fs::path &root,const fs::path &fixtures) {
    auto packs=root/"Companions";
    auto stock=packs/"stock.slot-0.paw";
    auto copy=packs/".verified"/"stock.slot-0.verified";
    require(!fs::exists(packs/"grove.alpaca-fudge.paw"),"unexpected eager install");
    auto original=capture(h,i);
    fs::copy_file(fixtures/"stock"/"stock.slot-0.paw",stock);
    PawRole r{};
    require(paw_scene_reload_packs(h,&r)!=0 && fs::exists(copy),"signed stock");
    auto updated=capture(h,i);
    require(updated!=original,"stock override missing");
    std::ofstream(stock,std::ios::binary)<<"partial";
    require(paw_scene_reload_packs(h,&r)&&capture(h,i)==updated,"verified stock recovery");
    std::ofstream(copy,std::ios::binary)<<"partial";
    require(paw_scene_reload_packs(h,&r)&&capture(h,i)==original,"unverified stock restored");
    fs::remove(stock); fs::remove(copy);
    std::ofstream(root/"partners.txt")<<"2,0,0,2,2,2,2\n0,0,1,-1,0,0@grove.axolotl-peach\n1,0,1,-1,0,0\n2,40,1,-1,0,0\n3,0,1,-1,0,0\n";
    require(paw_scene_reload(h,&r)&&r.id>0,"persistent guest key");
    int id=r.id;
    auto named=capture(h,i);
    auto other=packs/"grove.alpaca-fudge.paw";
    auto backup=root/"away.paw";
    fs::rename(other,backup);
    require(paw_scene_reload_packs(h,&r)&&r.id==id-1,"remap external key");
    require(capture(h,i)==named,"remapped appearance");
    fs::rename(backup,other);
    require(paw_scene_reload_packs(h,&r)&&r.id==id,"restore external key");
    auto selected=packs/"grove.axolotl-peach.paw";
    auto saved=packs/".verified"/"grove.axolotl-peach.verified";
    // Editing only signature bytes while preserving path, length and mtime
    // must invalidate the exact-byte reuse path for both copies.
    fs::copy_file(selected,backup);
    corrupt_copy(selected);
    require(paw_scene_reload_packs(h,&r)&&r.id==id&&capture(h,i)==named,"verified guest recovery");
    corrupt_copy(saved);
    require(paw_scene_reload_packs(h,&r)&&r.id==0,"invalid guest accepted");
    fs::copy_file(other,selected,fs::copy_options::overwrite_existing);
    require(paw_scene_reload_packs(h,&r)&&r.id==0,"wrong identity accepted");
    fs::copy_file(backup,selected,fs::copy_options::overwrite_existing);
    require(paw_scene_reload_packs(h,&r)&&r.id==id&&bytes(saved)==bytes(backup),"verified guest repair");
    fs::remove(backup);
    fs::rename(selected,backup);
    require(paw_scene_reload_packs(h,&r)&&r.id==0,"removed guest restored from verified");
    fs::rename(backup,selected);
    require(paw_scene_reload_packs(h,&r)&&r.id==id,"guest recovery");
    const auto live=packs/"paw.fennec-dune.paw";
    const auto verified=packs/".verified"/"paw.fennec-dune.verified";
    const auto older=fixtures/"packs"/live.filename();
    const auto newer=fixtures/"packs-v2"/live.filename();
    fs::copy_file(older,live);
    require(paw_scene_reload_packs(h,&r)&&bytes(verified)==bytes(older),"guest import");
    fs::copy_file(newer,live,fs::copy_options::overwrite_existing);
    require(paw_scene_reload_packs(h,&r)&&bytes(verified)==bytes(newer),"guest upgrade");
    fs::copy_file(older,live,fs::copy_options::overwrite_existing);
    require(paw_scene_reload_packs(h,&r)&&bytes(verified)==bytes(newer),"accepted stale revision");
    fs::remove(root/"partners.txt");
    require(paw_scene_reload(h,&r)&&r.id==0,"stock fallback");
    puts("Signed override, recovery, removal, key remap OK");
}
int wmain(int argc,wchar_t** argv){
    if(argc!=2 && argc!=3) return 2;
    const fs::path root=fs::absolute(argv[1]);
    require(!fs::exists(root),"use a new temporary profile");
    fs::create_directories(root);
    PawRole role;
    auto h=paw_scene_create((const uint16_t*)root.c_str(),&role);
    require(h!=nullptr,"create");
    require(role.kind==0&&role.id==0,"initial role");
    require(paw_scene_reload(h,&role)&&role.kind==0&&role.id==0,"reload");
    paw_scene_audio(audio,nullptr);
    constexpr unsigned normal=PAW_PAINT|PAW_OUTLINE|PAW_KEEP_CLEAR|PAW_YARN|PAW_TOY_REACTION;
    PawInput i{};
    i.work={-1920,-250,0,810};i.x=-1000;i.y=320;i.dpi=1.25f;i.dt=.02;i.time=12;i.distance=1;i.policy=4;i.flags=normal;
    PawMonitor monitors[]={{i.work,1.25f},{{0,0,1920,1040},1.25f}};
    i.monitors=monitors;i.monitor_count=2;
    PawSpace background{{-1160,208,-840,432},{}};
    if(argc==3)check_packs(h,i,root,fs::absolute(argv[2]));
    i.nearby=&background;
    int cats=0,figures=0;
    for(int kind=0;kind<=3;kind++){
        const int first=kind==2?25:0;
        const int last=kind==0?255:kind==1?24:kind==2?40:0;
        for(int id=first;id<=last;id++){
            if(kind==1&&(id==2||id==3))continue;
            int ok=paw_scene_config(h,kind,id,1,-1,0,0,0,nullptr);
            if(kind==0&&!ok)break;
            require(ok,"configure");
            PawOutput o=tick(h,i);
            i.nearby=nullptr;
            require((o.flags&PAW_DRAWN)!=0,"paint");
            if((kind==0||kind==3)&&!opaque(o.cat)){fprintf(stderr,"cat ID %d\n",id);require(false,"empty animal");}
            if(kind!=0)require(opaque(o.figures),"empty figures");
            if(kind==0)cats++;else figures++;
            i.x+=40;tick(h,i);i.x-=40;
        }
    }
    printf("Animals=%d figures_and_pair=%d\n",cats,figures);
    require(cats>110 && figures==40,"catalogue");
    require(paw_scene_config(h,0,0,1,-3,0,0,0,nullptr),"classic");
    i.volume=60;
    for(int j=0;j<100;j++){
        i.press=j==45?1:0;
        i.x=-1050+j;
        tick(h,i);
    }
    i.flags|=PAW_TEXT|PAW_PRECISION;
    PawOutput hidden{};
    for(int t=0;t<50;t++)hidden=tick(h,i);
    require(!hidden.cat.pixels && hidden.alpha==0,"hidden classic");
    i.flags=normal;
    for(int t=0;t<50;t++) {i.x++;hidden=tick(h,i);}
    require(opaque(hidden.cat),"classic wake");
    i.flags&=~PAW_PAINT;
    require(!tick(h,i).cat.pixels,"logic only");
    i.flags=normal;
    require(paw_scene_config(h,0,0,1,-2,0,0,0,
        "Natural 0 0 00000000 00000000 00000000 00000000 00000000 00000000 00000000 00000000 00000000 pc2-01010100000101"),"custom wardrobe");
    int trails=0;
    for(int k=0;k<145;k++){
        i.x=(int)(-900+500*sin(.045*k));
        auto o=tick(h,i);
        trails+=opaque(o.trail);
    }
    require(trails>0,"trail");
    require(clips>0,"no audio");
    require(!paw_scene_config(h,9,0,1,-2,0,0,0,nullptr),"invalid role accepted");
    require(opaque(tick(h,i).cat),"recovery");
    paw_scene_audio(nullptr,nullptr);
    paw_scene_destroy(h);
    require(!paw_scene_step(h,&i,&hidden),"stale handle");
    std::ofstream(root/"settings.txt")<<"4,2,35,1";
    h=paw_scene_create((const uint16_t*)root.c_str(),&role);
    require(role.id==4 && role.size==2,"legacy settings");
    require(h!=nullptr && opaque(tick(h,i).cat),"recreate");
    paw_scene_destroy(h);
    printf("OK frames=%d trail_frames=%d clips=%d\n",frames,trails,clips);
}
