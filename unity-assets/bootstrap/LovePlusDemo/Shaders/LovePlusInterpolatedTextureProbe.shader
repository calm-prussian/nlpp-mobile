Shader "Hidden/LovePlus/InterpolatedTextureProbe"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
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
            #include "Assets/Resources/LovePlusDemo/Shaders/NativeSampler.cginc"
            sampler2D_float _MainTex;
            float4 _Size, _State;
            float _Bias, _Output;
            struct Input { float4 clip : TEXCOORD0; float2 uv : TEXCOORD1; };
            struct Output { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(Input input)
            {
                Output output;
                output.position = input.clip;
                // Same isolated coverage as the captured interpolation probe.
                // Depth, blending, and earlier draws are explicitly not tested.
                output.position.z = .5 * input.clip.w;
                #if UNITY_UV_STARTS_AT_TOP
                output.position.y = -output.position.y;
                #endif
                output.uv = input.uv;
                return output;
            }
            float4 frag(Output input) : SV_Target
            {
                if (_Output < .5)
                {
                    float2 footprint = max(abs(ddx(input.uv) * _Size.xy), abs(ddy(input.uv) * _Size.xy));
                    return float4(input.uv, log2(max(max(footprint.x, footprint.y), 1e-10)), 1);
                }
                return NativeSample(_MainTex, input.uv, _Size.xy, _State, _Bias);
            }
            ENDCG
        }
    }
}
