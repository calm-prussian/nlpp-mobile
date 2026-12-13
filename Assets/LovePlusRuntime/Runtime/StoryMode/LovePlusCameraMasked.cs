using System;
using System.Runtime.CompilerServices;
namespace LovePlus.Scenario
{
    /// <summary>Original 1d6074 filters 2..5. The second image must be the independent
    /// Scene 9 readback consumed by 1d5564; it is not the photo alpha channel.</summary>
    public static class LovePlusCameraMasked
    {
        public static byte[] Apply(byte[] rgba,byte[] mask,int width,int height,int item)
        {
            if(rgba==null||mask==null||width<16||height<16||width%4!=0||height%4!=0||rgba.Length!=width*height*4||mask.Length!=rgba.Length)throw new ArgumentException();
            if(item<2||item>5)throw new NotSupportedException();
            if(item>3)return Glow(rgba,mask,width,height,item);
            var source=Exposure(rgba,width,height);
            var original=(byte[])source.Clone();
            for(int i=0;i<source.Length;i+=4)source[i+3]=(byte)(mask[i]==0?255:0);
            int factor=item==2?4:2,radius=item==2?5:3,w=(width/factor)&~3,h=(height/factor)&~3;
            var small=Resize(source,width,height,w,h);
            var blurred=Blur(small,w,h,radius);
            var output=Resize(blurred,w,h,width,height);
            for(int i=0;i<output.Length;i+=4)
            {
                if(mask[i]!=0){output[i]=original[i];output[i+1]=original[i+1];output[i+2]=original[i+2];}
                output[i+3]=original[i+3];
            }
            return output;
        }
        private static byte[] Glow(byte[] rgba,byte[] mask,int width,int height,int item)
        {
            var source=(byte[])rgba.Clone();for(int i=0;i<source.Length;i+=4)if(mask[i]!=0)source[i]=source[i+1]=source[i+2]=0;
            int w4=(width/4+3)&~3,h4=(height/4+3)&~3,w8=(width/8+3)&~3,h8=(height/8+3)&~3,w12=(width/12+3)&~3,h12=(height/12+3)&~3;
            var a=Resize(source,width,height,w4,h4);var b=Resize(source,width,height,w8,h8);var c=Resize(source,width,height,w12,h12);
            float factor=item==4?1.2f:1;Boost(a,F(factor*.15f));Boost(b,F(factor*.46f));Boost(c,F(factor*1.62f));
            c=Blur(c,w12,h12,2);b=Add(b,Resize(c,w12,h12,w8,h8));
            b=Blur(b,w8,h8,2);a=Add(a,Resize(b,w8,h8,w4,h4));
            a=Blur(a,w4,h4,2);var output=Resize(a,w4,h4,width,height);
            return Add(output,LovePlusCameraTone.AdjustExposure(rgba,width,height,item==4?50:25));
        }
        private static void Boost(byte[] source,float factor)
        {
            var table=new float[256];for(int v=128;v<256;v++)table[v]=F((v-128)/F(127f/factor));
            for(int i=0;i<source.Length;i+=4){float scale=table[(int)Luma(source,i)];for(int c=0;c<3;c++)source[i+c]=(byte)Math.Min(255,(int)F(source[i+c]*scale));}
        }
        private static byte[] Add(byte[] target,byte[] source)
        {for(int i=0;i<target.Length;i+=4){for(int c=0;c<3;c++)target[i+c]=(byte)Math.Min(255,target[i+c]+source[i+c]);target[i+3]=source[i+3];}return target;}
        private static byte[] Exposure(byte[] source,int width,int height)
        {
            var result=(byte[])source.Clone();float total=0;int samples=0;
            for(int y=0;y<height;y+=4)for(int x=0;x<width;x+=4)
            {int i=(y*width+x)*4;if(source[i+3]==0)continue;total=F(Luma(source,i)+total);samples++;}
            var average=samples==0?total:F(total/samples);
            if(average==0)return result;
            var scale=average>=96?F(96f/average):F(2f-F(96f/F(192f-average)));
            scale=F(1f-F(F(1f-scale)*.4f));scale=Math.Max(.5f,Math.Min(1.5f,scale));
            int offset=0;if(scale<1){scale=F(2f-scale);offset=(int)F(255f-F(scale*255f));}
            var table=new byte[256];for(int i=0;i<256;i++)table[i]=(byte)Math.Max(0,Math.Min(255,(int)F(offset+F(i*scale))));
            for(int i=0;i<result.Length;i+=4)if(result[i+3]!=0)for(int c=0;c<3;c++)result[i+c]=table[result[i+c]];
            return result;
        }
        private static float Luma(byte[] p,int i)=>F(F(F(p[i]*.299f)+F(p[i+1]*.587f))+F(p[i+2]*.114f));
        private static byte[] Resize(byte[] source,int width,int height,int targetWidth,int targetHeight)
        {
            var result=new byte[targetWidth*targetHeight*4];double sy=0;
            for(int y=0;y<targetHeight;y++,sy=D(sy+D((double)height/targetHeight)))
            {
                int iy=(int)sy,dy=iy>=height-2?0:1;double fy=D(sy-iy),sx=0;
                for(int x=0;x<targetWidth;x++,sx=D(sx+D((double)width/targetWidth)))
                {
                    int ix=(int)sx,dx=ix<width-2?1:0;double fx=D(sx-ix),cross=D(fx*fy);
                    int a=(iy*width+ix)*4,b=a+dx*4,c=a+dy*width*4,d=b+dy*width*4,t=(y*targetWidth+x)*4;
                    for(int k=0;k<3;k++)result[t+k]=(byte)(int)D(D(D(D((source[a+k]-source[b+k]-source[c+k]+source[d+k])*cross)+D(fx*(source[b+k]-source[a+k])))+D(fy*(source[c+k]-source[a+k])))+source[a+k]);
                    result[t+3]=255;
                }
            }
            return result;
        }
        private static readonly float[] Weights={1,.97f,.88f,.75f,.6f,.45f,.32f,.21f,.13f,.07f,.04f};
        private static byte[] Blur(byte[] source,int width,int height,int radius)
        {
            var output=new byte[source.Length];var weights=new int[(2*radius+1)*(2*radius+1)];
            for(int y=-radius;y<=radius;y++)for(int x=-radius;x<=radius;x++)
            {int value=(int)F(F((float)Math.Sqrt(x*x+y*y)*10f)/radius);weights[(y+radius)*(2*radius+1)+x+radius]=value>10?-1:value;}
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                var sums=new int[3];float total=0;
                for(int xx=Math.Max(-radius,-x);xx<=Math.Min(radius,width-x-1);xx++)
                    for(int yy=Math.Max(-radius,-y);yy<=Math.Min(radius,height-y-1);yy++)
                    {
                        int at=((y+yy)*width+x+xx)*4,index=weights[(xx+radius)*(2*radius+1)+yy+radius];
                        if(source[at+3]==0||index<0)continue;float weight=Weights[index];total=F(total+weight);
                        for(int c=0;c<3;c++)sums[c]+=(int)F(source[at+c]*weight);
                    }
                int target=(y*width+x)*4;
                for(int c=0;c<3;c++)output[target+c]=(byte)(total==0?sums[c]:(int)F(sums[c]/total));
                output[target+3]=source[target+3];
            }
            return output;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]private static float F(float v)=>BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(v));
        [MethodImpl(MethodImplOptions.NoInlining)]private static double D(double v)=>BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v));
    }
}
