Shader "LovePlus/Background Blur"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        [HideInInspector] _BlurAxis ("Blur Axis", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _BlurAxis;

            half4 SampleBackground(float2 uv)
            {
                float2 edge = abs(_MainTex_TexelSize.xy) * .5;
                return tex2D(_MainTex, clamp(uv, edge, 1 - edge));
            }

            half4 frag(v2f_img input) : SV_Target
            {
                // Bilinear pairs implement a nine-tap Gaussian with five samples.
                return SampleBackground(input.uv) * .227027
                    + (SampleBackground(input.uv - _BlurAxis.xy * 1.384615)
                        + SampleBackground(input.uv + _BlurAxis.xy * 1.384615)) * .316216
                    + (SampleBackground(input.uv - _BlurAxis.xy * 3.230769)
                        + SampleBackground(input.uv + _BlurAxis.xy * 3.230769)) * .070270;
            }
            ENDCG
        }
    }
}
