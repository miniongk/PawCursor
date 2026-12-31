// External counter sampler for an isolated child. Never opens the input desktop.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <psapi.h>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <string>
#include <vector>
#pragma comment(lib,"user32.lib")
#pragma comment(lib,"psapi.lib")

namespace fs=std::filesystem;
struct Sync {
    int stage,cycle;
    uintptr_t pointer;
    double elapsed;
    int side;
};
struct Memory {
    PROCESS_MEMORY_COUNTERS_EX ex;
    SIZE_T privateWS,sharedCommit;
};
static void check(bool ok,const char *label) {
    if(ok)return;
    fprintf(stderr,"error %s last=%lu\n",label,GetLastError());
    exit(2);
}
static double nowms(){
    LARGE_INTEGER q,f; QueryPerformanceCounter(&q); QueryPerformanceFrequency(&f);
    return 1000.*q.QuadPart/f.QuadPart;
}
static const char *labels[]={"startup","profile","host","cat1","desktop","stable","active300","active1200","open","closed","expired","before_query"};
static void sample(HANDLE child,Sync s,double realMs){
    Memory m{};
    check(GetProcessMemoryInfo(child,(PROCESS_MEMORY_COUNTERS*)&m,sizeof(m))!=0,"counter");
    static std::vector<ULONG_PTR> view(1<<20);
    check(QueryWorkingSet(child,view.data(),DWORD(view.size()*sizeof(ULONG_PTR)))!=0,"working set");
    auto ws=(PSAPI_WORKING_SET_INFORMATION*)view.data();
    SYSTEM_INFO sys{};GetSystemInfo(&sys);
    size_t pages=0,inside=0,bufpages=0;
    auto start=s.pointer,stop=s.pointer+4*1024*1024;
    for(ULONG_PTR i=0;i<ws->NumberOfEntries;i++){
        auto &v=ws->WorkingSetInfo[i];
        if(v.Shared==0) pages++;
        auto address=v.VirtualPage*sys.dwPageSize;
        if(start && address<stop && address+sys.dwPageSize>start){
            bufpages++; if(v.Shared==0)inside++;
        }
    }
    auto unit=sys.dwPageSize/1048576.;
    DWORD gdi=GetGuiResources(child,GR_GDIOBJECTS),user=GetGuiResources(child,GR_USEROBJECTS);
    printf("%s,%d,%.6f,%.6f,%.6f,%.6f,%zu,%zu,%.6f,%lu,%lu,%d,%.3f,%.3f\n",
        labels[s.stage],s.cycle,m.privateWS/1048576.,pages*unit,m.ex.WorkingSetSize/1048576.,m.ex.PrivateUsage/1048576.,
        bufpages,inside,inside*unit,gdi,user,s.side,s.elapsed,realMs);
    fflush(stdout);
}

int wmain(int argc,wchar_t **argv) {
    if(argc!=4)return 2;
    auto exe=fs::absolute(argv[1]), dir=fs::absolute(argv[2]);
    check(fs::is_regular_file(exe) && fs::create_directory(dir),"fresh directory");
    SetEnvironmentVariableW(L"PAWCURSOR_DISABLE_UPDATES",L"1");
    SetEnvironmentVariableW(L"TEMP",dir.c_str()); SetEnvironmentVariableW(L"TMP",dir.c_str());
    SetEnvironmentVariableW(L"APPDATA",dir.c_str());SetEnvironmentVariableW(L"LOCALAPPDATA",dir.c_str());
    SetErrorMode(SEM_FAILCRITICALERRORS|SEM_NOGPFAULTERRORBOX|SEM_NOOPENFILEERRORBOX);
    SECURITY_ATTRIBUTES inherit={sizeof(SECURITY_ATTRIBUTES),nullptr,TRUE};
    auto mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,&inherit,PAGE_READWRITE,0,4096,nullptr);
    auto ready=CreateEventW(&inherit,FALSE,FALSE,nullptr), ack=CreateEventW(&inherit,FALSE,FALSE,nullptr);
    auto p=(Sync*)MapViewOfFile(mapping,FILE_MAP_READ,0,0,4096);
    check(ready && ack && p,"IPC handles");
    auto name=L"PawMemory_"+std::to_wstring(GetCurrentProcessId())+L"_"+std::to_wstring(GetTickCount64());
    HDESK desktop=CreateDesktopW(name.c_str(),nullptr,nullptr,0,GENERIC_ALL,nullptr);
    check(desktop!=nullptr,"CreateDesktopW");
    auto log=CreateFileW((dir/"child.log").c_str(),GENERIC_WRITE,FILE_SHARE_READ,&inherit,CREATE_NEW,0,nullptr);
    auto input=CreateFileW(L"NUL",GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE,&inherit,OPEN_EXISTING,0,nullptr);
    check(log!=INVALID_HANDLE_VALUE && input!=INVALID_HANDLE_VALUE,"child log");
    HANDLE handles[]={ready,ack,mapping,log,input};
    SIZE_T bytes=0;InitializeProcThreadAttributeList(nullptr,1,0,&bytes);
    std::vector<char> attrs(bytes);
    STARTUPINFOEXW si{};si.StartupInfo.cb=sizeof(si);si.StartupInfo.lpDesktop=name.data();
    si.StartupInfo.dwFlags=STARTF_USESTDHANDLES;si.StartupInfo.hStdOutput=log;
    si.StartupInfo.hStdError=log;si.StartupInfo.hStdInput=input;
    si.lpAttributeList=(LPPROC_THREAD_ATTRIBUTE_LIST)attrs.data();
    check(InitializeProcThreadAttributeList(si.lpAttributeList,1,0,&bytes)!=0,"attributes");
    check(UpdateProcThreadAttribute(si.lpAttributeList,0,PROC_THREAD_ATTRIBUTE_HANDLE_LIST,handles,sizeof(handles),nullptr,nullptr)!=0,"restricted inheritance");
    std::wstring cmd=L"\""+exe.wstring()+L"\" "+argv[3]+L" "+std::to_wstring((uintptr_t)ready)+L" "+std::to_wstring((uintptr_t)ack)+L" "+std::to_wstring((uintptr_t)mapping);
    PROCESS_INFORMATION pi{};
    auto start=nowms();
    check(CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,TRUE,CREATE_NO_WINDOW|EXTENDED_STARTUPINFO_PRESENT,nullptr,dir.c_str(),&si.StartupInfo,&pi)!=0,"create child");
    DeleteProcThreadAttributeList(si.lpAttributeList);
    CloseHandle(pi.hThread); CloseHandle(log);CloseHandle(input);
    HANDLE events[]={ready,pi.hProcess};
    puts("phase,cycle,private_ws_ex2_MiB,private_ws_pages_MiB,total_ws_MiB,private_commit_MiB,buffer_ws_pages,buffer_private_pages,buffer_private_MiB,gdi,user,side,action_ms,wall_ms");
    for(;;){
        auto result=WaitForMultipleObjects(2,events,FALSE,90000);
        if(result==WAIT_OBJECT_0+1)break;
        check(result==WAIT_OBJECT_0,"timed out awaiting child");
        check(p->stage>=0 && p->stage<12,"phase");
        sample(pi.hProcess,*p,nowms()-start);
        SetEvent(ack);
    }
    DWORD code=1;GetExitCodeProcess(pi.hProcess,&code);
    CloseHandle(pi.hProcess);CloseHandle(ready);CloseHandle(ack);UnmapViewOfFile(p);CloseHandle(mapping);
    CloseDesktop(desktop);
    return int(code);
}
