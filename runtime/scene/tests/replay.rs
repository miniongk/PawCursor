//! Isolated use of the shipping Rust scene, DIB and layered-window modules.
//! No host services, hooks, tray, settings changes or playback.
#![allow(dead_code,unused_imports)]
#[path="../../windows/src/audio.rs"] mod audio;
#[path="../../windows/src/foley.rs"] mod foley;
#[path="../../windows/src/mixer.rs"] mod mixer;
#[path="../../windows/src/platform/mod.rs"] mod platform;
#[path="../../windows/src/scene.rs"] mod scene;
#[path="../../windows/src/settings.rs"] mod settings;
#[path="../../windows/src/storage.rs"] mod storage;
use std::{fs,io::Result,time::Instant};
use platform::{Desktop,Input,Point,Rect,Monitor};
use scene::{Scene,Tick};
use settings::{Settings,Fade};

#[repr(C)]
struct Sync{stage:i32,cycle:i32,address:usize,duration:f64,side:i32}
#[link(name="kernel32")]
extern "system"{
    fn MapViewOfFile(handle:isize,flags:u32,hi:u32,lo:u32,n:usize)->*mut Sync;
    fn SetEvent(handle:isize)->i32;
    fn WaitForSingleObject(handle:isize,ms:u32)->u32;
    fn GetProcessTimes(handle:isize,start:*mut u64,end:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
}
struct Observer{ready:isize,resume:isize,shared:*mut Sync}
impl Observer{
    fn sample(&self,stage:i32,cycle:i32,duration:f64) {
        unsafe{
            self.shared.write(Sync{stage,cycle,duration,address:0,side:0});
            assert!(SetEvent(self.ready)!=0&&WaitForSingleObject(self.resume,20000)==0);
        }
    }
}
fn cpu()->u64{
    let(mut a,mut b,mut k,mut u)=(0,0,0,0);
    assert!(unsafe{GetProcessTimes(-1,&mut a,&mut b,&mut k,&mut u)}!=0);
    k+u
}
struct Metrics{digest:u64,p50:f64,p95:f64,cpu:f64}
impl Metrics{
    fn print(&self){println!("{:016x},{:.3},{:.3},{:.3}",self.digest,self.p50,self.p95,self.cpu);}
}
fn main()->Result<()>{
    let args:Vec<isize>=std::env::args().skip(1).map(|s|s.parse().unwrap()).collect();
    let shared=unsafe{MapViewOfFile(args[3],2,0,0,4096)};
    assert!(!shared.is_null());
    let observer=Observer{ready:args[1],resume:args[2],shared};
    observer.sample(0,0,0.);
    let spec=args[0] as i32;
    let exe=std::env::current_exe()?;
    let root=exe.parent().unwrap();
    let folder=root.join(format!("p{spec}"));
    assert!(folder.join(".replay").is_file());
    let settings=Settings::read(&folder,true)?;
    let mut desktop=Desktop::new(settings.options(false,true))?;
    let mut scene=Scene::new(root,&folder,true)?;
    let role=scene.role();
    assert!(role.kind==spec/1000&&role.spot== -1&&role.size==1&&settings.volume(role.kind)==0);
    let data=fs::read(root.join("frames.bin"))?;
    let dpi=(spec%1000)as f32/100.;
    let work=Rect{left:0,top:0,right:3840,bottom:2160};
    let monitors=[Monitor{work,dpi}];
    let fade=Fade::default();
    let mut samples=[0u64;1200];
    observer.sample(2,0,0.);
    let mut batch=|start:usize,n:usize,stage:i32|->Result<Metrics>{
        let mut digest=14695981039346656037u64;
        let c=cpu();
        let began=Instant::now();
        for (j,row) in data[start*24..(start+n)*24].chunks_exact(24).enumerate(){
            let time=f64::from_le_bytes(row[0..8].try_into().unwrap());
            let at=|k|i32::from_le_bytes(row[k..k+4].try_into().unwrap());
            let input=Input{pointer:Point{x:at(8),y:at(12)},work,monitor:work,dpi,hz:60,
                raw:at(16),press:at(16),scroll:at(20),..Default::default()};
            // Match LegacyReplay's pre-measurement reset, before the random idle window.
            let reset=start+j==0||(role.kind==0&&start+j==29);
            let sample=Tick{time,dt:1./60.,paint:true,reset,input:&input,
                settings:&settings,nearby:None,monitors:&monitors,demo:None};
            let t=Instant::now();
            let frame=scene.step(&sample)?;
            frame.present(&mut desktop,&settings,&fade,true)?;
            samples[j]=t.elapsed().as_nanos() as u64;
            assert!(frame.raster()&&frame.shared()&&frame.alpha()!=0);
            let r=frame.footprint().unwrap();
            for v in [r.left,r.top,r.right,r.bottom]{
                digest=(digest^v as u32 as u64).wrapping_mul(1099511628211u64);
            }
        }
        let elapsed=began.elapsed();
        let cpu=(cpu()-c)as f64*0.1/n as f64;
        if stage!=0{observer.sample(stage,n as i32,elapsed.as_secs_f64()*1000.);}
        samples[..n].sort_unstable();
        Ok(Metrics{digest,cpu,p50:samples[n/2]as f64/1000.,p95:samples[n*95/100]as f64/1000.})
    };
    batch(0,30,0)?;
    let idle=batch(30,240,5)?;
    let active=batch(270,1200,7)?;
    assert!(!scene.needs_retry()&&scene.clips()==0);
    idle.print();active.print();
    Ok(())
}
