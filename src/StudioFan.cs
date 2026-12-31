#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

internal sealed partial class CardRoom
{
    int turning=-1,turnAfter=-1;
    bool autoFan;
#if !PAW_PORTABLE
    CardBook.FlipWrite fanWrite;
#endif
    void CancelFanWrite(){
#if !PAW_PORTABLE
        if(fanWrite!=null){fanWrite.Cancel();fanWrite=null;}
#endif
    }
    void FailTurn(){
        CancelFanWrite();
        autoFan=rarityCue=false;turning=turnAfter=-1;
        Notify("暂时无法保存，请再点一下这张卡");
    }
    double beganTurn,nextTurn,turnLength,settledAt=-10;
    readonly double[] faceAt={-10,-10,-10,-10,-10};

    bool WaitingFan {get{return modal==2&&(book.Pending||turning>=0);}}
    bool FanAnimating {get{return modal==2&&(turning>=0||autoFan||turnAfter>=0||now-settledAt<1.05);}}
    int NextBack(){
        for(int i=0;i<5;i++)if(i!=turning&&!book.IsOpen(i))return i;
        return -1;
    }
    void StartFan(bool resumed){
        CancelFanWrite();
        modal=2;prizes=new PetCard[5];fanNew=0;turning=turnAfter=-1;
        autoFan=firstCompleted=collectionComplete=false;rarityCue=false;
        for(int i=0;i<5;i++){
            prizes[i]=book.Current(i);faceAt[i]=-10;
            if(book.IsOpen(i)&&prizes[i].First)fanNew++;
        }
        revealedAt=now;nextTurn=reduce?now:now+.57;settledAt=now-10;
        hasGift=false;tear=0;tabStopKey="";hits.Clear();over="";
        if(!resumed)Sound(CardCue.Tear);
        fanCue=!reduce&&Audible;
    }
    void FinishFan(){
        autoFan=false;turnAfter=-1;
        remainingGeneral=book.RemainingShared;
        var volumes=new CardVolumes(book);
        firstCompleted=volumes.FirstComplete&&Array.Exists(prizes,c=>c.First&&CardVolumes.Original(c.Plate));
        collectionComplete=volumes.Complete;
        packet=book.SuggestTheme(packet);
        session.Rebind();savedIndex=-2;
        try{session.Prefs.Filed();}
        catch(IOException){Notify("卡片已入册，暂时无法更新寄存标记");}
        catch(UnauthorizedAccessException){Notify("卡片已入册，暂时无法更新寄存标记");}
        if(DailyMode)hasGift=ScheduledGift;
        if(drawer==StudioIndex.Album){category=0;finding="";FillStrip(true);}
        else FillStrip(false);
        tabStopKey="";hits.Clear();over="";
    }
    void StartTurn(int i){
        if(!InProgress||i<0||i>=5||book.IsOpen(i))return;
        turning=i;beganTurn=now;turnLength=reduce?0:.42+.026*Math.Max(0,prizes[i].Edition-1);
#if !PAW_PORTABLE
        if(liveWindow){
            try{fanWrite=new CardBook.FlipWrite(book,i);}
            catch(IOException){FailTurn();return;}
            catch(UnauthorizedAccessException){FailTurn();return;}
        }
#endif
        rarityCue=Audible&&prizes[i].Edition>0;
        TurnSound();
        if(reduce)AdvanceFan();
    }
    void PickBack(int i){
        if(!InProgress||i<0||i>=5||i==turning||book.IsOpen(i))return;
        autoFan=false;
        if(turning>=0||!reduce&&now-revealedAt<.51){
            // Retain one explicit next tap. Repeated taps never advance
            // additional cards automatically or change the current target.
            turnAfter=i;
            return;
        }
        turnAfter=-1;StartTurn(i);
    }
    void ToggleAutoFan(){
        if(!InProgress)return;
        autoFan=!autoFan;turnAfter=-1;tabStopKey="";
        if(autoFan&&turning<0){
            nextTurn=Math.Max(now,reduce?now:revealedAt+.57);
            AdvanceFan();
        }
    }
    void AdvanceFan(){
        if(turning<0){
            if(!InProgress){autoFan=false;turnAfter=-1;return;}
            if(turnAfter>=0&&(reduce||now-revealedAt>=.51)){
                int i=turnAfter;turnAfter=-1;StartTurn(i);
            }
            else if(autoFan&&now>=nextTurn)StartTurn(NextBack());
            return;
        }
        int k=turning;
        double dt=now-beganTurn;
        if(!book.IsOpen(k)&&(reduce||dt>=turnLength*.5)){
            try{
                // Commit only when the back actually turns away. The last
                // flip and the completed packet are one atomic disk write.
#if !PAW_PORTABLE
                if(fanWrite!=null){
                    if(!fanWrite.Commit(now)){
                        // Hold the edge, never show a face until it is durable.
                        beganTurn=now-turnLength*.5;
                        return;
                    }
                    fanWrite=null;
                }else
#endif
                if(!book.Flip(k,true))throw new IOException("Invalid turn");
            }catch(IOException){FailTurn();return;}
            catch(UnauthorizedAccessException){FailTurn();return;}
            if(prizes[k].First)fanNew++;
            faceAt[k]=now;
            if(rarityCue&&dt<turnLength+.26)Sound(PackSounds.Reveal(prizes[k].Edition));
            rarityCue=false;
        }
        if(!reduce&&dt<turnLength)return;
        turning=-1;settledAt=now;
        nextTurn=now+(reduce?.66:.255+.04*prizes[k].Edition);
        if(!book.Pending)FinishFan();
    }
    void FanAction(string op){
        int n=op.StartsWith("prize",StringComparison.Ordinal)?Suffix(op,5):-1;
        if(WaitingFan){
            if(op=="autoFan")ToggleAutoFan();
            else if(op=="nextFace")PickBack(NextBack());
            else if(n>=0&&n<5)PickBack(n);
            return;
        }
        if(op=="done"){DismissFan();return;}
        if(op=="again"&&DailyMode&&book.CanContinue){DismissFan();OpenWrapper();return;}
        if(n>=0&&n<5&&(reduce||now-settledAt>.17)){
            var c=prizes[n];DismissFan();Drawer(0);PickCard(c,false);
        }
    }
    void FoldFan(){
        CancelFanWrite();
        if(!book.Pending&&turning>=0)FinishFan();
        turning=turnAfter=-1;autoFan=false;tabStopKey="";
        if(book.Pending){
            session.Rebind();savedIndex=-2;hasGift=true;FillStrip(false);
        }
    }

    // A uniform indigo print keeps the illustration, title, rarity and
    // duplicate status secret. Only light escaping the paper gives a hint.
    void SealedPrint(Graphics g,RectangleF r,int slot,bool hot,float amount){
        int rank=prizes[slot].Edition;
        double phase=reduce?0:Math.Min(2,Math.Max(0,now-revealedAt-.11))*Math.PI;
        float breathe=(float)(.5+.5*Math.Cos(phase+slot*1.87));
        Color shine=rank==1?C(0xba8bff):rank==2?C(0xffb932):rank==3?C(0xff7263):rank==4?C(0xffbf42):C(0x6bdfe7);
        Color metal=C(0xf4d79b);
        Drop(g,r,13,2);
        if(rank>0){
            int energy=rank==1?4:rank<=3?8:10;
            for(int n=5;n>0;n--){
                var halo=r;
                float w=(rank==1?.86f:rank<4?1.55f:1.98f)*n;
                halo.Inflate(w,w);
                Fill(g,halo,A(shine,(int)(energy*(.7+.45*breathe+amount*1.35))),13+w);
            }
        }
        Shade(g,r,C(0x364f64),C(0x142539),69,13);
        var clip=g.Save();
        using(var path=Round(r,13))g.SetClip(path,CombineMode.Intersect);
        for(int j=0;j<32;j++){
            double theta=j*Math.PI/16;
            float u=(float)Math.Cos(theta),v=(float)Math.Sin(theta);
            using(var p=new Pen(A(metal,j%2==0?23:11),j%2==0?1:.8f))g.DrawLine(p,37*u,37*v,138*u,138*v);
        }
        for(int j=0;j<2;j++){
            float a=64+j*4,b=79+j*4;
            using(var p=new Pen(A(metal,j==0?166:73),j==0?1.25f:.9f))g.DrawEllipse(p,-a,-b,a*2,b*2);
        }
        var s=g.Save();g.RotateTransform(45);
        Frame(g,R(-37,-37,74,74),A(metal,120),1,13);
        g.Restore(s);
        Oval(g,C(0x243b50),0,0,37,37);Paw(g,0,1,47,metal,-13);
        for(int sign=-1;sign<=1;sign+=2){
            Spark(g,sign*65,0,6,metal);Spark(g,0,sign*77,6,metal);
            Spark(g,-sign*43,sign*38,3.6f,A(metal,218));
            Spark(g,sign*59,sign*69,3,A(metal,190));
        }
        g.Restore(clip);
        Frame(g,r,C(0xfff8e8),2,13);
        if(rank>0)Frame(g,r,A(shine,rank==1?55:86),2,13);
        Frame(g,R(-82,-110,164,220),A(metal,205),1.25f,9);
        Frame(g,R(-78,-106,156,212),A(metal,75),.8f,7);
        Label(g,"P A W C U R S O R",R(-76,-103,152,19),11,metal,true);
        Label(g,"0"+(slot+1),R(-50,83,100,22),13,metal,true);
        if(hot||amount>.02)Shade(g,r,A(Color.White,hot?30:16),A(metal,2),70,13);
        if(rank>=1){
            float x=(slot%2==0?1:-1)*(rank==1?53:61);
            float y=-117.5f;
            for(int n=5;n>0;n--){
                var glow=rank>=4&&n>3?C(0xff8ec6):shine;
                Oval(g,A(glow,(int)((rank==1?10:23)*(1+breathe*.44))),x,y,n*(rank==1?5:7),n*(rank==1?1.3f:2.3f));
            }
            Spark(g,x,y,rank==1?4.5f:7+4*breathe,Color.White);
            if(rank>=3)Spark(g,x-12,y-4,3.2f,C(0xfffbd9));
            if(rank>=4){
                Spark(g,-x,117,8+3*breathe,C(0xffffff));
                Spark(g,-x+11,121,4,shine);
            }
        }
    }
    void FanCard(Graphics g,int i,float x,float y,float entrance,float spread){
        var c=prizes[i];string op="prize"+i;
        bool active=turning==i;
        float u=active&&!reduce&&turnLength>0?Sat((now-beganTurn)/turnLength):1;
        float arch=active?(float)Math.Sin(u*Math.PI):0;
        float squash=active?Math.Max(.016f,(float)Math.Abs(Math.Cos(u*Math.PI))):1;
        bool hidden=!book.IsOpen(i);
        bool hot=over==op||tabStopKey==op||turnAfter==i;
        var s=g.Save();g.TranslateTransform(x,y-arch*17);
        g.RotateTransform((i-2)*3.5f*spread+arch*2);
        float scale=.68f+.32f*entrance;
        g.ScaleTransform(scale*squash,scale*(1+arch*.055f));
        var rect=R(-90,-118,180,236);
        if(hidden)SealedPrint(g,rect,i,hot,arch);
        else{
            if(c.Edition>=4){
                for(int n=4;n>0;n--){
                    var halo=rect;halo.Inflate(n*4,n*4);
                    Fill(g,halo,A(C(0xffcd4c),15),14+4*n);
                }
            }
            PlatePaper(g,rect,c.Edition,13,true);
            Label(g,c.Finish,R(-71,-103,129,27),14,edgeInk[c.Edition],true,-1);
            if(c.First){
                var badge=R(40,-103,33,24);
                Fill(g,badge,night,12);Label(g,"新",badge,13,Color.White,true);
            }
            TileArt(g,c,R(-78,-76,156,156));
            Label(g,c.Name,R(-83,78,166,32),19,night,true);
            if(!reduce&&c.Edition>=1){
                float phase=Sat((now-faceAt[i]-.095)/.74);
                if(phase>0&&phase<1)Sheen(g,rect,phase,c.Edition==1?70:116,13);
            }
        }
        if(arch>.001)Shade(g,rect,A(Color.White,(int)(arch*70)),A(C(0x4c3723),(int)(arch*58)),active&&!hidden?0:180,13);
        g.Restore(s);
    }
}
#endif
