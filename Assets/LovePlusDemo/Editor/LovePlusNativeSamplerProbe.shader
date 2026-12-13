Shader "Hidden/LovePlus/NativeSamplerProbe"
{
    Properties { _MainTex ("Source", 2D) = "white" {} _Size ("Size", Vector) = (8,8,0,0) }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../../Resources/LovePlusDemo/Shaders/NativeSampler.cginc"
            sampler2D_float _MainTex;
            float4 _Size;
            float4 _State, _Probe;
            float4 _DerivativeX, _DerivativeY;
            float _UseDerivatives;
            float4 frag(v2f_img input) : SV_Target
            {
                if (_UseDerivatives != 0)
                {
                    float2 uv = (input.uv.x * _DerivativeX.xy + input.uv.y * _DerivativeY.xy) * .5;
                    return NativeSample(_MainTex, uv, float2(8,8), _State, 0);
                }
                return NativeSampleLod(_MainTex, _Probe.xy, _Size.xy, _State, _Probe.z + _Probe.w);
            }
            ENDCG
        }
    }
}
