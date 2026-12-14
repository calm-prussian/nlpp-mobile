Shader "LovePlus/LiveLabDisplay"
{
    Properties { _Heat ("Heat", Float) = 0
         [PerRendererData] _MainTex ("Portrait", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode] Blend Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Heat;
            fixed4 frag(v2f_img i) : SV_Target
            {
                // The character passes use alpha for material data, not UI opacity.
                float3 rgb = tex2D(_MainTex, i.uv).rgb;
                if (_Heat > .5)
                {
                    float layers = round(rgb.r * 16);
                    rgb = layers < 1 ? float3(.06,.1,.17) :
                          layers < 2 ? float3(.08,.38,.95) :
                          layers < 4 ? float3(.08,.8,.65) :
                          layers < 8 ? float3(1,.75,.12) : float3(1,.14,.18);
                }
                return fixed4(rgb, 1);
            }
            ENDCG
        }
    }
}
