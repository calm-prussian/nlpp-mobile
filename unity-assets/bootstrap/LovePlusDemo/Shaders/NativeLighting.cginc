#ifndef LOVEPLUS_NATIVE_LIGHTING
#define LOVEPLUS_NATIVE_LIGHTING
float _NativeLighting;
float _LovePlusSkipSpecular;
#ifdef LOVEPLUS_DIAGNOSTICS
float _LovePlusDiagnostic;
#endif
// The native table has 12-bit bases and signed 11-bit differences. A default
// low-precision sampler discards bits even when its Texture2D is RGBAFloat.
sampler2D_float _NativeLightingLut;
float4 _NativeLightingLutParameters[7];
float4 _NativeLightDiffuse[2], _NativeLightAmbient[2];
float4 _NativeLightSpecular0[2], _NativeLightSpecular1[2];
float4 _NativeLightDirection[2], _NativeLightingAmbient, _NativeLightingFlags;

// shader.shbin (resource 0x580006), vshader.vssh 0x1e0..0x210.
// The vertex program writes o5; PICA interpolates this quaternion, not the
// normal. In particular, do not normalize the normal before this conversion.
float4 NativeVertexQuaternion(float3 viewNormal)
{
    if (viewNormal.z == -1) return float4(1, 0, 0, 0);
    float reciprocal = rsqrt((1 + viewNormal.z) * .5);
    return float4(viewNormal.xy * (.5 * reciprocal), rcp(reciprocal), 0);
}

float3 NativeInterpolatedNormal(float4 quaternion)
{
    float4 q = normalize(quaternion);
    return float3(2 * (q.x * q.z + q.y * q.w),
        2 * (q.y * q.z - q.x * q.w), 1 - 2 * dot(q.xy, q.xy));
}

float4 NativeAlignVertexQuaternion(float4 quaternion, float4 firstQuaternion)
{
    // PICA compares every corner against the first corner, including a strict
    // negative dot test. Sequential/cumulative sign alignment is different.
    return dot(quaternion, firstQuaternion) < 0 ? -quaternion : quaternion;
}

float NativeLightingLookup(int samplerIndex, float3 normal, float3 view, float3 light)
{
    float4 parameters = _NativeLightingLutParameters[samplerIndex];
    if (parameters.x == 0) return 1;
    float3 halfway = normalize(view + light);
    int input = (int)parameters.y;
    float coordinate = input == 0 ? dot(normal, halfway) : input == 1 ? dot(view, halfway) :
        input == 2 ? dot(normal, view) : dot(normal, light);
    // Unsigned mode is clamped, not abs(), for a one-sided light.
    float address = parameters.z != 0 ? max(coordinate, 0) * 256 : coordinate * 128;
    // Signed addresses select the lower cell, including just below zero.
    // Truncating toward zero selects a different native FR entry.
    int index = parameters.z != 0 ? clamp((int)floor(address), 0, 255) : clamp((int)floor(address), -128, 127);
    float fraction = address - index;
    int wrapped = index < 0 ? index + 256 : index;
    float2 entry = tex2Dlod(_NativeLightingLut, float4((wrapped + .5) / 256.0, (samplerIndex + .5) / 7.0, 0, 0)).rg;
    return (entry.x + entry.y * fraction) * parameters.w;
}

void NativeViewLighting(float3 viewNormal, float3 viewVector, inout float4 primary, inout float4 secondary)
{
    if (_NativeLighting == 0) return;
    float3 normal = normalize(viewNormal);
#if !defined(_NATIVE_LIGHTING_NO_LUT)
    float3 view = normalize(viewVector);
#endif
    primary = float4(_NativeLightingAmbient.rgb, 1);
    secondary = float4(0, 0, 0, 1);
    [unroll]
    for (int lightIndex = 0; lightIndex < 2; lightIndex++)
    {
        float3 light = normalize(_NativeLightDirection[lightIndex].xyz);
        float incidence = max(0, dot(normal, light));
        primary.rgb += _NativeLightAmbient[lightIndex].rgb + _NativeLightDiffuse[lightIndex].rgb * incidence;
        // Retain diffuse and Fresnel alpha, which some materials use for coverage.
        bool computeSpecular = _LovePlusSkipSpecular == 0;
#ifdef LOVEPLUS_DIAGNOSTICS
        if (_LovePlusDiagnostic == 4) computeSpecular = !computeSpecular;
#endif
        UNITY_BRANCH
        if (computeSpecular)
        {
            bool hasSpec0 = any(_NativeLightSpecular0[lightIndex].rgb);
            bool hasSpec1 = any(_NativeLightSpecular1[lightIndex].rgb);
            UNITY_BRANCH
            if (hasSpec0 || hasSpec1)
            {
                float highlight = _NativeLightingFlags.z != 0 && incidence <= 0 ? 0 : 1;
                UNITY_BRANCH
                if (highlight > 0)
                {
#if defined(_NATIVE_LIGHTING_NO_LUT)
                    secondary.rgb += _NativeLightSpecular0[lightIndex].rgb + _NativeLightSpecular1[lightIndex].rgb;
#else
                    if (hasSpec0)
                    {
                        float d0 = NativeLightingLookup(0, normal, view, light);
                        secondary.rgb += _NativeLightSpecular0[lightIndex].rgb * d0;
                    }
                    UNITY_BRANCH
                    if (hasSpec1)
                    {
                        float d1 = NativeLightingLookup(1, normal, view, light);
                        float red = NativeLightingLookup(6, normal, view, light);
                        float green = _NativeLightingLutParameters[5].x != 0 ? NativeLightingLookup(5, normal, view, light) : red;
                        float blue = _NativeLightingLutParameters[4].x != 0 ? NativeLightingLookup(4, normal, view, light) : red;
                        secondary.rgb += _NativeLightSpecular1[lightIndex].rgb * (d1 * float3(red, green, blue));
                    }
#endif
                }
            }
        }
#if !defined(_NATIVE_LIGHTING_NO_LUT)
        if (lightIndex == 1 && _NativeLightingLutParameters[3].x != 0)
        {
            float fresnel = NativeLightingLookup(3, normal, view, light);
            if (_NativeLightingFlags.x != 0) primary.a = fresnel;
            if (_NativeLightingFlags.y != 0) secondary.a = fresnel;
        }
#endif
    }
    primary = saturate(primary);
    secondary = saturate(secondary);
}

void NativeLighting(float3 worldNormal, float3 worldPosition, inout float4 primary, inout float4 secondary)
{
    NativeViewLighting(mul((float3x3)UNITY_MATRIX_V, worldNormal),
        -mul(UNITY_MATRIX_V, float4(worldPosition, 1)).xyz, primary, secondary);
}
#endif
