using System;
using System.Text;
using System.Runtime.InteropServices;
using System.ComponentModel;
namespace Paw {
 public static class IsolatedDesktop {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Startup {
        public int size;
        public string reserved,desktop,title;
        public uint x,y,w,h,col,row,fill,flags;
        public short show,cb;
        public IntPtr reserved2,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)] struct Info{public IntPtr process,thread;public uint pid,tid;}
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktopW(string name,IntPtr device,IntPtr mode,int flags,int mask,IntPtr attr);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr h);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateProcessW(string binary,StringBuilder args,
        IntPtr processAttr,IntPtr threadAttr,bool inherit,uint flags,IntPtr env,string dir,ref Startup startup,out Info info);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h,int timeout);
    [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr h,out int result);
    [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr h,uint exitCode);
    public static int Run(string exe,string dir,bool longer,bool driver) {
        return RunFixture(exe,dir,driver?"--test-output":longer?"--test-long":"--test-host",longer?2400000:240000);
    }
    // Test programs only. Start a worker without changing the input desktop.
    public static int RunFixture(string exe,string dir,string arguments,int timeout) {
        var start=new Startup{size=Marshal.SizeOf(typeof(Startup)),desktop="PawCursor.Isolated."+Guid.NewGuid().ToString("N"),flags=1,show=0};
        var d=CreateDesktopW(start.desktop,IntPtr.Zero,IntPtr.Zero,0,0x10000000,IntPtr.Zero);
        if(d==IntPtr.Zero)throw new Win32Exception();
        try {
            Info info;
            var line=new StringBuilder("\""+exe+"\" "+arguments);
            if(!CreateProcessW(exe,line,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,dir,ref start,out info))
                throw new Win32Exception();
            CloseHandle(info.thread);
            try{
                int result;
                if(WaitForSingleObject(info.process,timeout)!=0){
                    TerminateProcess(info.process,124);
                    throw new TimeoutException("Private desktop acceptance test timed out.");
                }
                if(!GetExitCodeProcess(info.process,out result))throw new Win32Exception();
                return result;
            }finally{CloseHandle(info.process);}
        }finally{CloseDesktop(d);}
    }
 }
}
