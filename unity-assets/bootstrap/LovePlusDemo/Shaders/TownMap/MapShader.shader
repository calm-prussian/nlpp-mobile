Shader "LovePlus/TownMap"
{
    Properties
    {
        [MainTexture] _MainTex ("Original map texture", 2D) = "white" {}
        [MainColor] _Color ("Atmosphere Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _LightMap ("Original night lightmap", 2D) = "black" {}
        [HideInInspector] _LightMapWeights ("Original COMB lightmap weights", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _LightMap;
            float4 _MainTex_ST;
            fixed4 _Color;
            float4 _LightMapWeights;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; float2 rawUv : TEXCOORD1; };
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.rawUv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv) * _Color;
                fixed4 lm = tex2D(_LightMap, i.rawUv);
                fixed3 streetGlow = lm.rrr * fixed3(1.00, 0.90, 0.68) * _LightMapWeights.x;
                fixed3 windowGlow = lm.ggg * fixed3(1.00, 0.84, 0.54) * _LightMapWeights.y;
                col.rgb = saturate(col.rgb + streetGlow + windowGlow);
                return col;
            }
            ENDCG
        }
    }
}
