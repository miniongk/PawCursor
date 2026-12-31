using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Pocket;
using Status=CompanionTalk.Status;
using TalkKind=CompanionTalk.RequestKind;

internal static class TalkChecks
{
    const string Secret="test-only-key-8701";
    const string Good="{\"content\":\"ignored\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"Hi \\u2600\"}}]}";
    static void Check(bool ok,string why){Verify.Check(ok,"AI speech: "+why);}
    internal static void Run(){
        string url;
        Check(CompanionTalk.Endpoint(" https://api.example.invalid/v1/ ",out url)&&
            url=="https://api.example.invalid/v1/chat/completions","base path");
        Check(CompanionTalk.Endpoint(url+"/",out url)&&url=="https://api.example.invalid/v1/chat/completions","complete path");
        Check(CompanionTalk.Endpoint("http://[::1]:11434/v1",out url),"loopback IPv6");
        foreach(string unsafeUrl in new[]{"","file:///C:/","ftp://localhost/","http://api.example.invalid",
            "https://a@b/","https://a:b@c/","https://a/?token=x","https://a/#fragment",
            "https://a\\b","https://a/\r\nx","http://127.0.0.1.example.invalid","http://127.1:8080",
            "http://localhost","http://[::ffff:127.0.0.1]","https://a/%0a","https://a:0/"})
            Check(!CompanionTalk.Endpoint(unsafeUrl,out url),"invalid address");
        const string endpoint="https://api.example.invalid/v1";
        Check(CompanionTalk.Config.Connection(endpoint,"model",Secret+"\r\nOther:1")==null,"header validation");
        Check(CompanionTalk.Config.Connection(endpoint,"model","")==null,"no key reuse");
        Check(CompanionTalk.Config.Connection(endpoint,"a\nb",Secret)==null,"model validation");
        var cat=Partner.New(Partner.Cat,0);
        var duo=Partner.New(Partner.Pair,0);
        Check(CompanionTalk.Species(duo,0)=="cat"&&CompanionTalk.Species(duo,1)=="Bubu","duo");
        Check(CompanionTalk.Species(Partner.New(Partner.Balls,Shelf.AllFive),0)=="ball","group");
#if PAW_PACKS
        Check(CompanionTalk.Species(Partner.New(Partner.Cat,PawCatalog.BuiltInCount),0)=="companion","no pack metadata");
#endif
        string fixedBody=Encoding.UTF8.GetString(CompanionTalk.Body("mock",cat,0,0,false));
        cat.Pin=new Point(83937,127469);cat.Size=2;cat.Spot=Partner.Custom;cat.Id=1;
        Check(Encoding.UTF8.GetString(CompanionTalk.Body("mock",cat,0,0,false))==fixedBody,"no coordinates, coat or sizing");
        foreach(string line in new[]{" \r\n ","<img>",Secret," \u202eabc","https://example.invalid","\ud800","a\0b"})
            Check(CompanionTalk.CleanLine(line,Secret)=="","unsafe bubble");
        Check(CompanionTalk.CleanLine("  one\n  two ",Secret)=="one two","plain text");
        Check(CompanionTalk.CleanLine(new string('s',63)+"🐈long",Secret).EndsWith("🐈…"),"Unicode boundary");

        var cfg=CompanionTalk.Config.Connection(endpoint,"mock",Secret);
        Check(cfg.Ready&&!cfg.Enabled&&cfg.Interval==300&&cfg.Hold==5,"opt-in defaults");
        Check(new CompanionTalk.Request(cfg,TalkKind.Automatic,cat,0,0).Send().Result==Status.Invalid,"disabled request");
        string tmp=Path.Combine(Path.GetTempPath(),"Paw-Talk-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(tmp,"talk-v1.dat");
        try{
            Check(!CompanionTalk.Load(file).Enabled&&!Directory.Exists(tmp),"read without writes");
            CompanionTalk.Save(file,cfg);
            string saved=File.ReadAllText(file);
            Check(!saved.Contains(Secret)&&!saved.Contains("example.invalid")&&!saved.Contains("mock"),"protected settings");
            var restored=CompanionTalk.Load(file);
            Check(!restored.Enabled&&restored.Key==Secret&&restored.Model=="mock"&&restored.Url==cfg.Url,"protected round trip");
            cfg.Enabled=true;cfg.Hold=15;cfg.Interval=600;
            CompanionTalk.Save(file,cfg);
            restored=CompanionTalk.Load(file);
            Check(restored.Enabled&&restored.Hold==15&&restored.Interval==600,"opt-in persistence");
            File.WriteAllText(file,"invalid profile!");
            bool declined=false;
            try{CompanionTalk.Load(file);}catch(FormatException){declined=true;}
            Check(declined,"broken profile");
#if PAW_CARD_LAB
            DesktopCat.VerifyTalkHost(file,cfg);
#endif
        }finally{
            if(File.Exists(file))File.Delete(file);
            if(Directory.Exists(tmp))Directory.Delete(tmp);
        }
        Check(Exchange(200,Good,true,false).Result==Status.Connected,"one-shot probe");
        Check(Exchange(200,Good,false,false,true).Line=="Hi ☀","preview can test the real prompt with scheduling off");
        Check(Exchange(200,Good,false,true,true).Result==Status.Failed,"cancel preview");
        Check(Exchange(200,Good,false,false).Line=="Hi ☀","structured first choice");
        Check(Exchange(200,"{\"content\":\"wrong field\"}",false,false).Result==Status.Unusable,"unrelated fields");
        Check(Exchange(200,"{{bad",false,false).Result==Status.Unusable,"bad JSON");
        Check(Exchange(200,Good.Replace("Hi",Secret),false,false).Result==Status.Unusable,"reflected key");
        Check(Exchange(200,Good.Replace("Hi","http://invalid"),false,false,true).Result==Status.Unusable,"no links in previews");
        Check(Exchange(404,"",false,false,true).Result==Status.NotFound,"missing endpoint or model");
        Check(Exchange(504,"",false,false,true).Result==Status.Timeout,"provider timeout");
        Check(Exchange(401,Secret,false,false,true).Result==Status.Auth,"preview permission denied");
        Check(Exchange(307,Good,false,false,true).Result==Status.Failed,"preview never follows redirects");
        Check(Exchange(401,Secret,false,false).Result==Status.Auth,"bad authorization");
        Check(Exchange(403,"",false,false).Result==Status.Auth,"denied");
        Check(Exchange(402,"",false,false).Result==Status.Quota,"payment required");
        Check(Exchange(429,"insufficient_quota",false,false).Result==Status.Quota,"quota");
        Check(Exchange(429,"rate_limit",false,false).Result==Status.Busy,"transient rate limit");
        Check(Exchange(307,Good,false,false).Result==Status.Failed,"redirect refused");
        Check(Exchange(200,Good+new string(' ',65536),false,false).Result==Status.Failed,"response bound");
        Check(Exchange(200,Good,false,true).Result==Status.Failed,"cancel in flight");
        Check(CompanionTalk.TimeoutMs==60000,"allow one minute for model startup");
        Check(Exchange(0,"",false,false,true).Result==Status.Timeout,"stalled preview timeout");
        Console.WriteLine("PASS AI speech: local protected settings, opt-in, fixed payload, loopback only, errors, limits and cancellation");
    }

    // The server listens only on 127.0.0.1 with an ephemeral port. Even the
    // redirect target is a second loopback listener. No real provider or key.
    static CompanionTalk.Reply Exchange(int status,string content,bool probe,bool abort,bool preview=false){
        var http=new TcpListener(IPAddress.Loopback,0);
        var trap=new TcpListener(IPAddress.Loopback,0);
        http.Start();trap.Start();
        CompanionTalk.Request job=null;
        try{
            string address="http://"+http.LocalEndpoint+"/v1";
            var config=CompanionTalk.Config.Connection(address,"mock",Secret);
            config.Enabled=!probe&&!preview;
            job=new CompanionTalk.Request(config,probe?TalkKind.Connect:preview?TalkKind.Preview:TalkKind.Automatic,
                                          Partner.New(Partner.Cat,0),0,2);
            config.Url="http://"+trap.LocalEndpoint+"/v1";
            CompanionTalk.Reply reply=null;
            var caller=new Thread(new ThreadStart(delegate{reply=status==0?job.Send(1500):job.Send();})){IsBackground=true};
            caller.Start();
            var waiting=http.BeginAcceptTcpClient(null,null);
            using(var handle=waiting.AsyncWaitHandle)Check(handle.WaitOne(5000),"no local request");
            using(var client=http.EndAcceptTcpClient(waiting))
            using(var stream=client.GetStream()){
                stream.ReadTimeout=stream.WriteTimeout=4000;
                var header=new StringBuilder();
                while(header.Length<8192){
                    int ch=stream.ReadByte();
                    if(ch<0)break;
                    header.Append((char)ch);
                    if(ch==10&&header.ToString().EndsWith("\r\n\r\n",StringComparison.Ordinal))break;
                }
                string headers=header.ToString();
                Check(headers.StartsWith("POST /v1/chat/completions HTTP/1.1\r\n",StringComparison.Ordinal),"path or method");
                Check(headers.Contains("\r\nAuthorization: Bearer "+Secret+"\r\n")&&!headers.Contains("Cookie:"),"authorization");
                int length=0;
                foreach(string field in headers.Split('\n'))if(field.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))
                    length=Int32.Parse(field.Substring(15).Trim());
                Check(length>0&&length<2048,"payload length");
                if(headers.IndexOf("100-continue",StringComparison.OrdinalIgnoreCase)>=0)Write(stream,"HTTP/1.1 100 Continue\r\n\r\n");
                var bytes=new byte[length];
                for(int i=0;i<length;){
                    int n=stream.Read(bytes,i,length-i);Check(n>0,"incomplete body");i+=n;
                }
                string body=Encoding.UTF8.GetString(bytes);
                string expected="{\"max_tokens\":80,\"messages\":[{\"content\":\"You are a tiny desktop "+
                    (probe?"companion":"cat")+". Reply in English with one playful, gentle sentence (under 12 words or 25 CJK characters). "+
                    "Plain text only. No links, directions, questions or claims about the person or their surroundings.\",\"role\":\"system\"},"+
                    "{\"content\":\""+(probe?"Say hello.":"Share a small thought about yourself.")+
                    "\",\"role\":\"user\"}],\"model\":\"mock\",\"stream\":false}";
                Check(body==expected,"unexpected outbound fields");
                if(abort)job.Cancel();
                else if(status!=0){
                    string redirect=status==307?"Location: http://"+trap.LocalEndpoint+"/other\r\n":"";
                    Write(stream,"HTTP/1.1 "+status+" Reply\r\nConnection: close\r\nContent-Type: application/json\r\n"+
                        redirect+"Content-Length: "+Encoding.UTF8.GetByteCount(content)+"\r\n\r\n"+content);
                }
                Check(caller.Join(5000),"request did not stop");
                Check(!trap.Pending()&&!http.Pending(),"redirect or repeated call");
                Check(reply!=null&&!reply.Line.Contains(Secret),"secret in reply");
                return reply;
            }
        }finally{if(job!=null)job.Cancel();http.Stop();trap.Stop();}
    }
    static void Write(Stream stream,string text){
        byte[] data=Encoding.UTF8.GetBytes(text);
        stream.Write(data,0,data.Length);
    }
}

#if PAW_CARD_LAB
partial class DesktopCat
{
    static void VerifyTalkFrames(){
        using(var app=new DesktopCat(new FullscreenProbe())){
            app.ready=app.started=app.packRegistered=true;
            app.talk.Enabled=true;app.talk.Interval=60;app.talk.Hold=15;
            app.offerWaiting=true;
            Verify.Check(!app.TalkBlocked(),"undelivered pack does not reset speech");
            var work=new Rectangle(0,0,1280,720);
            app.packDrop=CompanionDrop.TryCreate(work,new Point(640,360),Rectangle.Empty,"test",1,0,1,true,null);
            Verify.Check(app.TalkBlocked(),"pack presentation still blocks speech");
            app.HideDrop();
            Verify.Check(!app.PrepareTalkFrame(new Input{time=0},255)&&app.nextTalk==60&&
                !app.PrepareTalkFrame(new Input{time=59},255)&&app.PrepareTalkFrame(new Input{time=60},255),
                "one minute until the first request");

            app.QueueTalkBubble("hello",61);
            app.nextTalk=121;
            var pending=app.talkBubble;
            Verify.Check(pending!=null&&!app.PrepareTalkFrame(new Input{time=62,textPointer=true},255)&&
                !app.PrepareTalkFrame(new Input{time=63,leftHeld=true},255)&&
                !app.PrepareTalkFrame(new Input{time=64},0)&&app.talkBubble==pending&&app.hideTalkAt==0,
                "keep an unseen reply through text entry, clicks and fading");
            Verify.Check(app.PrepareTalkFrame(new Input{time=65},255)&&app.hideTalkAt==80&&
                app.PrepareTalkFrame(new Input{time=79},255)&&!app.PrepareTalkFrame(new Input{time=80},255)&&
                app.talkBubble==null&&app.nextTalk==121,"hold for 15 seconds from the first clear frame");
            app.QueueTalkBubble("expired",81);
            Verify.Check(!app.PrepareTalkFrame(new Input{time=96},255)&&app.talkBubble==null,
                "discard a stale reply even if the pointer just cleared");
            app.QueueTalkBubble("once",97);
            Verify.Check(app.PrepareTalkFrame(new Input{time=97},255)&&
                !app.PrepareTalkFrame(new Input{time=98,dragging=true},255)&&app.talkBubble==null&&
                !app.PrepareTalkFrame(new Input{time=99},255)&&app.nextTalk==121,"no replay after a drag");
            app.packRegistered=false;
        }
    }
    internal static void VerifyTalkHost(string file,CompanionTalk.Config fixture){
        using(var app=new DesktopCat(new FullscreenProbe())){
            app.talkFile=file;
            app.ready=app.started=app.packRegistered=true;
            var off=fixture.Copy();off.Enabled=false;
            app.SaveTalk(off,Status.Connected);
            Verify.Check(!app.talk.Enabled&&!CompanionTalk.Load(file).Enabled,"probe cannot enable automatic requests");
            app.ChangeTalk("talkOn",0);
            app.ChangeTalk("talkHold",1);
            app.ChangeTalk("talkInterval",1);
            Verify.Check(app.talk.Enabled&&app.talk.Hold==5&&app.talk.Interval==300,"timing settings");
            var role=app.DesktopRole;
            var delayed=new CompanionTalk.Request(app.talk,TalkKind.Automatic,role,0,app.lang);
            app.talkRequest=delayed;
            app.ChangeTalk("talkOn",0);
            app.FinishTalk(delayed,new CompanionTalk.Reply{Result=Status.Connected,Line="obsolete"});
            Verify.Check(!app.talk.Enabled&&app.talkRequest==null&&app.talkBubble==null,"disabled during request");
            app.ChangeTalk("talkOn",0);
            Verify.Check(!app.TalkBlocked(),"unblocked fixture");
            app.hideFromCapture=true;app.privacyReady=false;
            Verify.Check(app.TalkBlocked(),"privacy unavailable");
            app.privacyReady=true;
            app.packLocked=true;Verify.Check(app.TalkBlocked(),"session lock");app.packLocked=false;
            app.packSleep=true;Verify.Check(app.TalkBlocked(),"suspend");app.packSleep=false;
            app.paused=true;Verify.Check(app.TalkBlocked(),"paused");app.paused=false;
            app.fullscreen=true;Verify.Check(app.TalkBlocked(),"full screen");app.fullscreen=false;
            app.talkRequest=new CompanionTalk.Request(app.talk,TalkKind.Automatic,role,0,app.lang);
            app.FinishTalk(app.talkRequest,new CompanionTalk.Reply{Result=Status.Connected,Line="hello"});
            Verify.Check(app.talkBubble!=null&&app.nextTalk>=300,"bubble after response");
            app.ParkTalk(false);
            Verify.Check(app.talkBubble==null&&app.nextTalk==0,"no catch up after pause");
            for(int n=1;n<=3;n++){
                app.talkRequest=new CompanionTalk.Request(app.talk,TalkKind.Automatic,role,0,app.lang);
                app.FinishTalk(app.talkRequest,new CompanionTalk.Reply{Result=Status.Busy});
                Verify.Check(n==3?!app.talk.Enabled:app.talk.Enabled&&app.nextTalk>=n*300,"bounded retries");
            }
            foreach(var issue in new[]{Status.Quota,Status.Auth}){
                app.ChangeTalk("talkOn",0);
                app.talkRequest=new CompanionTalk.Request(app.talk,TalkKind.Automatic,role,0,app.lang);
                app.FinishTalk(app.talkRequest,new CompanionTalk.Reply{Result=issue});
                Verify.Check(!CompanionTalk.Load(file).Enabled&&app.talkStatus==issue,"stop on provider refusal");
            }
            app.talkRequest=new CompanionTalk.Request(app.talk,TalkKind.Preview,role,0,app.lang);
            var preview=app.talkRequest;
            app.ChangeTalk("talkCancel",0);
            app.FinishTalk(preview,new CompanionTalk.Reply{Result=Status.Connected,Line="late"});
            Verify.Check(app.talkSample==""&&app.talkRequest==null&&!app.talk.Enabled,"ignore cancelled preview");
            app.talkRequest=new CompanionTalk.Request(app.talk,TalkKind.Connect,role,0,app.lang);
            app.ChangeTalk("talkForget",0);
            Verify.Check(!File.Exists(file)&&app.talkRequest==null&&!app.talk.Ready,"forget key");
            app.packRegistered=false;
        }
        foreach(var work in new[]{new Rectangle(-1920,-230,1920,1080),new Rectangle(0,0,1280,720)})
        foreach(var head in new[]{work.Location,new Point(work.Right-1,work.Bottom-1),new Point(work.Left+570,work.Top+230)}){
            var pointer=new Point(head.X,head.Y-26);
            var size=new Size(220,53);
            var box=new Rectangle(TalkBubble.Place(work,size,head,pointer,10),size);
            Verify.Check(work.Contains(box)&&!box.Contains(pointer),"bubble bounds and cursor");
        }
        var room=new Rectangle(-10000,-10000,1280,720);
        using(var bubble=new TalkBubble("今天想吃小鱼干。")){
            foreach(float scale in new[]{1f,1.5f,2f})
            for(int i=0;i<20;i++)
                Verify.Check(bubble.ShowAt(new Point(-9600+i,-9600),room.Location,room,scale,0,false),"native bubble");
        }
        VerifyTalkFrames();
        Console.WriteLine("PASS AI speech host: disable, stale replies, privacy, backoff, cost stops, forgetting and negative monitors");
    }
}
#endif
