using System;
namespace LovePlus.Scenario
{
    //181ee4/1843f0 original data, observed by executing both original functions.
    public sealed class LovePlusPhotographyFraming
    {
        public float[] Target { get; }
        public float[] BackgroundOffset { get; }
        public float ActorYawRadians { get; private set; }
        public float Distance { get; }
        public int Yaw { get; }
        public float FollowRate { get; }
        private LovePlusPhotographyFraming(float[] row)
        {
            Target=new[]{row[0],row[1],row[2]}; BackgroundOffset=new[]{row[3],row[4],row[5]};
            Distance=row[6]; Yaw=(int)row[7]; FollowRate=row[8];
        }
        public static LovePlusPhotographyFraming For(int girl,int pose)
        {
            if(girl<0||girl>2||pose<0||pose>7)throw new ArgumentOutOfRangeException();
            var value=new LovePlusPhotographyFraming(Rows[girl*8+pose]);
            value.ActorYawRadians=ActorYaws[girl*4+pose/2];return value;
        }
        //162414 with actual neutral stick input: modify the base camera by the
        //native per-frame follow, then apply the original fixed orbit distance.
        public void Advance(float[] basePosition,float[] baseTarget,out float[] position,out float[] target)
        {
            for(var i=0;i<3;i++)
            {
                var delta=(Target[i]-baseTarget[i])*FollowRate;
                baseTarget[i]+=delta; basePosition[i]+=delta;
            }
            target=(float[])baseTarget.Clone();position=new float[3];
            var dx=basePosition[0]-target[0];var dy=basePosition[1]-target[1];var dz=basePosition[2]-target[2];
            var length=(float)Math.Sqrt(dx*dx+dy*dy+dz*dz);
            for(var i=0;i<3;i++)position[i]=target[i]+(basePosition[i]-target[i])/length*Distance;
        }
        private static readonly float[] ActorYaws={3.14159274f,-1.57079637f,.785398185f,3.14159274f,
            -1.57079637f,.785398185f,1.57079637f,-1.57079637f,
            3.14159274f,-1.57079637f,-.785398185f,3.14159274f};
        private static readonly float[][] Rows={
            new float[]{0f,140f,0f,-15f,-1.5f,-98f,145f,32768f,0.100000001f},
            new float[]{0f,140f,0f,-15f,-1.5f,-98f,145f,16384f,0.100000001f},
            new float[]{0f,140f,0f,-40f,-1.5f,30f,185f,16384f,0.100000001f},
            new float[]{0f,140f,0f,-40f,-1.5f,30f,185f,32768f,0.100000001f},
            new float[]{0f,140f,0f,70f,-1.5f,30f,170f,-8192f,0.100000001f},
            new float[]{0f,140f,0f,70f,-1.5f,30f,170f,-24576f,0.100000001f},
            new float[]{5f,110f,15f,-50f,-1.5f,-98f,140f,32768f,0.100000001f},
            new float[]{5f,110f,15f,-50f,-1.5f,-98f,140f,16384f,0.100000001f},
            new float[]{0f,130f,0f,25f,-1.5f,-30f,165f,16384f,0.100000001f},
            new float[]{0f,130f,0f,25f,-1.5f,-30f,165f,0f,0.100000001f},
            new float[]{0f,130f,0f,100f,-1.5f,0f,180f,-8192f,0.100000001f},
            new float[]{0f,130f,0f,100f,-1.5f,0f,180f,-24576f,0.100000001f},
            new float[]{0f,130f,0f,80f,-1.5f,-50f,145f,-8192f,0.100000001f},
            new float[]{0f,130f,0f,80f,-1.5f,-50f,145f,-16384f,0.100000001f},
            new float[]{15f,100f,-5f,-35f,-16.5f,-25f,140f,16384f,0.100000001f},
            new float[]{15f,100f,-5f,-35f,-16.5f,-25f,140f,0f,0.100000001f},
            new float[]{0f,140f,0f,0f,-1.5f,-17f,170f,32768f,0.100000001f},
            new float[]{0f,140f,0f,0f,-1.5f,-17f,170f,16384f,0.100000001f},
            new float[]{0f,140f,0f,-40f,-1.5f,40f,145f,16384f,0.100000001f},
            new float[]{0f,140f,0f,-40f,-1.5f,40f,145f,8192f,0.100000001f},
            new float[]{0f,140f,0f,45f,-1.5f,60f,165f,8192f,0.100000001f},
            new float[]{0f,140f,0f,45f,-1.5f,60f,165f,24576f,0.100000001f},
            new float[]{5f,110f,15f,-50f,-11.5f,-28f,140f,32768f,0.100000001f},
            new float[]{5f,110f,15f,-50f,-11.5f,-28f,140f,16384f,0.100000001f},
        };
    }
}
