Shader "Hidden/LovePlus Native Fragment Probe"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _NativeLighting ("Native lighting", Float) = 0
        _NativeLightingLut ("Native LUT", 2D) = "black" {}
        _NativeConstant0 ("Constant zero", Color) = (1,1,1,1)
        _NativeTevCount ("Stage count", Float) = 0
        _NativeTex0 ("Unit zero", 2D) = "white" {}
        _NativeTex1 ("Unit one", 2D) = "white" {}
        _NativeTex2 ("Unit two", 2D) = "white" {}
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
            #include "../../Resources/LovePlusDemo/Shaders/NativeTev.cginc"
            sampler2D_float _MainTex;
            float4 _ProbeNormal, _ProbeView;
            float4 _ProbeUv;
            float _ProbeOutput;
            float4 frag(v2f_img input) : SV_Target
            {
                if (_ProbeOutput == 3)
                    return float4(NativeManmUv(_ProbeUv.xy, (int)_ProbeUv.z), 0, 1);
                float4 primary = 0, secondary = 0;
                NativeViewLighting(_ProbeNormal.xyz, _ProbeView.xyz, primary, secondary);
                if (_ProbeOutput == 1) return primary;
                if (_ProbeOutput == 2) return secondary;
                return EvaluateNativeTev(input.uv, tex2D(_MainTex, input.uv), 1, primary, secondary);
            }
            ENDCG
        }
    }
}
