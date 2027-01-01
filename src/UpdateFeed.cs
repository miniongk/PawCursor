#if PAW_PACKS
using System;
using System.Globalization;
using System.IO;
using System.Net;
#if NET
using System.Net.Http;
#endif
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// This file also builds with the Windows .NET Framework C# 5 compiler.
// The same signed, version-specific identity follows the file across mirrors.
internal sealed class UpdateOffer
{
    internal readonly string Key,Version,Name,Sha256;
    internal readonly long Bytes;
    internal readonly bool Available;
    internal int Source;
    internal bool AppAvailable;
    internal readonly UpdatePack[] Packs;
    internal readonly int NewCount;
    internal bool IsCompanion {get{return Packs!=null;}}
    internal int Count {get{return IsCompanion?Packs.Length:0;}}
    internal UpdateOffer(UpdatePack[] packs,int source)
    {
        Packs=packs;Source=source;Key="companions";Version="";Available=packs.Length>0;
        var names=new StringBuilder();
        bool zh=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
        for(int i=0;i<packs.Length;i++)
        {
            var pack=packs[i];
            Bytes+=pack.Bytes;
            if(pack.New)NewCount++;
            if(i>=6)continue;
            if(i!=0)names.Append(zh?"、":", ");
            names.Append(zh?pack.Chinese:pack.English);
            names.Append(" v").Append(pack.Revision.ToString(CultureInfo.InvariantCulture));
        }
        if(packs.Length>6)names.Append(" …");
        Name=names.ToString();
    }
    internal UpdateOffer(string key,string version,string name,string hash,long bytes,bool available,int source)
    {
        Key=key;Version=version;Name=name;Sha256=hash;Bytes=bytes;Available=available;Source=source;
    }
}

internal static class UpdateFeed
{
    internal const int Gitee=1,GitHub=2;
    const int FeedLimit=131072, PackageLimit=256*1024*1024;
    const string Project="/miniongk/PawCursor/";
    // All three production hosts use the same signed stable channel.
#if (PAW_RELEASE_CHANNEL || PAW_CARD_LAB) && !PAW_TEST_WIRE
    internal const string Channel="stable", Branch="main";
    const string Protocol="PawCursor-Update-1";
#else
    // Runtime experiments and offline fixtures use a separate protocol.
    internal const string Channel="lab", Branch="lab/companion-runtime";
#if PAW_TEST_WIRE
    const string Protocol="PawCursor-Offline-Simulation-1";
#else
    const string Protocol="PawCursor-Lab-Update-1";
#endif
#endif
    const string Hex="0123456789abcdef";
    internal static int DefaultSource(string regionCode)
    {
        return regionCode=="156"||String.Equals(regionCode,"CN",StringComparison.OrdinalIgnoreCase)?Gitee:GitHub;
    }
    static void Require(bool condition)
    {
        if(!condition)throw new InvalidDataException("Invalid update data.");
    }
    internal static Version ReadVersion(string text)
    {
        Require(!String.IsNullOrEmpty(text)&&text.Length<=17);
        Version parsed;
        if(!Version.TryParse(text,out parsed) || parsed.Build<0 || parsed.Revision!=-1 ||
            parsed.ToString(3)!=text || parsed.Major>65535 || parsed.Minor>65535 || parsed.Build>65535)
            throw new InvalidDataException("Invalid version.");
        return parsed;
    }
    static string Package(string key,string v)
    {
        switch(key)
        {
            case "win-x64-msi":return "PawCursor-"+v+"-Windows-x64.msi";
            case "win-x64":return "PawCursor-win-x64.zip";
            case "macos-universal":return "PawCursor-"+v+"-macOS-Universal.dmg";
            case "linux-x64-deb":return "pawcursor_"+v+"_amd64.deb";
            case "linux-arm64-deb":return "pawcursor_"+v+"_arm64.deb";
            case "linux-x64-rpm":return "pawcursor-"+v+"-1.x86_64.rpm";
            case "linux-arm64-rpm":return "pawcursor-"+v+"-1.aarch64.rpm";
            case "linux-x64-tar":return "PawCursor-"+v+"-Linux-x64.tar.gz";
            case "linux-arm64-tar":return "PawCursor-"+v+"-Linux-arm64.tar.gz";
            default:throw new InvalidDataException("Unknown package.");
        }
    }

    static bool Signed(byte[] body,byte[] signature)
    {
        var key=new RSAParameters {
            Modulus=Convert.FromBase64String(UpdateTrust.Modulus),
            Exponent=Convert.FromBase64String(UpdateTrust.Exponent)
        };
        Require(key.Modulus.Length==384&&signature.Length==384);
#if NET
        using(var rsa=RSA.Create())
        {
            rsa.ImportParameters(key);
            return rsa.VerifyData(body,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        }
#else
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24)))
        using(var sha=SHA256.Create())
        {
            rsa.PersistKeyInCsp=false;
            rsa.ImportParameters(key);
            return rsa.VerifyHash(sha.ComputeHash(body),CryptoConfig.MapNameToOID("SHA256"),signature);
        }
#endif
    }
    internal static string[] Authenticate(byte[] manifest)
    {
        Require(manifest!=null && manifest.Length<=FeedLimit && manifest.Length>513);
        // Only canonical LF-delimited ASCII metadata can be signed. Localised
        // names are carried as strict UTF-8 encoded in a single base64 field.
        foreach(byte b in manifest)Require(b==10||(b>=33&&b<=126));
        int size=manifest.Length-513;
        Require(manifest[size-1]==10 && manifest[manifest.Length-1]==10);
        var body=new byte[size];
        Buffer.BlockCopy(manifest,0,body,0,size);
        try
        {
            string encoded=Encoding.ASCII.GetString(manifest,size,512);
            var sig=Convert.FromBase64String(encoded);
            Require(Convert.ToBase64String(sig)==encoded&&Signed(body,sig));
        }
        catch(FormatException){throw new InvalidDataException("Malformed signature.");}
        catch(CryptographicException){throw new InvalidDataException("Signature could not be verified.");}
        return Encoding.ASCII.GetString(body,0,body.Length-1).Split('\n');
    }
    internal static UpdateOffer Parse(byte[] manifest,string key,string current,int source)
    {
        Require(source==Gitee||source==GitHub);
        Require(manifest!=null&&manifest.Length<=4096);
        string[] fields=Authenticate(manifest);
        Require(fields.Length>=3 && fields[1]==key);
        if(fields[0]=="PawCursor-Current-1")
        {
            // Branch heads without a published installer carry no download
            // identity. A newer version must include its full signed descriptor.
            Require(fields.Length==4 && fields[3]==Channel && ReadVersion(fields[2])<=ReadVersion(current));
            return new UpdateOffer(key,fields[2],Package(key,fields[2]),"",0,false,source);
        }
        Require(fields.Length==6 && fields[0]==Protocol);
        Version candidate=ReadVersion(fields[2]),installed=ReadVersion(current);
        Require(fields[3]==Package(key,fields[2]));
        long bytes;
        Require(Int64.TryParse(fields[4],NumberStyles.None,CultureInfo.InvariantCulture,out bytes)
            && bytes>0 && bytes<=PackageLimit && fields[4]==bytes.ToString(CultureInfo.InvariantCulture));
        Require(fields[5].Length==64);
        foreach(char c in fields[5])Require(Hex.IndexOf(c)>=0);
        return new UpdateOffer(key,fields[2],fields[3],fields[5],bytes,candidate>installed,source);
    }

    static Uri Address(int source,string key,UpdateOffer offer)
    {
        Require(source==Gitee||source==GitHub);
        string host=source==Gitee?"gitee.com":"github.com";
        string root=source==Gitee?"https://gitee.com"+Project+"raw/":
            "https://raw.githubusercontent.com"+Project;
        root+=Branch+"/updates/"+Channel+"/";
        if(offer==null)return new Uri(root+key+".txt");
        if(key=="companions")return new Uri(root+"packs/"+offer.Sha256+".paw");
        return new Uri("https://"+host+Project+"releases/download/v"+offer.Version+"/"+offer.Name);
    }
    // Keep signed CDN query strings opaque. Never forward cookies, referrers,
    // authorization headers, tokens from the user's Git client or local paths.
    static bool Trusted(Uri u,Uri origin,int source,bool package)
    {
        if(u==null || !u.IsAbsoluteUri || u.Scheme!=Uri.UriSchemeHttps || u.Port!=443 ||
           u.UserInfo.Length!=0 || u.Fragment.Length!=0 || u.AbsoluteUri.Length>8192)return false;
        string host=u.DnsSafeHost,path=u.AbsolutePath;
        if(host==origin.DnsSafeHost&&path==origin.AbsolutePath)return true;
        if(!package)return source==Gitee && host=="raw.giteeusercontent.com" && path==origin.AbsolutePath;
        if(source==Gitee)
            return host=="gitee.com"&&path.StartsWith(Project+"attach_files/",StringComparison.OrdinalIgnoreCase)
                ||host=="foruda.gitee.com"&&path.StartsWith("/attach_file/",StringComparison.Ordinal);
        return (host=="release-assets.githubusercontent.com" || host=="objects.githubusercontent.com")
            &&path.StartsWith("/github-production-release-asset/",StringComparison.Ordinal);
    }
    static bool Redirect(int code){return code==301||code==302||code==303||code==307||code==308;}
    static Uri Next(Uri here,string value)
    {
        Uri location;
        if(String.IsNullOrEmpty(value) || value.Length>8192 || !Uri.TryCreate(here,value,out location))
            throw new InvalidDataException("Invalid redirect.");
        return location;
    }
    static void Copy(Stream src,Stream target,long length,UpdateOffer offer,Action<int> progress,CancellationToken token)
    {
        long cap=offer==null?FeedLimit:offer.Bytes;
        Require(length<0 || (length<=cap && (offer==null||length==cap)));
        byte[] buffer=new byte[offer==null?4096:(int)Math.Min(offer.Bytes,65536)];
        int shown=-1;
        long total=0;
        for(;;)
        {
            token.ThrowIfCancellationRequested();
            int count=(int)Math.Min(buffer.Length,cap-total+1);
#if NET
            int n=src.ReadAsync(buffer,0,count,token).GetAwaiter().GetResult();
#else
            int n=src.Read(buffer,0,count);
#endif
            if(n==0)break;
            total+=n;
            Require(total<=cap);
            target.Write(buffer,0,n);
            if(progress!=null)
            {
                int pct=Math.Min(99,(int)(100*total/cap));
                if(pct!=shown){shown=pct;progress(pct);}
            }
        }
        Require(total>0 && (length<0||total==length) && (offer==null||total==cap));
    }
#if NET
    static readonly HttpClient Client=new HttpClient(
        new SocketsHttpHandler {
            AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,
            ConnectTimeout=TimeSpan.FromSeconds(8),MaxResponseHeadersLength=32,MaxResponseDrainSize=0,
            PooledConnectionLifetime=TimeSpan.FromMinutes(5)
        }
    ) { Timeout=Timeout.InfiniteTimeSpan };
#endif
    internal static void Fetch(int source,string key,UpdateOffer offer,Stream target,Action<int> progress,CancellationToken cancel)
    {
        Uri origin=Address(source,key,offer),here=origin;
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        {
            deadline.CancelAfter(offer==null?10000:180000);
            var token=deadline.Token;
            for(int hop=0;hop<=4;hop++)
            {
                token.ThrowIfCancellationRequested();
                Require(Trusted(here,origin,source,offer!=null&&key!="companions"));
#if PAW_TEST_WIRE
                // The offline test build has no network implementation.
                string jump;
                using(var input=UpdateChecks.Get(here,token,out jump))
                {
                    if(jump!=null){here=Next(here,jump);continue;}
                    Copy(input,target,input.Length,offer,progress,token);
                }
#elif NET
                using(var request=new HttpRequestMessage(HttpMethod.Get,here))
                {
                    request.Headers.UserAgent.ParseAdd("PawCursor-updater/1");
                    request.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
                    using(var response=Client.Send(request,HttpCompletionOption.ResponseHeadersRead,token))
                    {
                        int code=(int)response.StatusCode;
                        if(Redirect(code)){here=Next(here,response.Headers.Location?.OriginalString);continue;}
                        Require(code==200);
                        using(var input=response.Content.ReadAsStream(token))
                            Copy(input,target,response.Content.Headers.ContentLength??-1,offer,progress,token);
                    }
                }
#else
                // On older .NET Framework installations the compatibility
                // default predates TLS 1.2. Keep SystemDefault where available.
                if((int)ServicePointManager.SecurityProtocol!=0 && ((int)ServicePointManager.SecurityProtocol&3072)==0)
                    ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
                var request=(HttpWebRequest)WebRequest.Create(here);
                request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
                request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                request.AutomaticDecompression=DecompressionMethods.None;
                request.UserAgent="PawCursor-updater/1";
                request.Timeout=offer==null?10000:15000;request.ReadWriteTimeout=15000;
                request.MaximumResponseHeadersLength=32;
                using(token.Register(request.Abort))
                using(var response=(HttpWebResponse)request.GetResponse())
                {
                    int code=(int)response.StatusCode;
                    if(Redirect(code)){here=Next(here,response.Headers["Location"]);continue;}
                    Require(code==200);
                    using(var input=response.GetResponseStream())
                        Copy(input,target,response.ContentLength,offer,progress,token);
                }
#endif
                return;
            }
        }
        throw new InvalidDataException("Too many redirects.");
    }
    internal static bool Retry(Exception ex,CancellationToken cancel)
    {
        var web=ex as WebException;
        if(web!=null&&web.Response!=null)web.Response.Close();
        cancel.ThrowIfCancellationRequested();
#if NET
        if(ex is HttpRequestException)return true;
#endif
        return ex is IOException || ex is InvalidDataException || ex is OperationCanceledException ||
               ex is WebException || ex is TimeoutException;
    }
    internal static UpdateOffer Check(string key,string current,int source,CancellationToken cancel)
    {
        Require(source==Gitee||source==GitHub);
        Package(key,ReadVersion(current).ToString(3));
        for(int attempt=0;attempt<2;attempt++)
        {
            cancel.ThrowIfCancellationRequested();
            int mirror=attempt==0?source:3-source;
            try
            {
                using(var stream=new MemoryStream())
                {
                    Fetch(mirror,key,null,stream,null,cancel);
                    cancel.ThrowIfCancellationRequested();
                    return Parse(stream.ToArray(),key,current,mirror);
                }
            }
            catch(Exception ex){if(!Retry(ex,cancel))throw;}
        }
        throw new IOException("No verified update feed was available.");
    }
    internal static bool Verify(UpdateOffer offer,string path,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if(offer==null || !File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            return false;
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan))
        using(var sha=SHA256.Create())
        {
            if(file.Length!=offer.Bytes)return false;
            var buffer=new byte[65536];
            long processed=0;
            for(;;)
            {
                cancel.ThrowIfCancellationRequested();
                int n=file.Read(buffer,0,buffer.Length);
                if(n==0)break;
                processed+=n;
                if(processed>offer.Bytes)return false;
                sha.TransformBlock(buffer,0,n,buffer,0);
            }
            if(processed!=offer.Bytes)return false;
            sha.TransformFinalBlock(buffer,0,0);
            var result=new StringBuilder(64);
            foreach(byte b in sha.Hash)result.Append(Hex[b>>4]).Append(Hex[b&15]);
            return result.ToString()==offer.Sha256;
        }
    }
    static void PrivateDirectory(string path)
    {
#if NET
        if(!OperatingSystem.IsWindows())
            Directory.CreateDirectory(path,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        else
#endif
            Directory.CreateDirectory(path);
        Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
    }
    static FileStream CreatePart(string part)
    {
#if NET
        if(!OperatingSystem.IsWindows())
            return new FileStream(part,new FileStreamOptions {
                Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None,BufferSize=65536,
                Options=FileOptions.SequentialScan,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite
            });
#endif
        return new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.SequentialScan);
    }
    // Only invoked from an explicit confirmation. Download exactly the
    // approved version, even if the other mirror has just published a new one.
    internal static string Download(UpdateOffer offer,string cacheRoot,Action<int> progress,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        Require(offer!=null && offer.Available && offer.Bytes>0 && offer.Bytes<=PackageLimit);
        Require(offer.Source==Gitee||offer.Source==GitHub);
        Require(offer.Name==Package(offer.Key,ReadVersion(offer.Version).ToString(3)));
        Require(Path.IsPathRooted(cacheRoot));
        string root=Path.GetFullPath(cacheRoot);
        PrivateDirectory(root);
        string folder=Path.Combine(root,Guid.NewGuid().ToString("N"));
        PrivateDirectory(folder);
        string file=Path.Combine(folder,offer.Name),part=file+".part";
        bool complete=false;
        try
        {
            for(int attempt=0;attempt<2;attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                int mirror=attempt==0?offer.Source:3-offer.Source;
                try
                {
                    if(progress!=null)progress(0);
                    using(var target=CreatePart(part))
                        Fetch(mirror,offer.Key,offer,target,progress,cancel);
                    Require(Verify(offer,part,cancel));
                    cancel.ThrowIfCancellationRequested();
                    File.Move(part,file);
                    complete=true;
                    offer.Source=mirror;
                    if(progress!=null)progress(100);
                    return file;
                }
                catch(Exception ex)
                {
                    if(complete || !Retry(ex,cancel))throw;
                    File.Delete(part);
                }
            }
            throw new IOException("The update could not be downloaded and verified.");
        }
        finally
        {
            if(!complete)
            {
                try{File.Delete(part);Directory.Delete(folder);}
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
        }
    }
}
#endif
