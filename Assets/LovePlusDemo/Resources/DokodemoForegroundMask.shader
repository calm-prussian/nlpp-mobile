Shader "LovePlusDemo/Shaders/DokodemoForegroundMask"
{
    Properties
    {
        _MainTex ("Photo Texture", 2D) = "white" {}
        _MaskTex ("Foreground Occlusion Mask", 2D) = "black" {}
        _FadeColor ("Background Fade Color", Color) = (0, 0, 0, 1)
        _FadeAmount ("Background Fade Amount", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "IgnoreProjector"="True" "RenderType"="TransparentCutout" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        // Clear character stencil on foreground-occluded pixels so photography
        // skin/bokeh filters do not treat foreground trees/tables as heroine skin.
        Stencil
        {
            Ref 0
            Comp Always
            Pass Replace
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _MaskTex;
            fixed4 _FadeColor;
            float _FadeAmount;

            struct appdata_t
            {
                float4 vertex : POSITION;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float4 maskSample = tex2D(_MaskTex, i.uv);
                float maskAlpha = max(maskSample.r, maskSample.a);
                clip(maskAlpha - 0.02);

                fixed4 photo = tex2D(_MainTex, i.uv);
                fixed3 rgb = lerp(photo.rgb, _FadeColor.rgb, saturate(_FadeAmount));
                return fixed4(rgb, saturate(maskAlpha));
            }
            ENDCG
        }
    }
}
