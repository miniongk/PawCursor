#if PAW_CARD_LAB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Pocket;

internal sealed partial class CardRoom
{
    readonly Bitmap live=new Bitmap(420,420,PixelFormat.Format32bppPArgb);
    Rectangle crop,modelCrop,tileCrop;
    string tilePlate;
    int angleChoice;
    internal static int WideSide(string action,PetLook look,bool perform){
        if(perform)return look.CardTrick==12||look.CardTrick==20?410:354;
        if(action=="spinFall"&&look.Myth==CardMyths.FrostDeer)return 420;
        if(action=="meow")return 372;
        return action=="spinFall"||action=="pawLeft"||action=="run"||look.Myth==CardMyths.Ember?364:328;
    }
    void ResetFrame(){crop=modelCrop=tileCrop=Rectangle.Empty;tilePlate=null;}
    static Rectangle PortraitFrame(Bitmap live,PetLook look,double yaw){
        // Reserve the trajectory once. Cropping each new silhouette changes
        // the zoom on each breath and cuts off wings, droplets and ribbons.
        Rectangle r=AnimalBook.PortraitBox(live);
        int myth=look.Myth;
        if(myth==14||myth==26)return new Rectangle(35,12,374,374);
        bool floats=myth==9||myth==13||myth==20||myth==23||myth==24||
            myth==CardMyths.Opera||myth==CardMyths.Kui||myth==CardMyths.Genie||myth==CardMyths.Ember;
        int margin=floats?40:myth!=0?26:look.Buddy>100?17:look.Buddy>0?20:10;
        if(look.Buddy==100+CardTide.Hummer||look.Buddy==100+CardTide.Luna)margin+=22;
        if(look.Buddy==100+CardTide.Puffer)margin+=6;
        if(Math.Abs(yaw)>1.3)margin+=5;
        if(myth==10)r.X+=13;
        if(myth==CardMyths.Opera||myth==CardMyths.Kui)r.Y-=9;
        if(myth==CardMyths.Genie)r.X+=7;
        if(myth==CardMyths.Ember)margin+=7;
        if(myth==9||myth==13)r.Y-=10;
        r.Inflate(margin,margin);
        return r;
    }
    readonly Dictionary<string,Bitmap> faces=new Dictionary<string,Bitmap>();
    static double Angle(PetCard c){return c.Style==3?-.16:-.38+(c.Seed%19)*.012;}
    static void Figure(Graphics g,int id,RectangleF r){
        bool five=id==Shelf.AllFive;
        Shelf.Paint(g,id,r.X+r.Width/2,r.Y+r.Height*(five?.55f:.51f),
            Math.Min(r.Width,r.Height)*(five?.238:1.0));
    }
    // A clear key pose for each printed trick. In particular the firefly
    // should be leaving the cheek, and the ball should be clear of the ears.
    static readonly double[] photoMoments={0,.69,.562,.49,.329,.69,.329,.412,.329,
        .49,.69,.329,.562,.239,.562,.329,.412,.69,.562,.79,.562,.159,.69,.49,.562};
    void MovingPet(Graphics g,int id,PetLook look,RectangleF box,double yaw,RewardKind focus,bool still,bool panel=false,string plate=null){
        double t=still?.73:Math.Max(0,now-entered);
        string action=look.CardAura!=0&&focus==RewardKind.Aura?CardFlairs.State(look.CardAura):"sit";
        bool perform=look.CardTrick!=0&&(focus==RewardKind.Trick||focus==RewardKind.Pet);
        double duration=perform?CardGestures.Duration(look.CardTrick):0;
        double moment=look.CardTrick<photoMoments.Length?photoMoments[look.CardTrick]:.49;
        double age=perform?(still?duration*moment:t%(duration+1.1)):-1;
        Posture pose;
        if(focus==RewardKind.Aura&&look.CardAura!=0){
            pose=CardFlairs.PreviewPose(look.CardAura,id,t,still,look.Buddy==0&&look.Myth==0);
            if(action=="run")yaw=1.04;
        }else{
            pose=Moves.Sit(t+.38,false);
            var spec=AnimalBook.Get(id);
            if(spec!=null)AnimalMotion.Expression(spec,ref pose,"sit",t);
        }
        if(look.Buddy>100&&action=="sit"&&!perform&&Math.Abs(yaw)>.08&&Math.Abs(yaw)<.69)yaw=-.79;
        else if(focus==RewardKind.Coat&&yaw<-.08&&yaw>-.68)yaw=-.65;
        pose.yaw+=yaw;
        if(!still&&action=="sit"&&!perform){
            double dx=mx<0?0:Math.Max(-1,Math.Min(1,(mx-315)/290));
            pose.look=pose.look+new V(dx*.22,.024*Math.Sin(t*1.2),.034*Math.Sin(t*1.4));
            CardManner.Idle(ref pose,look.Mark,t);
        }
        if(age>=0&&age<duration)CardGestures.Pose(look.CardTrick,id,ref pose,age);else age=-1;
        using(var f=Graphics.FromImage(live)){
            f.Clear(Color.Transparent);PenKit.Quality(f);
            f.TranslateTransform(210,306);f.ScaleTransform(2,2);
            renderer.Preview=look;renderer.CardState=action;renderer.CardSeconds=age;
            renderer.CardReduced=still;
            renderer.Draw(f,id,pose,t);
            renderer.CardReduced=reduce;renderer.CardSeconds=-1;renderer.CardState="sit";
        }
        // Preview the whole trajectory without re-framing every moving limb.
        bool wide=perform||focus==RewardKind.Aura;
        Rectangle area;
        if(wide&&!still){
            int side=WideSide(action,look,perform);
            area=new Rectangle(210-side/2,207-side/2,side,side);
        }else if(still)area=AnimalBook.PortraitBox(live);
        else if(plate!=null){
            // A different rig can be playing in the large fitting-room
            // preview while the pointer passes over an outfit thumbnail.
            if(tileCrop.IsEmpty||tilePlate!=plate){
                tileCrop=PortraitFrame(live,look,pose.yaw);tilePlate=plate;
            }
            area=tileCrop;
        }
        else if(panel){
            if(modelCrop.IsEmpty)modelCrop=PortraitFrame(live,look,pose.yaw);
            area=modelCrop;
        }
        else{
            if(crop.IsEmpty)crop=PortraitFrame(live,look,pose.yaw);
            area=crop;
        }
        if(box.Width!=box.Height){
            float size=Math.Min(box.Width,box.Height);
            box=R(box.X+(box.Width-size)*.5f,box.Y+(box.Height-size)*.5f,size,size);
        }
        if(cameraLens!=null){
            // Lock framing using the normal silhouette, then render the same
            // pose at print resolution instead of enlarging the UI thumbnail.
            var clip=g.Save();
            try{
                float sx=box.Width/area.Width,sy=box.Height/area.Height;
                g.SetClip(box,CombineMode.Intersect);
                g.TranslateTransform(box.X+(210-area.X)*sx,box.Y+(306-area.Y)*sy);
                g.ScaleTransform(2*sx,2*sy);
                cameraLens.Preview=look;cameraLens.CardState=action;
                cameraLens.CardSeconds=age;cameraLens.CardReduced=still;
                cameraLens.Draw(g,id,pose,t);
            }finally{g.Restore(clip);}
        }else g.DrawImage(live,box,area,GraphicsUnit.Pixel);
    }
    void Subject(Graphics g,PetCard c,RectangleF r,bool move){
        bool still=reduce||!move;
        var time=still?.4:now-entered;
        if(c.IsFigure){Figure(g,c.Style,r);return;}
        if(c.Kind==RewardKind.Trail){CardTracks.Preview(g,r,c.Style,time,still);return;}
        if(c.Kind==RewardKind.Head||c.Kind==RewardKind.Neck){
            if(cameraLens!=null)cameraLens.WearPreview(g,r,c.Kind==RewardKind.Head,c.Style,time,still);
            else CardWear.Preview(g,r,c.Kind==RewardKind.Head,c.Style,time,still);
            return;
        }
        PetLook v;
        if(!c.Resolve(out v)){Paw(g,r.X+r.Width*.5f,r.Y+r.Height*.5f,r.Width*.32f,A(ink,84),-16);return;}
        MovingPet(g,c.Id,v,r,Angle(c),c.IsMount?RewardKind.Pet:c.Kind,still,false,
            move&&tab==Dress&&selected==null?c.Plate:null);
    }
    void Artwork(Graphics g,PetCard card,RectangleF r,bool show){
        if(cameraLens!=null){Subject(g,card,r,false);return;}
        if(show&&!reduce){Subject(g,card,r,true);return;}
        string key=card.Plate+":"+card.Number;
        Bitmap b;
        if(!faces.TryGetValue(key,out b)){
            if(faces.Count>=32)ClearImages();
            b=new Bitmap(344,344,PixelFormat.Format32bppPArgb);
            using(var f=Graphics.FromImage(b)){
                PenKit.Quality(f);Subject(f,card,R(0,0,344,344),false);
            }
            faces[key]=b;
        }
        g.DrawImage(b,r);
    }
    void Signature(Graphics g,int seed,Color c){
        var s=g.Save();g.TranslateTransform(178,207);g.RotateTransform(-16);
        using(var p=new Pen(c,2.4f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
            int peak=seed%8;
            g.DrawBezier(p,-18,2,5,-42+peak,-12,24,-3,-3);
            g.DrawBezier(p,-3,-3,3,-17-peak,1,9,10,-5);
            g.DrawBezier(p,10,-5,7,10,19,-14,20,-5);
            g.DrawBezier(p,20,-5,21,0,14,1,-13,6);
        }
        Paw(g,28,-10,17,c,17);
        g.Restore(s);
    }
    void Front(Graphics g,PetCard card,bool big){
        int q=card.Edition;Color theme=deep[q];
        var bounds=R(0,0,240,336);Foil(g,q,bounds);
        Fill(g,R(7,7,226,322),q==5?C(0xf5fbff):milk,13);
        Frame(g,R(7,7,226,322),A(theme,73),1.15f,13);
        Paw(g,26,28,17,theme,-12);
        Label(g,card.Category,R(42,13,113,30),15,theme,true,-1);
        Fill(g,R(161,16,59,24),theme,12);
        Label(g,card.Finish,R(162,16,57,24),13,milk,true);
        var viewport=R(14,49,212,179);var s=g.Save();
        using(var p=Round(viewport,11))g.SetClip(p,CombineMode.Intersect);
        bool trail=card.Kind==RewardKind.Trail;
        if(WaterSubject(card)){
            WaterScene(g,viewport,q>=4,big&&!reduce?now:0,card.Seed);
            if(q>=4)Lights(g,q,viewport,big&&!reduce?now:0);
        }else CardScene(g,q,card.Seed,big,trail);
        if(Choice==null){
            var slot=trail?R(18,40,204,204):card.IsFigure&&card.Style==Shelf.AllFive?
                R(19,41,202,202):R(35,49,170,170);
            Artwork(g,card,slot,big);
        }
        g.Restore(s);
        if(card.Legacy==2)Signature(g,card.Seed,C(0xa0601e));
        if(card.Pinned){
            Oval(g,theme,32,67,13,13);Spark(g,32,67,9,milk);
        }
        Label(g,card.Name,R(18,230,204,48),23,ink,true);
        Stroke(g,A(theme,55),1.2f,P(23,278),P(217,278));
        string shortInfo=card.Trial?"图鉴预览":card.Legacy>0?card.Legacy==2?"初版金签":"初版流光":
            card.IsItem?"可搭配":card.Nature;
        Label(g,shortInfo,R(21,279,92,38),14,theme,true,-1);
        Label(g,card.Trial?"未收集":"No. "+card.Number.ToString("00000"),R(112,279,107,38),13,card.Trial?theme:soft,true,1);
        if(q>=1){
            double shine=reduce?.31:big&&mx>0&&mx<550?mx/550:(now*.28+card.Number*.08)%1;
            Sheen(g,bounds,shine,50+q*9,18);
            if(q>=2){Spark(g,209,64,9,milk);Spark(g,29,213,8,milk);}
        }
    }
    void Detail(Graphics g){
        var c=selected;
        Color theme=deep[c.Edition];
        float arrival=reduce?1:EaseOut((now-entered)/.32);
        Oval(g,A(gleam[c.Edition],65),316,383,247,247);
        for(int i=0;i<12;i++){
            double a=i*Math.PI/6;float x=316+(float)Math.Cos(a)*238,y=383+(float)Math.Sin(a)*259;
            Spark(g,x,y,6+i%3*5,A(theme,96));
        }
        var s=g.Save();
        g.TranslateTransform(318,379+22*(1-arrival));
        g.RotateTransform(Choice!=null||reduce?0:mx<0?-2:-2+Math.Max(-2,Math.Min(2,(mx-298)/120)));
        g.ScaleTransform(1.41f,1.41f);g.TranslateTransform(-120,-168);
        Drop(g,R(1,1,238,334),18,3);
        if(back)Reverse(g,c.Edition,c.Trial?-1:(c.Number-1)%5);
        else Front(g,c,true);
        g.Restore(s);
        Zone(R(135,134,368,493),"turn");
        bool voice=c.IsMount&&c.Id>=0;
        bool print=!c.Trial&&c.Id>=0&&Choice==null;
        if(voice)Button(g,R(print?130:174,634,print?116:138,37),print?"听听回应":"听听它的回应","listen",false,14);
        if(print)Button(g,R(voice?254:177,634,116,37),"保存卡面","camera",false,14);
        Label(g,voice&&print?"点卡片翻面":"点击卡片翻面",
            !voice&&!print?R(122,637,390,34):voice&&print?R(377,635,132,36):R(313,635,151,36),14,soft);
        Label(g,c.Finish+"   /   "+c.Category,R(594,127,270,35),17,theme,true,-1);
        if(!c.Trial)Button(g,R(891,124,108,36),c.Pinned?"取消星标":"加星标","pin",c.Pinned,14);
        else Button(g,R(830,123,168,38),IsWish(c)?"取消心愿":book.Wish==null?"设为心愿":"改为这张心愿","wish",IsWish(c),14);
        if(EditingCard){
            Button(g,R(842,185,71,41),"保存","save",true);
            Button(g,R(921,185,71,41),"取消","cancel");
        }else{
            Label(g,c.Name,R(591,175,c.Trial||c.IsItem?407:310,60),34,ink,true,-1);
            if(!c.Trial&&!c.IsItem)Button(g,R(918,185,81,39),"取名字","rename",false,14);
        }
        string sourceLine=c.Trial?(c.Global?"任意主题卡包均有机会获得":"来自「"+book.Sets[c.Series].Name+"」"):
            c.Serial+"      "+c.Found.ToString("yyyy.MM.dd");
        Label(g,sourceLine,R(595,239,402,32),15,soft,false,-1);
        Stroke(g,line,1.5f,P(594,287),P(996,287));
        PetLook look;bool ok=c.Resolve(out look)&&(!c.IsItem||modelCard!=null);
        string story=c.Story;
        if(!ok)story="伙伴包暂时不在，卡片仍会保留。";
        else if(c.IsFigure)story="来自口袋派对，可以直接请到桌面上陪你。";
        else if(c.Kind==RewardKind.Pet)
            story=(c.Style==3?"雪白长毛，蓝金异瞳":c.Title+"  ·  "+Description(look))+"    /    "+c.Nature;
        Label(g,story,R(594,299,410,43),17,ink,true,-1);
        if(c.IsItem&&ok&&modelCard!=null){
            var panel=R(590,353,412,151);
            Fill(g,panel,A(milk,210),20);Frame(g,panel,line,1.25f,20);
            if(Choice==null&&c.Kind==RewardKind.Trail){
                var demo=R(597,361,155,135);
                Fill(g,demo,C(0x34405a),15);
                var cut=g.Save();using(var p=Round(demo,15))g.SetClip(p,CombineMode.Intersect);
                CardTrailPreview.Walk(g,demo,renderer,modelCard.Id,modelLook,now-entered,reduce);
                g.Restore(cut);
            }else if(Choice==null)MovingPet(g,modelCard.Id,modelLook,R(595,356,146,146),-.24,c.Kind,reduce,true);
            Label(g,modelCard.Trial?"专属花色预览":substitute?"另用合适的伙伴预览":"搭配预览",R(756,366,224,30),14,soft,false,-1);
            Label(g,modelCard.Name,R(756,400,225,44),21,theme,true,-1);
            Label(g,c.Kind==RewardKind.Trail?"移动时留下，停下后消散":c.Kind==RewardKind.Trick?"安静坐下后会表演":"可以随时换下或重新搭配",R(756,451,224,32),14,soft,false,-1);
        }else{
            string[] props={"来自","卡片","用途"};
            string[] fields={c.Trial&&c.Global?"全部主题":book.Sets[c.Series].Name,
                c.Legacy==2?"初版纪念 · 金签":c.Legacy==1?"初版纪念 · 流光":c.Trial?"可预览，尚未收集":c.Title,
                c.IsFigure?"直接上桌面":c.Kind==RewardKind.Myth?"独立伙伴，可以穿戴配饰":"桌面陪伴，自由搭配"};
            for(int j=0;j<3;j++){
                Label(g,props[j],R(595,354+48*j,66,42),15,soft,false,-1);
                Label(g,fields[j],R(675,354+48*j,321,42),17,ink,true,-1);
            }
        }
        bool lockedHost=c.IsItem&&modelCard!=null&&modelCard.Trial;
        if(ok&&Choice==null){
            string use=c.Trial?"去拆卡包":session!=null?"带回预览":c.IsItem?(substitute?"换伙伴并使用":"用在"+modelCard.Name+"身上"):"到桌面陪我";
            if(lockedHost&&!c.Trial)use="去看看"+modelCard.Name;
            Button(g,R(593,533,c.IsFigure?404:230,55),use,c.Trial?"find":lockedHost?"needPartner":"choose",true,18);
            if(!c.IsFigure)Button(g,R(834,533,164,55),c.IsItem?"试搭一下":"去搭配","try",false,17);
        }
        string note=c.Trial?"图鉴可以自由预览，收集后可以带到桌面。":c.IsItem&&substitute?"当前伙伴不适用，确认后会换成上面的伙伴。":c.IsItem?"装扮不会消耗，其他伙伴也能反复使用。":"每个编号都可以保留自己的搭配。";
        if(c.IsFigure&&!c.Trial)note="卜卜和五球保留各自的原版装扮方式。";
        if(lockedHost)note="花色已收集。收下适合的伙伴后，就可以一起带到桌面。";
        if(c.Trial)note=c.Global?"设为心愿后，下次抽到同品质通用奖励会优先给你这张。":"设为心愿后，下一包对应主题的常规包就有它。";
        if(c.Trial&&c.Kind==RewardKind.Pet&&c.Style==0)note="基础伙伴可直接去搭配。许愿后可收集带编号的卡片。";
        Label(g,note,R(594,607,410,36),14,soft,false,-1);
        if(c.Trial)Label(g,"一次可许一个心愿。首个体验包的内容固定。",R(594,641,410,30),13,soft,false,-1);
        if(siblings.Count>1&&Choice==null&&!EditingCard){
            Button(g,R(594,643,104,36),"‹ 上一张","newer",false,14);
            Label(g,"同款   "+(sibling+1)+" / "+siblings.Count,R(700,643,190,36),15,soft,true);
            Button(g,R(893,643,104,36),"下一张 ›","older",false,14);
        }
        if(Choice!=null){
            Label(g,"已准备好，去桌面见！",R(593,533,404,55),21,theme,true);
            float a=reduce?1:Sat((now-chosen)/.88);
            float h=239-137*EaseOut(a),x=318+(860-318)*a*a,y=324+435*a*a-132*(float)Math.Sin(a*Math.PI);
            var r=R(x-h/2,y-h/2,h,h);
            if(Choice.IsFigure)Figure(g,c.Id,r);
            else MovingPet(g,Choice.Id,modelLook,r,-.32,RewardKind.Pet,reduce);
        }
    }
    static string Description(PetLook v){
        switch(v.Print){
            case PrintType.Socks:return "白袜子";
            case PrintType.Freckles:return "小雀斑";
            case PrintType.Splash:return "斑块";
            case PrintType.Domino:return "小面罩";
            case PrintType.LynxPoint:return "虎斑重点色";
            case PrintType.Blaze:return "白鼻筋";
        }
        return v.Long?"蓬松长毛":v.Variety!=0?"自然变体":"原生花纹";
    }
}

// Only nudge the head and gaze after locomotion and collisions have been
// solved. Keep the same tiny mannerism on the portrait and on the desktop.
internal static class CardManner
{
    internal static void Idle(ref Posture pose,byte mark,double time){
        if(mark==0)return;
        double wave=Math.Sin(time*(1.2+.12*(mark%5))+mark);
        double pulse=Ease.Pulse(Ease.Fraction(time/4.2+mark*.01),.56,.2);
        switch((mark-1)%6){
            case 0:pose.look.y+=.07*pulse;pose.gazeY+=.09*pulse;break;
            case 1:pose.look.z+=.13*pulse;pose.pupil+=.09*pulse;break;
            case 2:pose.look.z+=.08*wave;pose.smile+=.18*pulse;break;
            case 3:pose.earL+=.14*pulse;pose.look.x+=.08*pulse;break;
            case 4:pose.look.y-=.07*pulse;pose.gazeX+=.13*wave;break;
            case 5:pose.look.y-=.055;pose.look.x+=.065*wave;break;
        }
    }
}
#endif
