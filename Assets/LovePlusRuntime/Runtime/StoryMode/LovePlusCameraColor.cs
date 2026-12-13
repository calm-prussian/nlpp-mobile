using System;
using System.Runtime.CompilerServices;
namespace LovePlus.Scenario
{
    //Original item6..13 pipelines:1d70c8 RGB gains,1db09c HSV contrast,
    //1dbc54 radius1, and1dc19c radial vignette. Public bytes are RGBA.
    public static class LovePlusCameraColor
    {
        public static byte[] Apply(byte[] rgba,int width,int height,int item)
        {
            if(rgba==null||width<1||height<1||rgba.Length!=checked(width*height*4))throw new ArgumentException("Invalid RGBA frame.");
            if(item<6||item>13)throw new ArgumentOutOfRangeException(nameof(item));
            var result=(byte[])rgba.Clone();
            if(item<10)
            {
                var gains=ToyGains[item-6];Gain(result,gains);
                result=Soft(result,width,height);
                Hsv(result,1.4f,item%2==0?1.5f:.7f,1.1f);
                Vignette(result,width,height);
            }
            else
            {
                Hsv(result,1.4f,.7f,.9f);
                if(item>10)Gain(result,InstantGains[item-11]);
            }
            return result;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
        private static readonly float[][] ToyGains={new[]{.95f,1.08f,.95f},new[]{.79f,.97f,.79f},new[]{1.08f,1.08f,.95f},new[]{.97f,.97f,.79f}};
        private static readonly float[][] InstantGains={new[]{1.08f,1.08f,.95f},new[]{.95f,.95f,1.08f},new[]{1.08f,.95f,.95f}};
        private static void Gain(byte[] p,float[] gains)
        {for(var i=0;i<p.Length;i+=4)for(var c=0;c<3;c++)p[i+c]=(byte)Math.Min(255,(int)F(p[i+c]*gains[c]));}
        private static int Clamp(int value)=>Math.Max(0,Math.Min(255,value));
        private static void Hsv(byte[] p,float contrast,float saturation,float valueScale)
        {
            var map=new int[256];for(var i=0;i<256;i++)map[i]=Clamp((int)F(128f-F((128-i)*contrast)));
            for(var i=0;i<p.Length;i+=4)
            {
                var r=map[p[i]];var g=map[p[i+1]];var b=map[p[i+2]];
                var max=Math.Max(r,Math.Max(g,b));var min=Math.Min(r,Math.Min(g,b));var hue=0;
                if(max!=min)
                {
                    if(max==r){hue=(int)F((float)((g-b)*60)/(max-min));if(hue<0)hue+=360;}
                    else if(max==g)hue=(int)F(F((float)((b-r)*60)/(max-min))+120f);
                    else hue=(int)F(F((float)((r-g)*60)/(max-min))+240f);
                }
                var sat=Math.Min(1f,F((max==0?0f:F((float)(max-min)/max))*saturation));
                var value=Math.Min(255,(int)F(max*valueScale));
                var h=F(hue*.016666668f);var sector=(int)h;
                var a=(int)F(F(1f-sat)*value);
                var falling=(int)F(F(1f-F(sat*F(h-sector)))*value);
                var rising=(int)F(F(1f-F(sat*F(F(1f-h)+sector)))*value);
                switch(sector)
                {
                    case 0:r=value;g=rising;b=a;break;
                    case 1:r=falling;g=value;b=a;break;
                    case 2:r=a;g=value;b=rising;break;
                    case 3:r=a;g=falling;b=value;break;
                    case 4:r=rising;g=a;b=value;break;
                    case 5:r=value;g=a;b=falling;break;
                }
                p[i]=(byte)r;p[i+1]=(byte)g;p[i+2]=(byte)b;
            }
        }
        private static byte[] Soft(byte[] source,int width,int height)
        {
            var target=(byte[])source.Clone();
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)for(var c=0;c<3;c++)
            {
                var sum=0;var n=0;
                for(var yy=Math.Max(0,y-1);yy<=Math.Min(height-1,y+1);yy++)
                    for(var xx=Math.Max(0,x-1);xx<=Math.Min(width-1,x+1);xx++){sum+=source[(yy*width+xx)*4+c];n++;}
                var i=(y*width+x)*4+c;target[i]=(byte)((source[i]*n+sum)/(n*2));
            }
            return target;
        }
        private static void Vignette(byte[] p,int width,int height)
        {
            var cx=(float)(width/2);var cy=(float)(height/2);var radius=(float)Math.Sqrt(F(F(cx*cx)+F(cy*cy)));
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)
            {
                var dx=cx-x;var dy=cy-y;
                var distance=(float)Math.Sqrt(F(F(dx*dx)+F(dy*dy)));
                var ratio=F(F(1f-F(distance/radius))+.7f);
                // ARM compares the positive float bit pattern, including default NaN.
                if(float.IsNaN(ratio)||ratio>=1f)ratio=1f;
                var weight=F(F(F(F(ratio-.7f)*3.3333333f)*.8f)+.2f);
                for(var c=0;c<3;c++){var i=(y*width+x)*4+c;p[i]=(byte)(int)F(p[i]*weight);}
            }
        }
    }
}
