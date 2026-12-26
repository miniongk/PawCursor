using System;
using System.IO;

namespace Pocket
{
    // Short non-musical impacts synthesized into memory. No devices are opened while muted.
    internal static class Foley
    {
        public static byte[] Synthesize(int id)
        {
            const int rate = 22050;
            int n = (int)(rate*(id==2?.255:id==1?.2:.135));
            var rng = new Random(76+id);
            using(var stream = new MemoryStream())
            using(var w = new BinaryWriter(stream))
            {
                w.Write(0x46464952); w.Write(36+n*2); w.Write(0x45564157); w.Write(0x20746D66); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate*2); w.Write((short)2); w.Write((short)16);
                w.Write(0x61746164); w.Write(n*2);
                double phase=0,filtered=0;
                for(int i=0;i<n;i++)
                {
                    double t=(double)i/rate;
                    double env=(1-Math.Exp(-1200*t))*Math.Exp(-(id==1?28:46)*t)*(1-MathEx.Smooth(.66,1,(double)i/n));
                    double f=id==1 ? 290 + 640*(1-Math.Exp(-56*t)) : id==3 ? 145+115*Math.Exp(-65*t) :
                             id==4 ? 443+720*Math.Exp(-105*t) : 206+390*Math.Exp(-85*t);
                    phase+=MathEx.Tau*f/rate;
                    filtered += (rng.NextDouble()*2-1-filtered)*.28;
                    double signal=env*(.74*Math.Sin(phase)+.12*Math.Sin(1.63*phase)+.34*filtered);
                    if(id==2) signal=filtered*Math.Sin(Math.PI*i/n)*Math.Sin(Math.PI*i/n)*.65;
                    w.Write((short)(MathEx.Clamp(signal,-1,1)*5600));
                }
                return stream.ToArray();
            }
        }
    }
}
