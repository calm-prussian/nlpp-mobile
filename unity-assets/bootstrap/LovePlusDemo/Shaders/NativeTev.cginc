// SMAT stage layout is verified against code.bin 0x125fa8/0x127874.
// Records latch the preceding stage into the delayed combiner buffer.
int _NativeTevCount;
float4 _NativeTevOperations[6];
float4 _NativeTevRgbSources[6];
float4 _NativeTevAlphaSources[6];
float4 _NativeTevRgbOperands[6];
float4 _NativeTevAlphaOperands[6];
float4 _NativeTevConstants[6];
float4 _NativeConstant0;
float4 _NativeTevBuffer;
// Keep sampled TEV inputs in float until the explicit native byte rounding.
// Mixed low-precision samplers also corrupt composed LUT evaluation on the
// tested Metal backend; the paired fragment regression exercises both paths.
sampler2D_float _NativeTex1;
sampler2D_float _NativeTex2;
sampler2D_float _NativeTex0;
int _NativeSamplerCount;
float4 _NativeSampler0, _NativeSampler1, _NativeSampler2;
float _NativeSamplerBias0, _NativeSamplerBias1, _NativeSamplerBias2;
float4 _NativeTextureSize0, _NativeTextureSize1, _NativeTextureSize2;
#include "NativeSampler.cginc"

float4 NativeSource(int source, float4 vertex, float4 primary, float4 secondary,
    float4 tex0, float4 tex1, float4 tex2, float4 previous, float4 buffer, float4 constantValue)
{
    if (source == 0) return vertex;
    if (source == 1) return primary;
    if (source == 2) return secondary;
    if (source == 3) return tex0;
    if (source == 4) return tex1;
    if (source == 5) return tex2;
    if (source == 13) return buffer;
    if (source == 14) return constantValue;
    if (source == 15) return previous;
    return 0;
}

float3 NativeRgbOperand(float4 source, int operand)
{
    float3 result = source.rgb;
    int channel = operand / 2;
    if (channel == 1) result = source.aaa;
    if (channel == 2) result = source.rrr;
    if (channel == 4) result = source.ggg;
    if (channel == 6) result = source.bbb;
    return operand % 2 == 1 ? 1 - result : result;
}

float NativeAlphaOperand(float4 source, int operand)
{
    int channel = operand / 2;
    float value = channel == 0 ? source.a : channel == 1 ? source.r : channel == 2 ? source.g : source.b;
    return operand % 2 == 1 ? 1 - value : value;
}

float3 NativeCombine(int operation, float3 a, float3 b, float3 c)
{
    if (operation == 0) return a;
    if (operation == 1) return a * b;
    if (operation == 2) return a + b;
    if (operation == 3) return a + b - 0.5;
    if (operation == 4) return a * c + b * (1 - c);
    if (operation == 5) return a - b;
    if (operation == 6 || operation == 7) return 4 * dot(a - 0.5, b - 0.5);
    if (operation == 8) return a * b + c;
    if (operation == 9) return min(a + b, 1) * c;
    return 0;
}

float4 _NativeManmUvEnabled;
float4 _NativeManmUvRows[6];

float2 NativeManmUv(float2 uv, int unit)
{
    if (_NativeManmUvEnabled[unit] == 0) return uv;
    // Converted GLBs flip V. Conjugate the original UV matrix by that
    // conversion, rather than reversing the animation's translation sign.
    float3 original = float3(uv.x, 1 - uv.y, 1);
    float2 transformed = float2(dot(_NativeManmUvRows[unit * 2].xyz, original),
        dot(_NativeManmUvRows[unit * 2 + 1].xyz, original));
    return float2(transformed.x, 1 - transformed.y);
}

float4 EvaluateNativeTevSamples(float4 tex0, float4 tex1, float4 tex2, float4 vertex, float4 primary, float4 secondary,
    float4 constant0, float4 constant1)
{
    float4 previous = 0;
    float4 buffer = _NativeTevBuffer;
    [loop]
    for (int stage = 0; stage < _NativeTevCount; stage++)
    {
        float4 operations = _NativeTevOperations[stage];
        float4 rgbSources = _NativeTevRgbSources[stage];
        float4 alphaSources = _NativeTevAlphaSources[stage];
        float4 rgbOperands = _NativeTevRgbOperands[stage];
        float4 alphaOperands = _NativeTevAlphaOperands[stage];
        int selector = (int)rgbSources.w;
        float4 constantValue = selector == 0 ? constant0 : selector == 1 ? constant1 : _NativeTevConstants[selector];
        float3 rgb[3];
        float alpha[3];
        [unroll]
        for (int index = 0; index < 3; index++)
        {
            rgb[index] = NativeRgbOperand(NativeSource((int)rgbSources[index], vertex, primary, secondary,
                tex0, tex1, tex2, previous, buffer, constantValue), (int)rgbOperands[index]);
            alpha[index] = NativeAlphaOperand(NativeSource((int)alphaSources[index], vertex, primary, secondary,
                tex0, tex1, tex2, previous, buffer, constantValue), (int)alphaOperands[index]);
        }
        float3 rgbResult = NativeCombine((int)operations.x, rgb[0], rgb[1], rgb[2]);
        float alphaResult = operations.x == 7 ? rgbResult.r :
            NativeCombine((int)operations.y, alpha[0].xxx, alpha[1].xxx, alpha[2].xxx).r;
        // Native stage-i flags capture stage i-1 for the following consumer.
        if (rgbOperands.w != 0) buffer.rgb = previous.rgb;
        if (alphaOperands.w != 0) buffer.a = previous.a;
        float4 quantized = floor(saturate(float4(rgbResult, alphaResult)) * 255 + 0.5) / 255;
        previous = saturate(quantized * float4(operations.zzz, operations.w));
    }
    return previous;
}

float _LovePlusFastTev;
float _LovePlusHairQuality;

bool UseFastHair()
{
    return _LovePlusFastTev == 5 && _NativeTevCount == 5 && _NativeSamplerCount == 2 &&
        _LovePlusHairQuality > 0;
}

float _LovePlusFastCharacters;
float _LovePlusFastBackgrounds;

float4 LovePlusRoundStage(float4 value)
{
    return floor(saturate(value) * 255 + 0.5) / 255;
}

float4 EvaluateNativeTevCoordinates(float2 sourceUv0, float2 sourceUv1, float2 sourceUv2,
    float4 tex0, float4 vertex, float4 primary, float4 secondary,
    float4 constant0, float4 constant1)
{
#ifdef LOVEPLUS_DIAGNOSTICS
    UNITY_BRANCH
    if (_LovePlusDiagnostic == 5) return tex0 * primary;
#endif
    // Match the byte rounding after EACH stage. Constants may change with clothing.
    bool character = _LovePlusFastTev == 1 || _LovePlusFastTev == 2;
    bool environment = _LovePlusFastTev == 3 || _LovePlusFastTev == 4;
    float4 result = 0;
    UNITY_BRANCH
    if (UseFastHair())
    {
        float4 baseHair = NativeSample(_NativeTex0, NativeManmUv(sourceUv0, 0),
            _NativeTextureSize0.xy, _NativeSampler0, _NativeSamplerBias0);
        float4 c = LovePlusRoundStage(baseHair);
        c.rgb = saturate(c.rgb * 4);
        c = LovePlusRoundStage(float4(c.rgb * constant1.rgb, c.a));
        c.rgb = saturate(c.rgb * 2);
        c = LovePlusRoundStage(float4(c.rgb * primary.rgb, c.a));
        UNITY_BRANCH
        if (_LovePlusHairQuality == 1)
        {
            float3 mask = NativeSample(_NativeTex1, NativeManmUv(sourceUv1, 1),
                _NativeTextureSize1.xy, _NativeSampler1, _NativeSamplerBias1).rgb;
            c = LovePlusRoundStage(float4(mask * secondary.rgb + c.rgb, c.a));
            c = LovePlusRoundStage(float4(c.rgb + secondary.aaa, c.a));
        }
        result = c;
    }
    else if (_NativeSamplerCount == 1 && ((character && _LovePlusFastCharacters > 0) ||
        (environment && _LovePlusFastBackgrounds > 0)))
    {
        float4 t = NativeSample(_NativeTex0, NativeManmUv(sourceUv0, 0),
            _NativeTextureSize0.xy, _NativeSampler0, _NativeSamplerBias0);
        if (_LovePlusFastTev == 1)
            result = LovePlusRoundStage(float4(primary.rgb * t.rgb + secondary.aaa, t.a));
        else if (_LovePlusFastTev == 2)
        {
            float4 c = LovePlusRoundStage(float4(t.rgb * primary.rgb, constant0.a));
            c = LovePlusRoundStage(float4(c.rgb * constant0.rgb, c.a));
            result = LovePlusRoundStage(float4(c.rgb + secondary.aaa, c.a));
        }
        else
        {
            result = LovePlusRoundStage(float4(primary.rgb * t.rgb, vertex.a * t.a));
            if (_LovePlusFastTev == 3)
                result = LovePlusRoundStage(float4(result.rgb * constant0.rgb, result.a));
        }
    }
    else
    {
        float2 uv0 = NativeManmUv(sourceUv0, 0), uv1 = NativeManmUv(sourceUv1, 1),
            uv2 = NativeManmUv(sourceUv2, 2);
        float4 tex1 = tex2D(_NativeTex1, uv1);
        float4 tex2 = tex2D(_NativeTex2, uv2);
        if (_NativeSamplerCount > 0) tex0 = NativeSample(_NativeTex0, uv0, _NativeTextureSize0.xy, _NativeSampler0, _NativeSamplerBias0);
        if (_NativeSamplerCount > 1) tex1 = NativeSample(_NativeTex1, uv1, _NativeTextureSize1.xy, _NativeSampler1, _NativeSamplerBias1);
        if (_NativeSamplerCount > 2) tex2 = NativeSample(_NativeTex2, uv2, _NativeTextureSize2.xy, _NativeSampler2, _NativeSamplerBias2);
        result = EvaluateNativeTevSamples(tex0, tex1, tex2, vertex, primary, secondary, constant0, constant1);
    }
    return result;
}

float4 EvaluateNativeTevConstants(float2 uv, float4 tex0, float4 vertex, float4 primary, float4 secondary,
    float4 constant0, float4 constant1)
{
    return EvaluateNativeTevCoordinates(uv, uv, uv, tex0, vertex, primary, secondary,
        constant0, constant1);
}

float4 EvaluateNativeTev(float2 uv, float4 tex0, float4 vertex, float4 primary, float4 secondary)
{
    return EvaluateNativeTevConstants(uv, tex0, vertex, primary, secondary, _NativeConstant0, _NativeTevConstants[1]);
}

// Native 6aded8 stage 5: modulate previous RGB by projected TEXU2,
// leave previous alpha unchanged.
sampler2D_float _NativeSunbeams;
float4x4 _NativeSunbeamsProjection;
float _NativeSunbeamsReceiver;
float3 NativeSunbeamStage(float3 previous, float3 worldPosition)
{
    if (_NativeSunbeamsReceiver == 0) return previous;
    float2 uv = mul(_NativeSunbeamsProjection, float4(worldPosition, 1)).xy;
    return floor(saturate(previous * tex2D(_NativeSunbeams, uv).rgb) * 255 + .5) / 255;
}
