using System;

// Desktop-only call site from src/CardFaces.cs. The surrounding card UI stays out of this DLL.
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
