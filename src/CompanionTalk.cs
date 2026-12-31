using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml;
using Pocket;

// One-way speech. There is deliberately no free-form context, history or tool
// parameter on the request API. Only built-in identities are eligible.
internal static class CompanionTalk
{
    internal enum Status { None, Invalid, Checking, Connected, Auth, Quota, Busy, Failed, Storage, Stopped, Unavailable, Timeout, NotFound, Unusable }
    internal enum RequestKind { Automatic, Connect, Preview }
    internal static readonly int[] Intervals={60,300,600,1800};
    internal static readonly int[] Durations={3,5,8,15};
    const int Limit=64*1024;
    internal const int TimeoutMs=60000;
    static readonly byte[] Purpose=Encoding.UTF8.GetBytes("PawCursor/Windows/CompanionTalk/v1");

    [DataContract]
    internal sealed class Config
    {
        [DataMember] internal bool Enabled=false;
        [DataMember] internal int Interval=300, Hold=5;
        [DataMember] internal string Url="", Model="", Key="";
        internal bool Ready {get{return Key.Length!=0;}}
        internal Config Copy(){return (Config)MemberwiseClone();}

        internal bool Valid(){
            string url;
            return Endpoint(Url,out url)&&url==Url&&
                Token(Model,128)&&Token(Key,512)&&Key!=Model&&
                (Key.Length<8||(!url.Contains(Key)&&!Model.Contains(Key)))&&
                Array.IndexOf(Intervals,Interval)>=0&&Array.IndexOf(Durations,Hold)>=0;
        }
        internal static Config Connection(string address,string model,string key){
            string url;
            if(!Endpoint(address,out url))return null;
            var candidate=new Config{Url=url,Model=(model??"").Trim(),Key=(key??"").Trim()};
            return candidate.Valid()?candidate:null;
        }
    }
    static bool Token(string s,int max){
        if(String.IsNullOrEmpty(s)||s.Length>max)return false;
        foreach(char c in s)if(c<'!'||c>'~')return false;
        return true;
    }
    // Reject ambiguous authorities, credentials, parameters and URL secrets.
    // Plain HTTP is only available to explicit numeric loopback addresses.
    internal static bool Endpoint(string input,out string url){
        url="";
        string address=(input??"").Trim();
        Uri dest;
        if(!Token(address,512)||address.IndexOfAny(new[]{'\\','?','#','@','%'})>=0||
            !Uri.TryCreate(address,UriKind.Absolute,out dest)||dest.Port<=0||
            String.IsNullOrEmpty(dest.Host)||dest.UserInfo.Length>0||
            (dest.Scheme!="https"&&dest.Scheme!="http"))return false;
        bool v6=dest.Host=="[::1]"||dest.Host=="[0000:0000:0000:0000:0000:0000:0000:0001]";
        string prefix=dest.Scheme+"://"+dest.Host;
        // .NET Framework expands [::1] when constructing the normalized URL.
        if(v6&&address.StartsWith(dest.Scheme+"://[::1]",StringComparison.OrdinalIgnoreCase))
            prefix=dest.Scheme+"://[::1]";
        if(!address.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return false;
        string tail=address.Substring(prefix.Length);
        if(tail.Length>0&&tail[0]!='/'&&tail[0]!=':')return false;
        if(dest.Scheme=="http"&&dest.Host!="127.0.0.1"&&!v6)return false;
        string root=dest.AbsoluteUri.TrimEnd('/');
        url=root.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase)?root:root+"/chat/completions";
        return url.Length<=512&&url.IndexOf('%')<0;
    }

    static byte[] Json<T>(T value){
        using(var stream=new MemoryStream()){
            new DataContractJsonSerializer(typeof(T)).WriteObject(stream,value);
            return stream.ToArray();
        }
    }
    static T Parse<T>(byte[] data){
        var quotas=new XmlDictionaryReaderQuotas{MaxDepth=16,MaxStringContentLength=8192,MaxArrayLength=64};
        using(var reader=JsonReaderWriterFactory.CreateJsonReader(data,quotas))
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(reader);
    }
    // Protect the whole record so an edited URL or enable flag cannot redirect
    // an existing key. Do not import any credentials or consent from older files.
    internal static void Save(string file,Config cfg){
        if(!cfg.Valid())throw new InvalidDataException();
        byte[] plain=Json(cfg);
        try{
            byte[] encrypted=ProtectedData.Protect(plain,Purpose,DataProtectionScope.CurrentUser);
            Roster.AtomicWrite(file,Convert.ToBase64String(encrypted));
        }finally{Array.Clear(plain,0,plain.Length);}
    }
    internal static Config Load(string file){
        if(!File.Exists(file))return new Config();
        using(var f=File.OpenRead(file)){
            if(f.Length<1||f.Length>16384)throw new InvalidDataException();
            using(var r=new StreamReader(f,Encoding.ASCII)){
                byte[] cipher=Convert.FromBase64String(r.ReadToEnd());
                byte[] plain=ProtectedData.Unprotect(cipher,Purpose,DataProtectionScope.CurrentUser);
                try{
                    var cfg=Parse<Config>(plain);
                    if(cfg==null||!cfg.Valid())throw new InvalidDataException();
                    return cfg;
                }finally{Array.Clear(plain,0,plain.Length);}
            }
        }
    }

    static string Language(int lang){
        switch(lang){
            case 1:return "繁體中文"; case 2:return "English";
            case 3:return "日本語"; case 4:return "한국어";
            default:return "简体中文";
        }
    }
    internal static string Species(Partner role,int speaker){
        if(role.Duo)return speaker==0?"cat":"Bubu";
        if(role.Kind==Partner.Bubu)return "Bubu";
        if(role.Kind==Partner.Balls)return "ball";
        if(role.Kind!=Partner.Cat)return "companion";
        if(role.Id==Cat.RedPanda||role.Id==14||role.Id==15)return "red panda";
#if PAW_PACKS
        if(role.Id>=PawCatalog.BuiltInCount)return "companion";
        // A signed replacement can also target an existing numeric slot.
        if(role.Id>=AnimalBook.First)return AnimalBook.OriginalItems[role.Id-AnimalBook.First].En;
#elif PAW_ANIMALS
        Creature animal=AnimalBook.Get(role.Id);
        if(animal!=null)return animal.En;
#endif
        return "cat";
    }

    [DataContract] sealed class Message {
        [DataMember] public string role;
        [DataMember] public string content;
    }
    [DataContract] sealed class Payload {
        [DataMember] public string model;
        [DataMember] public Message[] messages;
        [DataMember] public int max_tokens=80;
        [DataMember] public bool stream=false;
    }
    [DataContract] sealed class Choice { [DataMember] public Message message {get;set;} }
    [DataContract] sealed class Response { [DataMember] public Choice[] choices {get;set;} }

    internal static byte[] Body(string model,Partner role,int speaker,int lang,bool probe){
        string species=probe?"companion":Species(role,speaker);
        return Json(new Payload{model=model,messages=new[]{
            new Message{role="system",content="You are a tiny desktop "+species+". Reply in "+Language(lang)+
                " with one playful, gentle sentence (under 12 words or 25 CJK characters). Plain text only. "+
                "No links, directions, questions or claims about the person or their surroundings."},
            new Message{role="user",content=probe?"Say hello.":"Share a small thought about yourself."}
        }});
    }

    internal static string CleanLine(string raw,string secret){
        if(String.IsNullOrWhiteSpace(raw)||raw.Length>512||
           raw.IndexOf(secret,StringComparison.Ordinal)>=0||
           raw.IndexOfAny(new[]{'<','>','\u0060','/','\\','@'})>=0||
           raw.IndexOf("www.",StringComparison.OrdinalIgnoreCase)>=0||
           raw.IndexOf("http",StringComparison.OrdinalIgnoreCase)>=0)return "";
        var s=new StringBuilder();
        for(int i=0;i<raw.Length;i++){
            char ch=raw[i];
            if(Char.IsWhiteSpace(ch)){if(s.Length>0&&s[s.Length-1]!=' ')s.Append(' ');continue;}
            if(Char.IsControl(ch)||Char.GetUnicodeCategory(ch)==UnicodeCategory.Format)return "";
            if(Char.IsSurrogate(ch)){
                if(!Char.IsSurrogatePair(raw,i))return "";
                s.Append(ch).Append(raw[++i]);
            }else s.Append(ch);
        }
        string line=s.ToString().Trim();
        int[] units=StringInfo.ParseCombiningCharacters(line);
        if(units.Length>64)line=line.Substring(0,units[64]).TrimEnd()+"…";
        return line;
    }

    internal sealed class Reply {
        internal Status Result=Status.Failed;
        internal string Line="";
    }

    static byte[] ReadBounded(HttpWebResponse response){
        if(response.ContentLength>Limit)throw new InvalidDataException();
        using(var stream=response.GetResponseStream())
        using(var output=new MemoryStream()){
            var buffer=new byte[4096];
            int n;
            while((n=stream.Read(buffer,0,buffer.Length))>0){
                if(output.Length+n>Limit)throw new InvalidDataException();
                output.Write(buffer,0,n);
            }
            return output.ToArray();
        }
    }

    static Status Failure(HttpWebResponse response){
        int code=(int)response.StatusCode;
        if(code==401||code==403)return Status.Auth;
        if(code==402)return Status.Quota;
        if(code==404)return Status.NotFound;
        if(code==408||code==504)return Status.Timeout;
        if(code==400||code==429){
            string text=Encoding.UTF8.GetString(ReadBounded(response)).ToLowerInvariant();
            foreach(string mark in new[]{"insufficient_quota","insufficient_balance","billing_hard_limit",
                "exceeded_current_quota","欠费","余额不足","额度不足"})
                if(text.Contains(mark))return Status.Quota;
            if(code==429)return Status.Busy;
        }
        return Status.Failed;
    }

    // One instance per invocation. Cancellation works even before the worker
    // takes the queue item, and also interrupts a stalled response body.
    internal sealed class Request
    {
        internal readonly Config Settings;
        internal readonly RequestKind Kind;
        internal bool Manual {get{return Kind==RequestKind.Connect||Kind==RequestKind.Preview;}}
        internal readonly Partner Role;
        internal readonly int Speaker, Lang;
        readonly object gate=new object();
        HttpWebRequest pending;
        bool cancelled,timedOut;

        internal Request(Config cfg,RequestKind kind,Partner role,int speaker,int lang){
            Settings=cfg.Copy();Kind=kind;Role=role;Speaker=speaker;Lang=lang;
        }
        internal void Cancel(){Stop(false);}
        void Stop(bool timeout){
            HttpWebRequest req;
            lock(gate){
                if(cancelled)return;
                cancelled=true;timedOut=timeout;req=pending;
            }
            if(req!=null)try{req.Abort();}catch(WebException){}
        }
        // Local models may need a cold start. Tests can shorten the wait for
        // a silent peer, but no caller can extend the one-minute deadline.
        internal Reply Send(int timeoutMs=TimeoutMs){
            timeoutMs=Math.Max(1000,Math.Min(timeoutMs,TimeoutMs));
            if(!Settings.Valid()||(!Manual&&!Settings.Enabled))return new Reply{Result=Status.Invalid};
            var reply=new Reply();
            using(var deadline=new Timer(delegate{Stop(true);},null,timeoutMs,Timeout.Infinite))
            try{
                // Match the updater and clock on older .NET installations,
                // without overriding the OS default or a newer protocol.
                var tls=ServicePointManager.SecurityProtocol;
                if(tls!=0&&((int)tls&(3072|12288))==0&&Settings.Url.StartsWith("https://",StringComparison.Ordinal))
                    ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
                var req=(HttpWebRequest)WebRequest.Create(Settings.Url);
                req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                req.Method="POST";
                req.AllowAutoRedirect=false;
                req.KeepAlive=false;
                req.AllowWriteStreamBuffering=false;
                req.UseDefaultCredentials=false;
                req.MaximumResponseHeadersLength=32;
                req.Timeout=req.ReadWriteTimeout=timeoutMs;
                if(req.RequestUri.IsLoopback)req.Proxy=null;
                req.ContentType="application/json; charset=utf-8";
                req.Headers[HttpRequestHeader.Authorization]="Bearer "+Settings.Key;
                // A saved-connection preview uses exactly the normal role and
                // prompt, even when the user has not opted into a schedule.
                byte[] body=Body(Settings.Model,Role,Speaker,Lang,Kind==RequestKind.Connect);
                req.ContentLength=body.Length;
                lock(gate){if(cancelled)return reply;pending=req;}
                using(var stream=req.GetRequestStream())stream.Write(body,0,body.Length);
                using(var result=(HttpWebResponse)req.GetResponse()){
                    if(result.StatusCode!=HttpStatusCode.OK)return reply;
                    var bytes=ReadBounded(result);
                    reply.Result=Status.Unusable;
                    Response value=Parse<Response>(bytes);
                    if(value==null||value.choices==null||value.choices.Length==0||
                        value.choices[0]==null||value.choices[0].message==null)return reply;
                    reply.Line=CleanLine(value.choices[0].message.content,Settings.Key);
                    if(reply.Line.Length>0)reply.Result=Status.Connected;
                }
            }catch(WebException error){
                if(error.Status==WebExceptionStatus.Timeout)reply.Result=Status.Timeout;
                using(var response=error.Response as HttpWebResponse){
                    if(response!=null)try{reply.Result=Failure(response);}catch(Exception){reply.Result=Status.Failed;}
                }
            }catch(SerializationException){
                reply=new Reply{Result=Status.Unusable};
            }catch(Exception){
                // Never surface provider content, headers, URLs or exception text.
                reply=new Reply();
            }finally{
                lock(gate){
                    pending=null;
                    if(cancelled){reply.Line="";reply.Result=timedOut?Status.Timeout:Status.Failed;}
                }
            }
            return reply;
        }
    }
}
