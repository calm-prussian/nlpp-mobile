Shader "Hidden/LovePlus Native Vertex Lighting Probe"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "../../Resources/LovePlusDemo/Shaders/NativeLighting.cginc"
            struct Input { float4 vertex : POSITION; float3 normal : NORMAL; float3 firstNormal : TEXCOORD0; };
            struct Varying { float4 vertex : SV_POSITION; float4 quaternion : TEXCOORD0; };
            Varying vert(Input input)
            {
                Varying output;
                output.vertex = input.vertex;
                output.quaternion = NativeAlignVertexQuaternion(NativeVertexQuaternion(input.normal),
                    NativeVertexQuaternion(input.firstNormal));
                return output;
            }
            float4 frag(Varying input) : SV_Target { return float4(NativeInterpolatedNormal(input.quaternion), 1); }
            ENDCG
        }
    }
}
