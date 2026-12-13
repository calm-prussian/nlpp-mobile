using System;
using System.Runtime.CompilerServices;
namespace LovePlus.Scenario
{
    //1866d8 body-region controller. Date+32a is the loaded replay-record
    //count, distinct from the pending-record byte at+32c.
    public sealed class LovePlusPhotographyBody
    {
        public float Timer { get; private set; }
        public LovePlusPhotographyBody(float observedTimer = 0) { Timer=observedTimer; }
        public LovePlusPhotographySpeechPlan.Motion? Advance(LovePlusPhotographyIdle.State state,
            int pose, byte loadedRecordsLowByte, float seconds, float yaw, LovePlusPhotographyObservation observed)
        {
            if(pose>=6&&pose<=9)return null;
            LovePlusPhotographySpeechPlan.Motion? result=null;
            if(state.BodyState==0)state.BodyState=10;
            else if(state.BodyState==10)state.BodyState=19;
            else if(state.BodyState==20)
            {state.BodyTurn=0;state.BodyState=29;result=new LovePlusPhotographySpeechPlan.Motion(0,1000,0);}
            else if(state.BodyState==19)
            {
                var direction=new[]{LovePlusLoverBiorhythm.SinRadians(yaw),0f,LovePlusLoverBiorhythm.CosRadians(yaw)};
                var length=(float)Math.Sqrt(Dot(direction,direction));
                for(var i=0;i<3;i++)direction[i]=F(direction[i]/length);
                var facing=Dot(direction,observed.CameraDirection)>=LovePlusLoverBiorhythm.CosRadians(.6981317f);
                var right=Dot(observed.CameraDirection,observed.RightTarget)>=Dot(observed.CameraDirection,observed.LeftTarget);
                if(Math.Abs(Timer)<=(Math.Abs(Timer)+1f)*1.1920929e-7f && loadedRecordsLowByte==0 && (state.HeadState==89||state.HeadState==91))
                {
                    if(state.BodyTurn==0&&!facing)
                    {state.BodyTurn=right?14:13;Timer=.8f;result=new LovePlusPhotographySpeechPlan.Motion(state.BodyTurn,750,0);}
                    else if((state.BodyTurn==13||state.BodyTurn==14)&&facing)
                    {state.BodyTurn=0;Timer=.8f;result=new LovePlusPhotographySpeechPlan.Motion(0,750,0);}
                }
                if(Timer>0)Timer=Math.Max(0,F(Timer-seconds));
            }
            return result;
        }
        private static float Dot(float[]a,float[]b)=>F(F(F(a[0]*b[0])+F(a[1]*b[1]))+F(a[2]*b[2]));
        [MethodImpl(MethodImplOptions.NoInlining)]private static float F(float v)=>BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(v));
    }
}
