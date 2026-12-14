// Independent native min/mag/mip filters. Textures retain original mip texels
// and use point sampling; interpolation here does not depend on Unity's combined
// FilterMode. Enum values come from ARM 0x68f58c -> 0x11e520.
// Preserve the caller's float sampler precision through every helper.
float4 NativeSampleLevel(sampler2D_float source, float2 uv, float2 size, float level, bool useLinear)
{
    float2 dimensions = max(1, floor(size / exp2(level)));
    float2 texelPosition = uv * dimensions - 0.5;
    float2 cell = floor(texelPosition);
    if (!useLinear) return tex2Dlod(source, float4((floor(uv * dimensions) + 0.5) / dimensions, 0, level));
    float2 weight = frac(texelPosition);
    float4 a = tex2Dlod(source, float4((cell + float2(.5, .5)) / dimensions, 0, level));
    float4 b = tex2Dlod(source, float4((cell + float2(1.5, .5)) / dimensions, 0, level));
    float4 c = tex2Dlod(source, float4((cell + float2(.5, 1.5)) / dimensions, 0, level));
    float4 d = tex2Dlod(source, float4((cell + float2(1.5, 1.5)) / dimensions, 0, level));
    return lerp(lerp(a, b, weight.x), lerp(c, d, weight.x), weight.y);
}

// Optional nearest mip level; keep each texture's within-level filtering.
float _LovePlusNearestMip;
float4 NativeSampleLod(sampler2D_float source, float2 uv, float2 size, float4 state, float lod)
{
    bool useLinear = lod <= 0 ? state.y != 0 : state.x >= 3;
    float level = clamp(lod, state.z, state.w);
    bool mipLinear = state.x == 2 || state.x == 5;
    if (!mipLinear || _LovePlusNearestMip > 0) return NativeSampleLevel(source, uv, size, floor(level + .5), useLinear);
    float first = floor(level);
    return lerp(NativeSampleLevel(source, uv, size, first, useLinear),
        NativeSampleLevel(source, uv, size, min(first + 1, state.w), useLinear), frac(level));
}

float4 NativeSample(sampler2D_float source, float2 uv, float2 size, float4 state, float bias)
{
    float2 dx = ddx(uv) * size, dy = ddy(uv) * size;
    // PICA's footprint uses the largest component, not the Euclidean
    // derivative length used by the generic GPU approximation.
    float2 footprint = max(abs(dx), abs(dy));
    float lod = log2(max(max(footprint.x, footprint.y), 1e-10));
    return NativeSampleLod(source, uv, size, state, lod + bias);
}
