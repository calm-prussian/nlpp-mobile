using System;
namespace LovePlus.Scenario
{
    //181ee4 constructs the distance limits;22e1b0 consumes the measured input
    //axis;162414 normalizes the camera-to-target vector to the resulting distance.
    public sealed class LovePlusPhotographyDistance
    {
        public float Value { get; private set; }
        public float Minimum { get; }
        public float Maximum { get; }
        public float Step { get; } = 2f;
        public LovePlusPhotographyDistance(int girl, int pose)
        {
            if(girl<0 || girl>2 || pose<0 || pose>9)throw new ArgumentOutOfRangeException();
            Value=Maximum=Maximums[girl*10+pose];
            Minimum=pose<8?110f:85f;
        }
        public void Advance(float observedAxis, int orientation)
        {
            if(float.IsNaN(observedAxis)||float.IsInfinity(observedAxis)||orientation<0||orientation>2)
                throw new ArgumentOutOfRangeException();
            var delta=observedAxis*Step;
            if(orientation==1)delta=-delta;
            Value=Math.Max(Minimum,Math.Min(Maximum,Value+delta));
        }
        public float[] Position(float[] position,float[] target)
        {
            var dx=position[0]-target[0];var dy=position[1]-target[1];var dz=position[2]-target[2];
            var length=(float)Math.Sqrt(dx*dx+dy*dy+dz*dz);
            if(length<=0)throw new InvalidOperationException("Original camera direction is degenerate.");
            return new[]{target[0]+dx/length*Value,target[1]+dy/length*Value,target[2]+dz/length*Value};
        }
        private static readonly float[] Maximums={145,145,185,185,170,170,140,140,160,160,
            165,165,180,180,145,145,140,140,160,160,
            170,170,145,145,165,165,140,140,160,160};
    }
}
