using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original1ce458 camera-center ray against the animated regions
    /// created by1ce3d0. All coordinates are original native model units.</summary>
    public static class LovePlusPhotographyAim
    {
        public static bool[] Observe(float[] cameraPosition, float[] cameraTarget, float[][] boneMatrices)
        {
            if(cameraPosition==null||cameraPosition.Length!=3||cameraTarget==null||cameraTarget.Length!=3||boneMatrices==null||boneMatrices.Length!=3)
                throw new ArgumentException("Photography requires camera position/target and bones33,20,12 in original space.");
            var direction=new float[3];
            for(var i=0;i<3;i++)direction[i]=F(cameraTarget[i]-cameraPosition[i]);
            var length=(float)Math.Sqrt(Dot(direction,direction));
            var reciprocal=F(1f/length);
            for(var i=0;i<3;i++)direction[i]=F(direction[i]*reciprocal);
            var result=new bool[3];
            for(var i=0;i<3;i++)
            {
                var matrix=boneMatrices[i];
                if(matrix==null||matrix.Length!=16)throw new ArgumentException("Native bone-world matrix must contain16 floats.");
                var offset=i==0?10f:0f;
                var relative=new float[3];
                for(var axis=0;axis<3;axis++)
                {
                    var center=F(F(matrix[axis*4+1]*offset)+matrix[axis*4+3]);
                    relative[axis]=F(cameraPosition[axis]-center);
                }
                var along=-Dot(relative,direction);
                var discriminant=F(F(F(along*along)-Dot(relative,relative))+100f);
                result[i]=discriminant>=0&&F(along+(float)Math.Sqrt(discriminant))>=0;
            }
            return result;
        }
        private static float Dot(float[] a,float[] b)=>F(F(F(a[0]*b[0])+F(a[1]*b[1]))+F(a[2]*b[2]));
        [MethodImpl(MethodImplOptions.NoInlining)]private static float F(float value)=>BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
