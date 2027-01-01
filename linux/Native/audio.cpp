#include "paw.hpp"
#include <pulse/simple.h>
#include <atomic>
#include <thread>
#include <condition_variable>
#include <mutex>

namespace paw {
namespace {
using Samples=std::vector<int16_t>;
uint16_t u16(const uint8_t* p) {return uint16_t(p[0]) | uint16_t(p[1])<<8;}
uint32_t u32(const uint8_t* p) {return uint32_t(u16(p)) | uint32_t(u16(p+2))<<16;}
bool decode(const uint8_t* data,size_t n,Samples& samples) {
    if(n<44 || memcmp(data,"RIFF",4) || memcmp(data+8,"WAVE",4))return false;
    unsigned rate=0;
    for(size_t start=12;start+8<=n;) {
        size_t len=u32(data+start+4);
        const uint8_t* p=data+start+8;
        if(len>n-start-8)return false;
        if(!memcmp(data+start,"fmt ",4)) {
            if(len<16 || u16(p)!=1 || u16(p+2)!=1 || u16(p+14)!=16)return false;
            rate=u32(p+4);
        } else if(!memcmp(data+start,"data",4)) {
            if(rate<8000 || rate>48000 || len<16 || len>4000000 || len%2)return false;
            size_t frames=len/2;
            samples.resize(frames*24000/rate);
            int peak=0;
            for(size_t i=0;i<samples.size();i++) {
                double pos=double(i)*rate/24000;
                size_t left=size_t(pos),right=min(left+1,frames-1);
                int a=int16_t(u16(p+left*2)),b=int16_t(u16(p+right*2));
                samples[i]=int16_t(a+(b-a)*(pos-left));
                peak=max(peak,std::abs(int(samples[i])));
            }
            return peak>20;
        }
        start+=8+len+(len&1);
    }
    return false;
}
}

// Short effects share a worker. A new contact can interrupt a long purr,
// without blocking frame presentation or opening a capture device.
struct Sound::Impl {
    array<Samples,16> clips;
    Samples queued;
    std::mutex lock;
    std::condition_variable ready;
    std::atomic<int> played{0},requested{0},dynamic{0};
    bool stopping=false;
    int pending=-1,volume=0;
    std::thread worker;
    ~Impl() {
        {
            std::lock_guard<std::mutex> guard(lock);
            stopping=true;
        }
        ready.notify_one();
        if(worker.joinable())worker.join();
    }
    void run() {
        pa_simple* device=nullptr;
        const pa_sample_spec spec{PA_SAMPLE_S16LE,24000,1};
        const pa_buffer_attr attr{UINT32_MAX,2880,UINT32_MAX,UINT32_MAX,UINT32_MAX};
        std::unique_lock<std::mutex> guard(lock);
        while(!stopping) {
            if(pending==-1) {
                auto work=[&]{return stopping || pending!=-1;};
                if(!device)ready.wait(guard,work);
                else if(!ready.wait_for(guard,std::chrono::seconds(2),work)) {
                    guard.unlock();
                    pa_simple_free(device);device=nullptr;
                    guard.lock();
                }
                continue;
            }
            int id=pending,level=volume;
            Samples local=std::move(queued);
            pending=-1;
            guard.unlock();
            if(device)pa_simple_flush(device,nullptr);
            if(id>=0) {
                int error=0;
                if(!device)device=pa_simple_new(nullptr,"PawCursor",PA_STREAM_PLAYBACK,
                    nullptr,"Companions",&spec,nullptr,&attr,&error);
                if(device) {
                    const auto& clip=id==16?local:clips[id];
                    int16_t out[384];
                    for(size_t i=0;i<clip.size();i+=384) {
                        size_t len=min<size_t>(384,clip.size()-i);
                        for(size_t j=0;j<len;j++)out[j]=int16_t(int(clip[i+j])*level/100);
                        if(pa_simple_write(device,out,len*2,&error)<0) {
                            pa_simple_free(device);device=nullptr;break;
                        }
                        if(!i)played++;
                        std::lock_guard<std::mutex> check(lock);
                        if(stopping || pending!=-1)break;
                    }
                }
            }
            guard.lock();
        }
        guard.unlock();
        if(device)pa_simple_free(device);
    }
};
Sound::Sound():impl(new Impl){}
Sound::~Sound()=default;
bool Sound::init(Resources& art) {
    auto names=get(art.catalog,"sounds");
    if(!names || json_object_array_length(names)!=16)return false;
    for(int i=0;i<16;i++) {
        auto path=art.root+str(at(names,i))+".wav";
        gchar* data=nullptr;gsize n=0;
        bool ok=g_file_get_contents(path.c_str(),&data,&n,nullptr) &&
            decode(reinterpret_cast<uint8_t*>(data),n,impl->clips[i]);
        g_free(data);
        if(!ok){g_warning("Cannot decode %s",path.c_str());return false;}
    }
    impl->worker=std::thread([this]{impl->run();});
    return true;
}
void Sound::play(int bits,int gain,const uint8_t* wav,int length) {
    if(!bits)return;
    Samples clip;
    int id=-1;
    if(gain>0){
        // Decode synchronously while the engine still owns this frame.
        // Never substitute a legacy cat sample for another species.
        if(bits&WavVoice){
            if(wav && length>=44 && length<=4004096 && decode(wav,size_t(length),clip))id=16;
        }else for(int i=0;i<16;i++)if(bits&(1<<i))id=i;
    }
    if(id<0 && !(bits&StopVoice))return;
    {
        std::lock_guard<std::mutex> guard(impl->lock);
        if(id==16)impl->dynamic++;
        if(id>=0)impl->requested++;
        impl->queued=std::move(clip);
        impl->pending=id<0?-2:id;
        impl->volume=clamp(gain,0,100);
    }
    impl->ready.notify_one();
}
void Sound::stop(){play(StopVoice,0);}
int Sound::requests() const {return impl->requested.load();}
int Sound::written() const {return impl->played.load();}
int Sound::waves() const {return impl->dynamic.load();}
}
