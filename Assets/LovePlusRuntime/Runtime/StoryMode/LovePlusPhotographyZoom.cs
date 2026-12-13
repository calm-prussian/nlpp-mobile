using System;
namespace LovePlus.Scenario
{
    //22e1b0 optical scale and16fd68 actual zoom-change notice. Global+3e is a
    //derived per-frame observation, not an independently selectable auto mode.
    public sealed class LovePlusPhotographyZoom
    {
        private readonly int grade,noticeReduction;
        private float previous=1;
        public float Scale { get; private set; }=1;
        public bool Changed { get; private set; }
        public int DetectionLevel { get; private set; }
        public float ChangeSeconds { get; private set; }
        public float Magnification { get; private set; }=1;
        public int NoticeTransition { get; private set; }
        public float Minimum=>Minimums[grade];
        public LovePlusPhotographyZoom(int nativeLensGrade,int nativeNoticeReduction)
        {grade=Math.Max(0,Math.Min(4,nativeLensGrade));noticeReduction=nativeNoticeReduction;}
        public void Advance(float axis,int orientation,float seconds)
        {
            if(float.IsNaN(axis)||float.IsInfinity(axis)||float.IsNaN(seconds)||float.IsInfinity(seconds)||seconds<0||orientation<0||orientation>2)
                throw new ArgumentOutOfRangeException();
            if(orientation==1)axis=-axis;
            Scale=Math.Max(Minimum,Math.Min(1,Scale+.01f*axis));
            var next=Math.Abs(Scale-previous)>(Math.Abs(Scale)+Math.Abs(previous)+1f)*1.1920929e-7f;
            NoticeTransition=next==Changed?0:next?1:-1;Changed=next;previous=Scale;
            if(Changed)
            {
                if(DetectionLevel<4&&ChangeSeconds>=Thresholds[DetectionLevel])DetectionLevel++;
                ChangeSeconds=Math.Min(3.5f,ChangeSeconds+seconds);
            }
            else
            {
                if(DetectionLevel>0&&ChangeSeconds<Thresholds[DetectionLevel-1])DetectionLevel--;
                ChangeSeconds=Math.Max(0,ChangeSeconds-seconds);
            }
            if(noticeReduction>=1&&noticeReduction<=4)DetectionLevel=Math.Min(DetectionLevel,4-noticeReduction);
            Magnification=grade==0?1:((1-Minimum)-(Scale-Minimum))/(1-Minimum)*(Magnifications[grade]-1)+1;
        }
        private static readonly float[] Minimums={1,.88f,.82f,.7f,.4f};
        private static readonly int[] Magnifications={1,2,3,5,10};
        private static readonly float[] Thresholds={.5f,1,2,3};
    }
}
