Shader "LovePlus/LiveLabHeat"
{
    Properties
    {
        _NativeCull ("Cull", Float) = 0
        _Write ("Depth Write", Float) = 0
        _Compare ("Depth Compare", Float) = 8
        _Dst ("Destination", Float) = 1
        _Tint ("Output", Vector) = (0.0625,0,0,1)
    }
    SubShader
    {
        Pass
        {
            // Count overlapping triangles before depth and alpha rejection.
            Cull [_NativeCull] ZTest [_Compare] ZWrite [_Write] Blend One [_Dst]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert(float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
            float4 _Tint;
            float4 frag() : SV_Target { return _Tint; }
            ENDCG
        }
    }
}
