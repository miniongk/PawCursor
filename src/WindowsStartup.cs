using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

// Windows owns sign-in scheduling. This app manages one ordinary shortcut
// per edition, only when the user asks. There is no second persisted toggle.
internal sealed class WindowsStartup
{
    internal enum LinkState { Off, Current, Different, Conflict, Unavailable }
    internal sealed class Entry
    {
        internal readonly LinkState State;
        internal readonly string Target;
        internal readonly bool Paused;
        internal Entry(LinkState state,string target="",bool paused=false)
        { State=state;Target=target;Paused=paused; }
        internal bool Owned {get{return State==LinkState.Current||State==LinkState.Different;}}
        internal bool Same(Entry b)
        {
            return b!=null && State==b.State && Paused==b.Paused &&
                String.Equals(Target,b.Target,StringComparison.OrdinalIgnoreCase);
        }
    }
    internal enum Result { Done, Changed, Failed }

    // A shortcut targeting a different build after an install or manual move
    // must never wake the other edition. No activation signal on duplicates.
    const string Prefix="--login=";
    internal static bool Parse(string[] args,string profile,out bool login)
    {
        login=false;
        foreach(string arg in args)
        {
            if(!arg.StartsWith(Prefix,StringComparison.Ordinal))continue;
            if(login||arg!=Prefix+profile)return false;
            login=true;
        }
        return true;
    }
    internal static bool ShowStudio(bool login,bool requested,bool legacy,bool first,bool desktop)
    { return !login && (requested || legacy || first&&!desktop); }
    internal static bool DesktopMode(bool login,string[] args)
    { return login || Array.IndexOf(args,"--desktop")>=0; }

    internal readonly string Title,Executable;
    readonly string folder,arguments,description;
    readonly Func<string,bool> paused;
    readonly Action<string> navigate;
    internal const string SettingsUri="ms-settings:startupapps";
    internal string Name {get{return Title+".lnk";}}
    string FilePath {get{return Path.Combine(folder,Name);}}

    internal static WindowsStartup ForUser(string profile,string title)
    {
        string path="";
        try{path=Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify);}
        catch(Exception){}
#if PAW_NATIVE_STUDIO
        return new WindowsStartup(path,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PawCursor.exe"),profile,title,
#else
        return new WindowsStartup(path,System.Windows.Forms.Application.ExecutablePath,profile,title,
#endif
            DisabledHint,delegate(string address)
            {
                using(Process process=Process.Start(new ProcessStartInfo(address){UseShellExecute=true})){}
            });
    }
    // The folder, OS hint and external navigation are injected for the
    // off-screen tests. Reading the page never creates a directory or file.
    internal WindowsStartup(string directory,string exe,string profile,string title,Func<string,bool> disabled,Action<string> open)
    {
        folder=directory;Executable=exe;
        Title=profile=="PawCursor-GrovePreview"?"PawCursor Grove Preview":title;
        arguments="--desktop "+Prefix+profile;
        description=Title+" - Desktop companion at sign-in";
        paused=disabled;navigate=open;
    }

    // StartupApproved is not a documented API. Treat known disabled values
    // as a display hint only. Never write it, rename a disabled item or use
    // another launch mechanism. Settings and Task Manager stay authoritative.
    internal static bool DisabledValue(byte[] value)
    {
        return value!=null && value.Length>=12 && (value[0]==3||value[0]==7) &&
            value[1]==0 && value[2]==0 && value[3]==0;
    }
    static bool DisabledHint(string name)
    {
        try
        {
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder",false))
                return key!=null && DisabledValue(key.GetValue(name) as byte[]);
        }
        catch(Exception){return false;}
    }
    internal bool Open(bool system)
    {
        try
        {
            if(!system && !Directory.Exists(folder))return false;
            navigate(system?SettingsUri:folder);return true;
        }
        catch(Exception){return false;}
    }

    internal Entry Read()
    {
        try
        {
            if(String.IsNullOrEmpty(folder)||!Path.IsPathRooted(folder)||!Path.IsPathRooted(Executable))
                return new Entry(LinkState.Unavailable);
            var path=FilePath;
            FileAttributes attributes;
            try{attributes=File.GetAttributes(path);}
            catch(FileNotFoundException){return new Entry(LinkState.Off);}
            catch(DirectoryNotFoundException){return new Entry(LinkState.Off);}
            if((attributes&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
                return new Entry(LinkState.Conflict);
            string target=ReadLink(path);
            if(String.IsNullOrEmpty(target))return new Entry(LinkState.Conflict);
            bool current=String.Equals(Path.GetFullPath(target),Path.GetFullPath(Executable),StringComparison.OrdinalIgnoreCase);
            return new Entry(current?LinkState.Current:LinkState.Different,target,paused(Name));
        }
        catch(COMException){return new Entry(LinkState.Conflict);}
        catch(Exception){return new Entry(LinkState.Unavailable);}
    }

    // Recheck the displayed link on every click. If the user changed it
    // elsewhere, do not apply an operation meant for the previous contents.
    internal Result Change(Entry expected,bool install)
    {
        Entry before=Read();
        if(!before.Same(expected))return Result.Changed;
        if(!before.Owned&&before.State!=LinkState.Off)return Result.Failed;
        if(install && before.State==LinkState.Current || !install && !before.Owned)return Result.Done;
        string temp=null;
        try
        {
            if(!install)
            {
                File.Delete(FilePath);
                return Read().State==LinkState.Off?Result.Done:Result.Failed;
            }
            if(before.Paused || !File.Exists(Executable) ||
                !String.Equals(Path.GetExtension(Executable),".exe",StringComparison.OrdinalIgnoreCase))return Result.Failed;
            Directory.CreateDirectory(folder);
            // Write and validate before publishing to the same stable name.
            // A failed repair leaves the original shortcut intact.
            temp=Path.Combine(folder,"PawCursor-"+Guid.NewGuid().ToString("N")+".tmp");
            WriteLink(temp);
            if(!String.Equals(ReadLink(temp),Executable,StringComparison.OrdinalIgnoreCase))return Result.Failed;
            if(!before.Same(Read()))return Result.Changed;
            if(before.Owned)File.Replace(temp,FilePath,null);
            else File.Move(temp,FilePath);
            temp=null;
            return Read().State==LinkState.Current?Result.Done:Result.Failed;
        }
        catch(Exception){return Result.Failed;}
        finally{if(temp!=null)try{File.Delete(temp);}catch(Exception){}}
    }

    // IShellLinkW keeps the Unicode executable, working directory and
    // arguments separate. Never resolve or run a link while inspecting it.
    string ReadLink(string path)
    {
        object item=new ShellLink();
        try
        {
            ((IPersistFile)item).Load(path,0);
            var link=(IShellLinkW)item;
            var buffer=new StringBuilder(512);
            link.GetArguments(buffer,buffer.Capacity);
            if(buffer.ToString()!=arguments)return null;
            buffer.Length=0;
            link.GetDescription(buffer,buffer.Capacity);
            if(buffer.ToString()!=description)return null;
            buffer.Length=0;
            link.GetPath(buffer,buffer.Capacity,IntPtr.Zero,4); // SLGP_RAWPATH
            string target=buffer.ToString();
            return Path.IsPathRooted(target)&&String.Equals(Path.GetExtension(target),".exe",StringComparison.OrdinalIgnoreCase)
                ?target:null;
        }
        finally{Marshal.FinalReleaseComObject(item);}
    }
    void WriteLink(string path)
    {
        object item=new ShellLink();
        try
        {
            var link=(IShellLinkW)item;
            link.SetPath(Executable);
            link.SetWorkingDirectory(Path.GetDirectoryName(Executable));
            link.SetDescription(description);
            link.SetArguments(arguments);
            ((IPersistFile)item).Save(path,true);
        }
        finally{Marshal.FinalReleaseComObject(item);}
    }

    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink {}
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,IntPtr data,int flags);
        void GetIDList(out IntPtr id);
        void SetIDList(IntPtr id);
        void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder args,int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int command);
        void SetShowCmd(int command);
        void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path,int reserved);
        void Resolve(IntPtr owner,int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
}
