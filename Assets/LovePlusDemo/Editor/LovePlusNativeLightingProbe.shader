Shader "Hidden/LovePlus Native Lighting Probe"
{
    Properties
    {
        _NativeLighting ("Native", Float) = 0
        _NativeLightingLut ("Native LUT", 2D) = "black" {}
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "../../Resources/LovePlusDemo/Shaders/NativeLighting.cginc"
            float4 _ProbeNormal, _ProbeView;
            float _ProbeSecondary;
            float _ProbeLookup;
            float4 frag(v2f_img input) : SV_Target
            {
                if (_ProbeLookup != 0)
                    return NativeLightingLookup(3, _ProbeNormal.xyz, _ProbeView.xyz, float3(1,0,0)).xxxx;
                float4 primary = 0, secondary = 0;
                NativeViewLighting(_ProbeNormal.xyz, _ProbeView.xyz, primary, secondary);
                return _ProbeSecondary != 0 ? secondary : primary;
            }
            ENDCG
        }
    }
}
