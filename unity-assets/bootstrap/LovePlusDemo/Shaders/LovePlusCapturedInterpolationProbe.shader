Shader "Hidden/LovePlus Captured Interpolation Probe"
{
    Properties { _Output ("Output", Float) = 0 }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Assets/Resources/LovePlusDemo/Shaders/NativeLighting.cginc"
            float _Output;
            struct Input
            {
                float4 clip : TEXCOORD0;
                float4 uv01 : TEXCOORD1;
                float2 uv2 : TEXCOORD2;
                float4 quaternion : TEXCOORD3;
                float3 view : TEXCOORD4;
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float4 uv01 : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float4 quaternion : TEXCOORD2;
                float3 view : TEXCOORD3;
            };
            Output vert(Input input)
            {
                Output output;
                output.position = input.clip;
                // Preserve captured X/Y/W. Depth/occlusion is explicitly NOT
                // under test; place the triangle inside every backend clip range.
                output.position.z = .5 * input.clip.w;
                // ReadPixels uses bottom-left coordinates on both backends.
                #if UNITY_UV_STARTS_AT_TOP
                output.position.y = -output.position.y;
                #endif
                output.uv01 = input.uv01;
                output.uv2 = input.uv2;
                output.quaternion = input.quaternion;
                output.view = input.view;
                return output;
            }
            float4 frag(Output input) : SV_Target
            {
                if (_Output < .5) return float4(input.uv01.xy, 0, 1);
                if (_Output < 1.5) return float4(input.uv01.zw, 0, 1);
                if (_Output < 2.5) return float4(input.uv2, 0, 1);
                if (_Output < 3.5) return float4(NativeInterpolatedNormal(input.quaternion), 1);
                return float4(input.view, 1);
            }
            ENDCG
        }
    }
}
