#ifndef LOVEPLUS_NATIVE_VERTEX_SKIN
#define LOVEPLUS_NATIVE_VERTEX_SKIN
float _NativeVertexPath;
float4 _NativeVertexBoneRows[192];

#define NATIVE_VERTEX_INPUTS \
    float3 nativeNormal : TEXCOORD1; \
    float4 nativeIndices : TEXCOORD2; \
    float4 nativeWeights : TEXCOORD3; \
    float3 firstNormal : TEXCOORD4; \
    float4 firstIndices : TEXCOORD5; \
    float4 firstWeights : TEXCOORD6;

float3 NativeSkinWorldNormal(float3 normal, float4 indices, float4 weights)
{
    // Original main 0xf8..0x148 accumulates rows first, then performs dp3.
    // No inverse transpose and no normalization of either weights or normal.
    int4 offsets = (int4)indices * 3;
    float3 row0 = _NativeVertexBoneRows[offsets.x].xyz * weights.x;
    float3 row1 = _NativeVertexBoneRows[offsets.x + 1].xyz * weights.x;
    float3 row2 = _NativeVertexBoneRows[offsets.x + 2].xyz * weights.x;
    row0 += _NativeVertexBoneRows[offsets.y].xyz * weights.y;
    row1 += _NativeVertexBoneRows[offsets.y + 1].xyz * weights.y;
    row2 += _NativeVertexBoneRows[offsets.y + 2].xyz * weights.y;
    row0 += _NativeVertexBoneRows[offsets.z].xyz * weights.z;
    row1 += _NativeVertexBoneRows[offsets.z + 1].xyz * weights.z;
    row2 += _NativeVertexBoneRows[offsets.z + 2].xyz * weights.z;
    row0 += _NativeVertexBoneRows[offsets.w].xyz * weights.w;
    row1 += _NativeVertexBoneRows[offsets.w + 1].xyz * weights.w;
    row2 += _NativeVertexBoneRows[offsets.w + 2].xyz * weights.w;
    return float3(dot(row0, normal), dot(row1, normal), dot(row2, normal));
}

float4 NativeSkinQuaternion(float3 normal, float4 indices, float4 weights,
    float3 firstNormal, float4 firstIndices, float4 firstWeights)
{
    if (_NativeVertexPath == 0) return float4(0, 0, 1, 0);
    float3 viewNormal = mul((float3x3)UNITY_MATRIX_V, NativeSkinWorldNormal(normal, indices, weights));
    float3 firstViewNormal = mul((float3x3)UNITY_MATRIX_V, NativeSkinWorldNormal(firstNormal, firstIndices, firstWeights));
    return NativeAlignVertexQuaternion(NativeVertexQuaternion(viewNormal), NativeVertexQuaternion(firstViewNormal));
}

void NativeSkinLighting(float4 quaternion, float3 worldNormal, float3 worldPosition,
    inout float4 primary, inout float4 secondary)
{
    if (_NativeVertexPath != 0)
        NativeViewLighting(NativeInterpolatedNormal(quaternion),
            -mul(UNITY_MATRIX_V, float4(worldPosition, 1)).xyz, primary, secondary);
    else NativeLighting(worldNormal, worldPosition, primary, secondary);
}
#endif
