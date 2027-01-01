#if PAW_PORTABLE
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;

// Called on a host worker, independent of the render callback. The worker
// owns its UTF-8 buffer. Only a new, explicitly confirmed call may fetch an
// installer, using a handle to the exact offer that the user was shown.
internal static unsafe class UpdateBridge
{
    static readonly object Gate=new();
    static CancellationTokenSource active;
    static UpdateOffer offer;
    static string approvedKey;
    static UpdateService service;
    static NativeCompanions companions;
    internal static void Initialize(NativeCompanions packages)
    {
        companions=packages;
        service=new UpdateService(packages.Library);
    }
    static int nextTicket, approvedTicket, progress=-1;
    static bool closing;
    static IDisposable deferred;
    static string Current => typeof(UpdateBridge).Assembly.GetName().Version.ToString(3);

    static string Key(int package)
    {
        if(OperatingSystem.IsMacOS())return package==1?"macos-universal":null;
        if(!OperatingSystem.IsLinux())return null;
        string arch=RuntimeInformation.ProcessArchitecture switch {
            Architecture.X64=>"x64",Architecture.Arm64=>"arm64",_=>null
        };
        string type=package switch {2=>"deb",3=>"rpm",4=>"tar",_=>null};
        return arch!=null && type!=null?"linux-"+arch+"-"+type:null;
    }
    static string Cache()
    {
        var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!Path.IsPathFullyQualified(home))throw new IOException("Missing home directory.");
        var folder=OperatingSystem.IsMacOS()?Path.Combine(home,"Library","Caches"):Path.Combine(home,".cache");
        return Path.Combine(folder,"PawCursor","Updates");
    }

    static int Reply(Span<byte> buffer,string state,UpdateOffer item=null,int ticket=0,string path="")
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("status",state);
            writer.WriteNumber("ticket",ticket);
            writer.WriteString("source",item==null?"":item.Source==UpdateFeed.Gitee?"gitee":"github");
            writer.WriteString("version",item==null?"":item.Available?item.Version:Current);
            writer.WriteString("name",item?.Name??"");
            writer.WriteNumber("bytes",item?.Bytes??0);
            writer.WriteString("kind",item?.IsCompanion==true?"companions":"app");
            writer.WriteNumber("count",item?.Count??0);
            writer.WriteNumber("newCount",item?.NewCount??0);
            writer.WriteBoolean("appAvailable",item?.AppAvailable??false);
            writer.WriteString("path",path);
            writer.WriteEndObject();
        }
        int count=(int)stream.Length;
        if(count>=buffer.Length)return -2;
        stream.GetBuffer().AsSpan(0,count).CopyTo(buffer);
        buffer[count]=0;
        return count;
    }

    // 1 scheduled check, 2 approved download, 3 cancel, 4 progress,
    // 5 check companions (including discovery), 6 check the application.
    [UnmanagedCallersOnly]
    internal static int Invoke(int op,int source,int package,int ticket,byte* result,int capacity)
    {
        try
        {
            if(op==3)
            {
                lock(Gate)active?.Cancel();
                return 0;
            }
            if(op==4)return Volatile.Read(ref progress);
            if(result==null || capacity<256 || capacity>65536)return -2;
            Span<byte> output=new(result,capacity);
            output[0]=0;
            return Perform(op,source,Key(package),ticket,output);
        }
        catch(Exception){return -1;} // Never dispatch managed exceptions or OS messages to the native UI.
    }

    internal static int Perform(int op,int source,string key,int ticket,Span<byte> output)
    {
        if(service==null || key==null || source is not (UpdateFeed.Gitee or UpdateFeed.GitHub) || op is not (1 or 2 or 5 or 6))
            return Reply(output,"error");
        using var cancel=new CancellationTokenSource();
        lock(Gate)
        {
            if(closing||active!=null)return Reply(output,"error");
            if(op!=2)
            {
                offer=null;
                approvedTicket=0;
            }
            else if(ticket<=0 || ticket!=approvedTicket || offer==null || approvedKey!=key || !offer.Available)
                return Reply(output,"error");
            active=cancel;
            Volatile.Write(ref progress,op==2?0:-1);
        }
        try
        {
            if(op!=2)
            {
                var found=service.Check(op,key,Current,source,cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                if(!found.Available)return Reply(output,"current",found);
                if(nextTicket==int.MaxValue)nextTicket=0;
                approvedKey=key;
                offer=found;
                approvedTicket=++nextTicket;
                return Reply(output,"available",offer,approvedTicket);
            }
            var accepted=offer;
            offer=null;
            approvedTicket=0;
            var path=service.Apply(accepted,Cache(),p=>Volatile.Write(ref progress,p),cancel.Token);
            if(accepted.IsCompanion)companions.NotifyUpdate();
            return Reply(output,accepted.IsCompanion?"installed":"downloaded",accepted,ticket,path);
        }
        catch(OperationCanceledException){return Reply(output,"cancelled");}
        catch(Exception){return Reply(output,"error");}
        finally
        {
            IDisposable release;
            lock(Gate)
            {
                active=null;
                release=deferred;
                deferred=null;
                Volatile.Write(ref progress,-1);
                Monitor.PulseAll(Gate);
            }
            release?.Dispose();
        }
    }
    public static void Shutdown(IDisposable release=null)
    {
        lock(Gate)
        {
            closing=true;
            if(active!=null){
                active.Cancel();
                if(active!=null)Monitor.Wait(Gate,500);
                if(active!=null){
                    // Never dispose the pack view under a completing update.
                    // The next and final worker exit takes ownership instead.
                    if(release!=null)deferred=release;
                    return;
                }
            }
        }
        release?.Dispose();
    }
}
#endif
