using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;

// Shared WASAPI output for short clips. Keep each negotiated PCM format alive for a
// short burst instead of reopening the Windows sound session on every impact.
// All methods are called from Effects.AudioLoop, never from the drawing thread.
internal sealed class ClipOutput : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack=2)]
    struct Format
    {
        public ushort tag,channels;
        public uint rate,bytesPerSecond;
        public ushort align,bits,extra;
    }
    // Only the used prefix of each Windows SDK interface is declared here.
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices
    {
        void EnumAudioEndpoints(int kind,uint mask,out IntPtr list);
        void GetDefaultAudioEndpoint(int flow,int role,out IDevice endpoint);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        void Activate(ref Guid iid,uint context,IntPtr param,[MarshalAs(UnmanagedType.IUnknown)] out object client);
    }
    [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IClient
    {
        void Initialize(int mode,uint flags,long length,long period,ref Format format,IntPtr session);
        void GetBufferSize(out uint size);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        void IsFormatSupported(int mode,IntPtr format,out IntPtr result);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long normal,out long min);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)] out object service);
    }
    [ComImport,Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRender
    {
        void GetBuffer(uint count,out IntPtr target);
        void ReleaseBuffer(uint count,uint flags);
    }
    sealed class Voice
    {
        readonly uint rate;
        IClient client;
        IRender render;
        uint capacity;
        bool running;
        public Voice(uint hz){rate=hz;}
        void Open()
        {
            IDevices devices=null; IDevice endpoint=null;
            try
            {
                devices=(IDevices)new DeviceEnumerator();
                devices.GetDefaultAudioEndpoint(0,1,out endpoint);
                Guid id=typeof(IClient).GUID;
                object obj;
                endpoint.Activate(ref id,23,IntPtr.Zero,out obj);
                client=(IClient)obj;
                var fmt=new Format {tag=1,channels=1,rate=rate,bytesPerSecond=2*rate,align=2,bits=16};
                // Shared endpoint. Windows converts from the original mono
                // sample rate to the current speaker configuration.
                client.Initialize(0,0x88000000,40000000L,0,ref fmt,IntPtr.Zero);
                client.GetBufferSize(out capacity);
                id=typeof(IRender).GUID;
                client.GetService(ref id,out obj);
                render=(IRender)obj;
            }
            finally
            {
                if(endpoint!=null)Marshal.ReleaseComObject(endpoint);
                if(devices!=null)Marshal.ReleaseComObject(devices);
            }
        }
        public bool Start(byte[] wav)
        {
            try
            {
                if(client==null)Open();
                int bytes=wav.Length-44;
                uint frames=(uint)(bytes/2);
                if(frames>capacity)return false;
                IntPtr destination;
                render.GetBuffer(frames,out destination);
                Marshal.Copy(wav,44,destination,bytes);
                render.ReleaseBuffer(frames,0);
                if(!running) {client.Start();running=true;}
                return true;
            }
            catch(COMException ex){System.Diagnostics.Trace.WriteLine(ex);return false;}
            catch(UnauthorizedAccessException){return false;}
            catch(InvalidCastException){return false;}
            catch(ArgumentException){return false;}
        }
        public void Release()
        {
            if(!running)return;
            // Leave a drained shared endpoint running between impacts.
            // Stop/Reset may block while another program polls audio devices.
            try
            {
                uint left;
                client.GetCurrentPadding(out left);
                if(left==0)return;
                client.Stop();
                running=false;
                client.Reset();
            }
            catch(COMException){Close();}
        }
        public void Close()
        {
            if(running) {try{client.Stop();}catch(COMException){} running=false;}
            if(render!=null){Marshal.ReleaseComObject(render);render=null;}
            if(client!=null){Marshal.ReleaseComObject(client);client=null;}
        }
    }
    readonly Voice cat=new Voice(24000),doll=new Voice(22050);
    Voice playing;
    SoundPlayer fallback;
    public void Play(byte[] pcm)
    {
        Stop();
        var voice=BitConverter.ToUInt32(pcm,24)==24000?cat:doll;
        if(voice.Start(pcm)){playing=voice;return;}
        // Re-negotiate once after a device change, then let the framework
        // provide an alternative when this endpoint cannot be opened directly.
        voice.Close();
        if(voice.Start(pcm)){playing=voice;return;}
        voice.Close();
        fallback=new SoundPlayer(new MemoryStream(pcm,false));
        fallback.Play();
    }
    public void Stop()
    {
        if(playing!=null){playing.Release();playing=null;}
        if(fallback!=null)
        {
            var player=fallback;fallback=null;
            try{player.Stop();}
            finally
            {
                var s=player.Stream;
                player.Dispose(); if(s!=null)s.Dispose();
            }
        }
    }
    public void Idle()
    {
        Stop();cat.Close();doll.Close();
    }
    public void Dispose(){Idle();}
}
