#if PAW_RUST
using System;
using System.Runtime.InteropServices;

namespace Pocket
{
    internal static partial class Art
    {
        internal sealed partial class Body
        {
            [StructLayout(LayoutKind.Sequential)]
            struct VolumeParams
            {
                public const int Relight=1,Reindex=2;
                public int count,w,h,fw,fh,flags;
                public float cp,sp,cy,sy,mr,mc,row0,ry,cs,sn,floor;
            }

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            unsafe delegate void ProjectVolume(Sample* src,Pigment* colors,uint* lit,float* ring,
                int* left,int* right,
                uint* dst,uint* tex,VolumeParams* args);

#if PAW_NATIVE_SCENE
            // Consecutive non-transparent samples on the same latitude share
            // the complete lens and normal data, including the hood profile.
            [StructLayout(LayoutKind.Sequential)]
            struct ScanRow
            {
                public int Offset,Length;
                public float X,Center,Y,Radius,Band,Cos,Ny,Occlusion;
            }
            readonly Plane<ScanRow> rows;
            readonly Plane<byte> indices;

            // A latitude band has far fewer distinct pigments than samples.
            // Include exact premultiplied edge colours. Any overflow falls
            // back to the dense chart without reducing precision.
            const int BandHeight=24;
            unsafe bool IndexColors(uint* src,out Plane<Pigment> table,out Plane<byte> map)
            {
                table=null;map=null;
                int slots=((h+BandHeight-1)/BandHeight)*256;
                if(count<=slots*2)return false;
                bool done=false;
                try{
                    table=new Plane<Pigment>(slots);
                    map=new Plane<byte>(count);
                    Span<int> keys=stackalloc int[512];
                    int at=0;
                    for(int y=0;y<h;y+=BandHeight){
                        int start=(y/BandHeight)*256;
                        int used=0;
                        keys.Clear();
                        for(int j=y*w,end=Math.Min(h,y+BandHeight)*w;j<end;j++){
                            uint c=src[j];
                            if(c<0x01000000)continue;
                            int k=(int)(unchecked(c*2654435761u)>>23);
                            while(keys[k]!=0 && table[keys[k]-1].Color!=c)k=(k+1)&511;
                            if(keys[k]==0){
                                if(used==256)return false;
                                table[start+used].Color=c;
                                keys[k]=start+(++used);
                            }
                            map[at++]=(byte)(keys[k]-start-1);
                        }
                    }
                    done=at==count;
                    return done;
                }finally{
                    if(!done){
                        table?.Retire();map?.Retire();
                        table=null;map=null;
                    }
                }
            }
            readonly int rowCount,rowFlags;
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            unsafe delegate void RowProjector(ScanRow* lines,int n,Pigment* colors,float* ring,
                int* left,int* right,uint* dst,uint* tex,VolumeParams* args,byte* indices);
            static readonly RowProjector NativeRows=BindRows();
            static unsafe RowProjector BindRows()
            {
                // On older CPUs a cached v2 mesh outperforms reconstructing
                // the hemisphere one scalar at a time.
                IntPtr bind=Cat.PocketRowsEntry;
                if(bind==IntPtr.Zero || sizeof(ScanRow)!=40 || sizeof(Pigment)!=4 || sizeof(VolumeParams)!=68)return null;
                IntPtr entry=((delegate* unmanaged[Cdecl]<IntPtr>)bind)();
                return entry==IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<RowProjector>(entry);
            }
#endif
            static readonly ProjectVolume NativeProject=BindProjection();

            static unsafe ProjectVolume BindProjection()
            {
                // Use the same validated module as the cat renderer. Earlier
                // builds without this optional export keep using Project().
                IntPtr entry=Cat.PocketRasterEntry;
                if(entry==IntPtr.Zero || sizeof(Sample)!=32 || sizeof(Pigment)!=4 || sizeof(VolumeParams)!=68)return null;
                return Marshal.GetDelegateForFunctionPointer<ProjectVolume>(entry);
            }
        }
    }
}
#endif
