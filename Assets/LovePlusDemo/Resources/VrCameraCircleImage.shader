Shader "LovePlusDemo/Shaders/VrCameraCircleImage"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _BorderColor ("Border Color", Color) = (1, 1, 1, 0.92)
        _BorderWidth ("Border Width", Range(0, 0.25)) = 0.055
        _UvScaleOffset ("Aspect Crop (sx, sy, ox, oy)", Vector) = (1, 1, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _BorderColor;
            float _BorderWidth;
            float4 _UvScaleOffset;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 centered = i.texcoord * 2.0 - 1.0;
                float dist = length(centered);
                float aa = max(fwidth(dist) * 1.15, 0.008);

                float outerAlpha = 1.0 - smoothstep(1.0 - aa, 1.0 + aa, dist);
                if (outerAlpha <= 0.001)
                    return fixed4(0, 0, 0, 0);

                float innerRadius = max(0.0, 1.0 - _BorderWidth * 2.0);
                float borderMix = smoothstep(innerRadius - aa, innerRadius + aa, dist);

                float2 croppedUv = i.texcoord * _UvScaleOffset.xy + _UvScaleOffset.zw;
                fixed4 texCol = tex2D(_MainTex, croppedUv) * i.color;

                fixed4 col = lerp(texCol, _BorderColor, borderMix * _BorderColor.a);
                col.a = lerp(texCol.a, max(texCol.a, _BorderColor.a), borderMix) * outerAlpha;
                return col;
            }
            ENDCG
        }
    }
}
