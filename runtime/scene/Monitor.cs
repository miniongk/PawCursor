using System;
using System.Drawing;
using System.Windows.Forms;

// CardMythScreens consumes only the screen metadata below. No WinForms
// assembly, desktop queries or native monitor handles in the scene library.
namespace System.Windows.Forms
{
    internal readonly struct Screen
    {
        internal readonly Rectangle WorkingArea;
        internal readonly float Dpi;
        internal Screen(Rectangle work,float dpi){ WorkingArea=work;Dpi=dpi; }
        internal static Screen[] AllScreens=Array.Empty<Screen>();
    }
}

partial class DesktopCat
{
    unsafe bool SetMonitors(PawInput* sample)
    {
        int n=sample->MonitorCount;
        if(n<0 || n>128 || (n>0 && sample->Monitors==null))
            throw new ArgumentException("Invalid monitor list");
        bool changed=n!=Screen.AllScreens.Length;
        for(int i=0;i<n;i++){
            PawMonitor m=sample->Monitors[i];
            if(m.Work.Value.Width<=0 || m.Work.Value.Height<=0 || !float.IsFinite(m.Dpi) || m.Dpi<=0)
                throw new ArgumentException("Invalid monitor geometry");
            if(!changed && (m.Work.Value!=Screen.AllScreens[i].WorkingArea || m.Dpi!=Screen.AllScreens[i].Dpi))changed=true;
        }
        if(changed){
            var screens=new Screen[n];
            for(int i=0;i<n;i++)screens[i]=new Screen(sample->Monitors[i].Work.Value,sample->Monitors[i].Dpi);
            Screen.AllScreens=screens;
            ForgetCardMonitors();
        }
        monitor=n>1?(nint)1:0;
        return changed;
    }
    static nint MonitorFromPoint(Point point,int mode){
        var list=Screen.AllScreens;
        for(int i=0;i<list.Length;i++)if(list[i].WorkingArea.Contains(point))return i+1;
        return 0;
    }
    static int GetDpiForMonitor(nint index,int mode,out uint dx,out uint dy){
        dx=dy=index<=0?0:(uint)Math.Round(Screen.AllScreens[(int)index-1].Dpi*96);
        return index<=0?-1:0;
    }
}
