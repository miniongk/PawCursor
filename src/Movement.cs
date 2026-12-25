using System;

// Procedural gait cycles. Each foot has a stance interval at constant ground
// speed followed by a smooth swing, so stride follows distance, not a timer.
internal static partial class Moves
{
    static double C(double cycles){return Math.Cos(Ease.Tau*cycles);}
    static double S(double cycles){return Math.Sin(Ease.Tau*cycles);}
    static double Fade(double t,double a,double b){return Ease.Ramp(t,a,b);}
    static double Bump(double t,double c,double h){return Ease.Pulse(t,c,h);}
    static double Lift(double t){return Math.Sin(Math.PI*Ease.Limit(t));}
    static double Hold(double t,double a,double b,double c,double d){return Ease.Window(t,a,b,c,d);}
    static double L(double a,double b,double w){return Ease.Mix(a,b,w);}

    public static Posture Idle(double time)
    {
        double t=Ease.Fraction(time*.25),wave=S(t),breath=.5-.5*C(t*2);
        Posture p=Posture.Stand();
        p.hips.x=p.chest.x=.7*wave;
        p.hips.y+=.5*breath;p.chest.y+=.9*breath;
        double glance=Hold(t,.40,.61,.62,.835);
        p.head=new V(.9*wave,53.7-.7*C(2*t-.087),23);
        p.look=new V(.105*glance,0,.07*glance);
        p.open=1-Hold(t,.265,.293,.311,.35);
        p.earL=.18*Bump(t,.596,.052)-.07*Bump(t,.648,.043);
        p.spreadL=1.7*p.earL;
        p.earR=.17*Bump(t,.66,.05);
        p.spreadR=1.45*p.earR;
        p.Tail(.873,.245*wave,.96-.14*C(t*2+.07),.524*S(t-.136));
        return p;
    }
    public static Posture Sit(double time,bool busy)
    {
        double t=Ease.Fraction(time/(busy?3.2:4)),w=S(t),breath=.5-.5*C(2*t);
        Posture p=Posture.Stand();
        p.hips=new V(0,14,-6);p.chest=new V(0,33+breath*.9,3.5);
        p.head=new V(.5*w,63.15-.65*C(2*t-.09),12);
        p.look=new V(.471,-.035,.15+(busy?.158:.052)*w);
        p.fl=new V(7.5,0,18);p.fr=new V(-7.5,0,18);
        p.bl=new V(16,0,8);p.br=new V(-16,0,8);
        p.Tail(0,2.35+.07*w,.22*Bump(t,.55,.135),-2.1+.28*S(t-.10));
        p.open=1-Hold(t,.366,.392,.411,.448);
        if(busy){p.Ears(.08*w,.09*w);p.spinner=1;}
        return p;
    }
    public static Posture Sleep(double time)
    {
        Posture p=Posture.Stand();
        double t=Ease.Fraction(time/3.6),breath=.5-.5*C(t);
        p.hips=new V(6,12+breath,-15);p.chest=new V(-2,12+1.3*breath,5);
        p.head=new V(4,14.32-.36*C(t-.09),22);p.look=new V(.91,.17,.244);
        p.fl=new V(13,0,9);p.fr=new V(-4,0,16);
        p.bl=new V(17,0,1);p.br=new V(-9,0,-10);
        p.curlFL=p.curlFR=1;p.curlBL=p.curlBR=.6;
        p.scale=1+.026*breath;
        p.Tail(-.174,1.47,0,2.44+.09*breath);
        p.Ears(.14,.07);p.spreadL=.1;
        p.open=0;p.snooze=1;
        return p;
    }
    public static Posture Settle(double t)
    {
        // Hips touch down first. Advance the forefeet before lowering the
        // shoulders, turn inwards, then fold the paws under the cheek.
        Posture p=Posture.Mix(Idle(0),Sit(0,false),Fade(t,.005,.26),Fade(t,.055,.302));
        if(t<.28)
        {
            p.look.z+=.03*Lift(t/.28);
            p.look.y+=.095*Fade(t,.02,.25);
            p.bl.y=p.br.y=6.8*Lift(t/.255);
            return p;
        }
        double lower=Fade(t,.373,.567),tuck=Fade(t,.59,.79),chin=Fade(t,.764,.92);
        Posture crouch=Sit(0,false);
        crouch.hips=new V(0,11,-11.55);crouch.chest=new V(0,12,6);
        crouch.head=new V(0,32,16);crouch.look=new V(.14,.10,.15);
        crouch.fl=new V(8,0,24);crouch.fr=new V(-8,0,24);
        crouch.bl=new V(14,0,-5);crouch.br=new V(-14,0,-5);
        var bed=Sleep(0);
        p=Posture.Mix(p,crouch,lower);
        p.hips.z=L(-6,-15,Fade(t,.35,.8));
        p.fl.y=2.4*Bump(t,.43,.05);
        p.fr.y=2.4*Bump(t,.506,.055);
        p.head.y=62.5-1.1*Fade(t,.28,.365)-29.4*Fade(t,.36,.61);
        p.head.z=12+4*Fade(t,.38,.6);
        p.look.y=.05+.05*lower;
        p.earL=p.earR=.14*lower;
        p=Posture.Mix(p,bed,tuck);
        p.hips.y+=1*Bump(t,.78,.115);
        p.chest.y+=1*Bump(t,.78,.115);
        p.hips.x=6*Fade(t,.61,.81);
        p.head.x=5*tuck-chin;
        p.head.y=62.5-1.1*Fade(t,.28,.365)-29.4*Fade(t,.36,.61)-9*Fade(t,.58,.8)-9.4*Fade(t,.78,.895)+.45*Fade(t,.89,.94);
        p.head.z=12+4*Fade(t,.38,.6)+5*Fade(t,.58,.815)+chin;
        p.look=new V(.47-.33*Fade(t,.38,.594)+.77*Fade(t,.605,.913),
            .05+.05*lower-.07*tuck+.14*chin,.15-.06*tuck+.15*chin);
        p.fl=V.Mix(new V(7.5,p.fl.y,18+lower*6),new V(13,0,19),tuck);
        p.fl.z-=10*Fade(t,.77,.905);
        p.fr=V.Mix(new V(-7.5,p.fr.y,18+lower*6),bed.fr,Fade(t,.59,.81));
        p.Tail(-.174*Fade(t,.63,.82),2.35-.88*Fade(t,.415,.82),0,-2.1+4.54*Fade(t,.40,.946));
        p.open=Ease.Limit(1-.3*Bump(t,.365,.045)-.26*Fade(t,.43,.6)-.72*Fade(t,.58,.815));
        p.snooze=0;p.scale=1-.055*Bump(t,.892,.05);
        return p;
    }

    public static Posture Stride(bool run,double phase,double distance)
    {
        double t=Ease.Fraction(phase);
        Posture p=Posture.Stand();
        if(run)
        {
            // Spine contracts on landing and extends through the flight phase.
            double arch=C(t-.36),bob=2*C(2*t+.26);
            p.hips=new V(0,28+4.5*C(t+.14)+bob,-16-4.5*arch);
            p.chest=new V(0,29+4*C(t-.3)+bob,14+5*arch);
            p.head=new V(0,49+2.6*arch+bob,27+5*arch);
            p.look.y=.122+.105*C(t+.08);
            p.Tail(.349+.227*C(t-.16),.087*S(t),.209+.489*C(t-.42),.174*S(t-.147));
            p.ripple=.1;p.wave=-Ease.Tau*t;
            p.Ears(.12+.09*C(t+.06),.09+.07*S(t+.07));
        }
        else
        {
            double back=S(t-.06),lead=-C(t-.06);
            p.hips=new V(1.6*back,27.4+1.3*C(t*2+.38),-16.5);
            p.chest=new V(1.4*lead,29+1.3*C(t*2-.12),14);
            p.head=new V(-C(t-.12),52+1.2*C(t*2-.28),24.5+.8*C(t*2-.3));
            p.hipTilt=.106*back;p.chestTilt=.086*lead;
            p.look=new V(0,.052+.038*C(t*2-.2),.035*C(t-.06));
            p.Tail(.838+.07*C(t*2+.2),.208*S(t-.204),1.082+.157*C(t*2-.05),-.524*S(t+.069));
        }
        for(int i=0;i<4;i++)
        {
            double curl;
            V step=Step(run,t,i,distance,out curl);
            p.Put(i,step);
            switch(i){case 0:p.curlFL=curl;break;case 1:p.curlFR=curl;break;case 2:p.curlBL=curl;break;default:p.curlBR=curl;break;}
        }
        return p;
    }
    static readonly double[] trot={.25,.75,0,.5}, gallop={.51,.43,0,.07};
    public static V Step(bool run,double t,int leg,double distance,out double curl)
    {
        bool front=leg<2;
        double phase=Ease.Fraction(t-(run?gallop:trot)[leg]);
        double duty=run?.27:.62, swing=Ease.Limit((phase-duty)/(1-duty));
        double center=run?(front?22:-16):(front?17:-17);
        double z=center+distance*(duty*.5-phase+Ease.Smooth(swing));
        double width=run?(front?7.5:9):8.6-1.4*Lift(swing);
        double y=Lift(swing+.09*Lift(swing*.94)*(.54-swing+.45));
        y=Lift(swing+.082*swing*(1-swing)*3.5);
        // The toes clear the ground quickly and then uncurl before landing.
        double height=run?(front?13:12):(front?10.5:9);
        double amount=Lift(swing);
        y=height*amount*(1.39-.8*swing);
        curl=(run?.9:.8)*Ease.Limit(amount*amount*(1.96-2.13*swing)+.39*amount*(1-swing));
        return new V((leg%2==0?1:-1)*width,y,z);
    }
}
