Shader "LovePlus/Hidden Geometry"
{
    SubShader
    {
        Tags { "Queue" = "Geometry" }
        Pass
        {
            Cull Off
            ZWrite Off
            ColorMask 0
        }
    }
}
