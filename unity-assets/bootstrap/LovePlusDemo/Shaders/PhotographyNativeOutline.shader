Shader "LovePlus/Photography Native Outline"
{
    Properties
    {
        _NativeDepth ("Original scene depth", 2D) = "white" {}
    }
    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            BlendOp Add, Add
            Blend SrcAlpha OneMinusSrcAlpha, SrcAlpha One
            Stencil
            {
                Ref 255
                ReadMask 255
                WriteMask 255
                Comp Always
                Pass Replace
                Fail Keep
                ZFail Keep
            }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _NativeDepth;
            float4 _NativeTextureExtent; // xy = padded native texture extent
            float4 _NativeVisibleExtent; // xy = native pass viewport extent
            float _NativeBackbuffer;
            float _NativeOutlineRadius; // cmd39 width - 0.5
            float _NativeThresholdByte, _NativeOpacityByte, _NativePackedD24S8;
            struct Input { float3 position : POSITION; float2 uv : TEXCOORD0; };
            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float2 uv2 : TEXCOORD2;
            };
            Output vert(Input input)
            {
                Output output;
                // Original shipped shader.shbin program4, entry 0x1b9.
                output.position = float4(2 * (input.position.xy / _NativeVisibleExtent.xy - .5), input.position.z, 1);
#if UNITY_UV_STARTS_AT_TOP
                // The original quad is in bottom-origin clip space. Unlike
                // UnityObjectToClipPos this direct SV_POSITION does not receive
                // Unity's render-texture projection correction on Metal/D3D.
                output.position.y *= _NativeBackbuffer != 0 ? 1 : -1;
#endif
                float2 radius = _NativeOutlineRadius.xx;
                output.uv0 = (input.uv - radius) / _NativeTextureExtent.xy;
                output.uv1 = (input.uv + float2(radius.x, -radius.y)) / _NativeTextureExtent.xy;
                output.uv2 = (input.uv + float2(-radius.x, radius.y)) / _NativeTextureExtent.xy;
                return output;
            }
            float DepthHigh(float2 uv)
            {
                // Explicit point/repeat sampling. Keep the *padded surface*,
                // never clamp the read to only the visible photograph rectangle.
                float2 pixel = floor(frac(uv) * _NativeTextureExtent.xy);
                float4 sample = tex2Dlod(_NativeDepth, float4((pixel + .5) / _NativeTextureExtent.xy, 0, 0));
                if (_NativePackedD24S8 != 0) return floor(saturate(sample.g) * 255 + .5);
                float d24 = floor(saturate(sample.r) * 16777215);
                return floor(d24 / 65536);
            }
            float4 frag(Output input) : SV_Target
            {
                float g0 = DepthHigh(input.uv0), g1 = DepthHigh(input.uv1), g2 = DepthHigh(input.uv2);
                float2 positive = min(255, max(0, float2(g1, g2) - g0) * 4);
                float2 negative = min(255, max(0, g0 - float2(g1, g2)) * 4);
                float2 axes = min(255, (positive + negative) * 4);
                float combined = min(255, (axes.x + axes.y) * 2);
                float alphaByte = floor(max(0, combined - _NativeThresholdByte) * _NativeOpacityByte / 255 + .5);
                // Original alpha test Greater, reference 0; rejected fragments
                // must not replace stencil, even when their source RGB is black.
                clip(alphaByte - .5);
                return float4(0, 0, 0, alphaByte / 255);
            }
            ENDCG
        }
    }
    Fallback Off
}
