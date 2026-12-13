using System;
using System.Runtime.CompilerServices;
namespace LovePlus.Scenario
{
    //178738 filters15..18: original1d6c50 auto contrast, then1d9cf4 sepia
    //or1d6f84 monochrome. Public input is RGBA; native buffers are BGRA.
    public static class LovePlusCameraTone
    {
        public static byte[] Apply(byte[] rgba,int width,int height,int item)
        {
            if(rgba==null||width<1||height<1||rgba.Length!=checked(width*height*4))throw new ArgumentException("Invalid RGBA frame.");
            if(item<14||item>17)throw new ArgumentOutOfRangeException(nameof(item));
            var result=Adjust(rgba,width,height,item);
            for(var offset=0;offset<result.Length;offset+=4)
            {
                var luminance=Luminance(result,offset);
                if(item<16)
                {
                    var contrast=(int)F((luminance-128)*1.3f);
                    result[offset]=(byte)Clamp(contrast+130,0,255);
                    result[offset+1]=(byte)Clamp(contrast+120,0,255);
                    result[offset+2]=(byte)Clamp(contrast+100,0,255);
                }
                else result[offset]=result[offset+1]=result[offset+2]=(byte)luminance;
            }
            return result;
        }
        private static byte[] Adjust(byte[] rgba,int width,int height,int item)
            => AdjustExposure(rgba,width,height,item%2==0?50:-50);
        internal static byte[] AdjustExposure(byte[] rgba,int width,int height,int adjustment)
        {
            var result=(byte[])rgba.Clone();
            var sum=0;var samples=0;
            for(var y=0;y<height;y+=4)
                for(var x=0;x<width;x+=4)
                {
                    var offset=(y*width+x)*4;
                    if(result[offset+3]==0)continue;
                    var value=Luminance(result,offset);
                    if(value>=5&&value<=250){sum+=value;samples++;}
                }
            var bias=samples==0?0:(int)((127-sum/samples)*.5f);
            if(bias>0)bias=(int)F(bias*.6f);
            var low=127-Clamp(bias+adjustment+25,5,127);
            var high=382-Clamp(bias+adjustment+240,127,255);
            for(var offset=0;offset<result.Length;offset+=4)
            {
                if(result[offset+3]!=0)
                {
                    var value=Luminance(result,offset);
                    if(value==0||value==255)result[offset]=result[offset+1]=result[offset+2]=(byte)value;
                    else
                    {
                        var first=F((float)Curve(value,high)/value);
                        var second=F((float)Curve(value,low)/value);
                        for(var channel=0;channel<3;channel++)
                        {
                            var c=result[offset+channel];
                            var a=Clamp((int)F(128+F(((int)F(c*first)-128)*1.1f)),0,255);
                            var b=Clamp((int)F(128+F(((int)F(c*second)-128)*1.1f)),0,255);
                            result[offset+channel]=(byte)((a+b)/2);
                        }
                    }
                }
            }
            return result;
        }
        private static int Luminance(byte[] rgba,int offset)=>(int)F(F(F(rgba[offset]*.299f)+F(rgba[offset+1]*.587f))+F(rgba[offset+2]*.114f));
        // A native VFP instruction rounds each result to binary32. The bit roundtrip
        // and call boundary also prevent a JIT from fusing multiply-add operations.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
        private static int Curve(int value,int point)=>point<value?(value-point)*127/(255-point)+128:value*127/point;
        private static int Clamp(int value,int minimum,int maximum)=>Math.Max(minimum,Math.Min(maximum,value));
    }
}
