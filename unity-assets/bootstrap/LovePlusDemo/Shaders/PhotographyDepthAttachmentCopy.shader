Shader "LovePlus/Photography Depth Attachment Copy"
{
    // No ShaderLab texture default: the live command buffer binds the depth
    // subresource at execution time. A material default overrides that binding.
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always Blend Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_NativeDepthAttachment);
            float4 frag(v2f_img input) : SV_Target
            {
                float value = SAMPLE_DEPTH_TEXTURE(_NativeDepthAttachment, input.uv);
#if defined(UNITY_REVERSED_Z)
                value = 1 - value;
#endif
                return float4(value, 0, 0, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
