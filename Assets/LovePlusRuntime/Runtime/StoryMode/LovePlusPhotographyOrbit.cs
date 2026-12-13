using System;
namespace LovePlus.Scenario
{
    //164488, primary calibrated matrix (89696c=0), portrait reference (89696a=1).
    //Touch is a portable producer of the calibrated matrix; it is not a simulated gyro reading.
    public sealed class LovePlusPhotographyOrbit
    {
        private readonly LovePlusPhotographyFraming framing;
        private readonly int[] limits;
        private int yawWrap, previousYawRegion;
        private float[] previousRotation={0,0,0,1};
        private float[] previousUp={0,0,0};
        public float[] Position { get; private set; }
        public float[] Target { get; private set; }
        public float[] Up { get; private set; }
        public float[] Matrix { get; private set; }
        public float[] Angles { get; private set; }
        public LovePlusPhotographyOrbit(int girl,int pose)
        {
            if(pose<0||pose>5)throw new ArgumentOutOfRangeException(nameof(pose));
            framing=LovePlusPhotographyFraming.For(girl,pose);
            limits=Limits[girl*6+pose];
        }
        public void Advance(float pitchDegrees,float yawDegrees,float distance)
        {
            if(float.IsNaN(pitchDegrees)||float.IsNaN(yawDegrees)||Math.Abs(pitchDegrees)>55||Math.Abs(yawDegrees)>150)
                throw new ArgumentOutOfRangeException("Portable calibrated input exceeds its supported range.");
            var input=Multiply(RotationY(yawDegrees*0.017453292f),RotationX(pitchDegrees*0.017453292f));
            var yaw=Atan2(input[2],input[8]);
            var unyaw=Multiply(RotationY(-yaw),input);
            var pitch=-Atan2(unyaw[5],unyaw[8]);
            var unpitch=Multiply(RotationX(-pitch),unyaw);
            var roll=Atan2(unpitch[3],unpitch[0]);
            Angles=new[]{pitch,yaw,roll};
            pitch=Math.Max(-limits[0]*0.017453292f,Math.Min(limits[1]*0.017453292f,pitch));
            var lower=-limits[3]*0.017453292f;var upper=limits[2]*0.017453292f;
            var region=yaw>upper?1:yaw<lower?2:0;
            if(yawWrap==0){if(previousYawRegion==1&&region==2)yawWrap=1;else if(previousYawRegion==2&&region==1)yawWrap=-1;}
            else if(yawWrap==-1&&previousYawRegion==1&&region==2 || yawWrap==1&&previousYawRegion==2&&region==1)yawWrap=0;
            previousYawRegion=region;
            yaw=yawWrap==1?upper:yawWrap==-1?lower:Math.Max(lower,Math.Min(upper,yaw));
            var current=Multiply(Multiply(RotationY(yaw),RotationX(pitch)),RotationZ(roll));
            var fixedYaw=RotationY(-framing.Yaw*2f*0.0000479369f);
            var currentWithYaw=Multiply(fixedYaw,current);
            Up=new float[3];for(var i=0;i<3;i++)Up[i]=previousUp[i]+(currentWithYaw[i*3+1]-previousUp[i])*.75f;
            previousUp=(float[])Up.Clone();
            previousRotation=Slerp(Matrix==null?previousRotation:Quaternion(Matrix),Quaternion(current));
            Matrix=FromQuaternion(previousRotation);
            var final=Multiply(fixedYaw,Matrix);
            Position=new float[3];Target=new float[3];
            for(var i=0;i<3;i++)
            {
                var offset=final[i*3+2]*distance;
                Position[i]=framing.Target[i]+offset;Target[i]=framing.Target[i]-offset;
            }
        }
        private static float[] RotationX(float angle){var s=LovePlusLoverBiorhythm.SinRadians(angle);var c=LovePlusLoverBiorhythm.CosRadians(angle);return new[]{1f,0,0,0,c,-s,0,s,c};}
        private static float[] RotationY(float angle){var s=LovePlusLoverBiorhythm.SinRadians(angle);var c=LovePlusLoverBiorhythm.CosRadians(angle);return new[]{c,0,s,0,1f,0,-s,0,c};}
        private static float[] RotationZ(float angle){var s=LovePlusLoverBiorhythm.SinRadians(angle);var c=LovePlusLoverBiorhythm.CosRadians(angle);return new[]{c,-s,0,s,c,0,0,0,1f};}
        private static float[] Multiply(float[] a,float[] b)
        {
            var r=new float[9];for(var y=0;y<3;y++)for(var x=0;x<3;x++)r[y*3+x]=(a[y*3]*b[x]+a[y*3+1]*b[x+3])+a[y*3+2]*b[x+6];return r;
        }
        private static float Atan2(float y,float x)
        {
            if(x==0&&y==0)return 0;
            var ax=Math.Abs(x);var ay=Math.Abs(y);var ratio=Math.Min(ax,ay)/Math.Max(ax,ay);
            var t=ratio*32f;var i=(int)t;var v=AtanTable[i*2]+(t-i)*AtanTable[i*2+1];
            if(ay>ax)v=64f-v;if(x<0)v=128f-v;if(y<0)v=-v;
            return v*0.024543693f;
        }
        private static float[] Quaternion(float[] m)
        {
            var trace=m[0]+m[4]+m[8];var q=new float[4];
            if(trace>0)
            {
                var s=(float)Math.Sqrt(trace+1f);q[3]=s*.5f;s=.5f/s;
                q[0]=(m[7]-m[5])*s;q[1]=(m[2]-m[6])*s;q[2]=(m[3]-m[1])*s;
            }
            else
            {
                var i=m[0]>m[4]?(m[0]>m[8]?0:2):(m[4]>m[8]?1:2);var j=(i+1)%3;var k=(j+1)%3;
                var s=(float)Math.Sqrt((m[i*3+i]-(m[j*3+j]+m[k*3+k]))+1f);q[i]=s*.5f;s=.5f/s;
                q[j]=(m[i*3+j]+m[j*3+i])*s;q[k]=(m[i*3+k]+m[k*3+i])*s;q[3]=(m[k*3+j]-m[j*3+k])*s;
            }
            return q;
        }
        private static float[] Slerp(float[] a,float[] b)
        {
            var dot=((a[0]*b[0]+a[1]*b[1])+a[2]*b[2])+a[3]*b[3];var sign=dot<0?-1f:1f;dot*=sign;
            var aw=.25f;var bw=.75f*sign;
            if(dot<0.999990046f){var angle=(float)Math.Acos(dot);var sine=(float)Math.Sin(angle);aw=(float)Math.Sin(.25f*angle)/sine;bw=(float)Math.Sin(.75f*angle)/sine*sign;}
            var r=new float[4];for(var i=0;i<4;i++)r[i]=aw*a[i]+bw*b[i];return r;
        }
        private static float[] FromQuaternion(float[] q)
        {
            var x=q[0];var y=q[1];var z=q[2];var w=q[3];
            var scale=2f/(((x*x+y*y)+z*z)+w*w);var ys=y*scale;var zs=z*scale;var xx=x*x*scale;var wx=w*x*scale;
            return new[]{1f-(y*ys+z*zs),x*ys-w*zs,x*zs+w*ys,
                x*ys+w*zs,1f-(xx+z*zs),y*zs-wx,
                x*zs-w*ys,y*zs+wx,1f-(xx+y*ys)};
        }
        private static readonly int[][] Limits={new[]{20,34,120,90},new[]{20,34,30,180},new[]{20,34,120,120},new[]{20,34,210,30},new[]{20,34,180,120},new[]{20,34,90,210},new[]{20,33,120,120},new[]{20,33,30,210},new[]{20,33,120,60},new[]{20,33,45,120},new[]{20,33,90,90},new[]{20,33,120,120},new[]{20,34,120,90},new[]{20,34,30,180},new[]{20,34,150,30},new[]{20,34,120,90},new[]{20,34,150,120},new[]{20,34,210,30}};
        private static readonly float[] AtanTable=new float[]{0f,1.27282536f,1.27282536f,1.27034581f,2.54317117f,1.26541555f,3.8085866f,1.25809157f,5.06667852f,1.24845707f,6.31513548f,1.23661947f,7.55175495f,1.22270715f,8.77446175f,1.20686662f,9.98132896f,1.18925822f,11.1705866f,1.17005289f,12.3406401f,1.14942801f,13.4900675f,1.12756443f,14.6176319f,1.10464227f,15.7222748f,1.08083868f,16.8031139f,1.05632508f,17.8594379f,1.0312649f,18.8907032f,1.00581205f,19.8965149f,0.980109632f,20.8766251f,0.954289079f,21.8309135f,0.928469777f,22.7593842f,0.902758956f,23.6621418f,0.877251565f,24.5393944f,0.852030873f,25.3914242f,0.827168882f,26.2185936f,0.802726984f,27.0213203f,0.778756559f,27.8000774f,0.755300105f,28.555378f,0.732391477f,29.2877693f,0.710057378f,29.9978256f,0.688317478f,30.6861439f,0.667185664f,31.3533287f,0.64667052f,32f,0.626776159f};
    }
}
