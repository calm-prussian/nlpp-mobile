Shader "LovePlus/SD Face Composite"
{
    Properties
    {
        _BaseTex ("Skin Base", 2D) = "white" {}
        _DetailTex ("Face Detail", 2D) = "transparent" {}
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off
        ZWrite On

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _BaseTex;
            sampler2D _DetailTex;

            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                fixed4 skin = tex2D(_BaseTex, input.uv);
                fixed4 detail = tex2D(_DetailTex, input.uv);
                fixed3 rgb = lerp(skin.rgb, detail.rgb, detail.a);
                return fixed4(rgb, 1.0);
            }
            ENDCG
        }
    }
    Fallback "Unlit/Texture"
}
