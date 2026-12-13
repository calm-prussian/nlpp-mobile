#ifndef LOVEPLUS_NATIVE_PHOTOGRAPHY_DEPTH
#define LOVEPLUS_NATIVE_PHOTOGRAPHY_DEPTH
// Explicit scene9 camera/pass inputs. These are NOT the Unity broad raster
// camera's near/far planes and must not be reused for unrelated scene21 draws.
float4 _PhotoNativeEyePlane, _PhotoNativeClipZPlane, _PhotoNativeRange;
float _PhotoNativeDepthScale, _PhotoNativeDepthOffset;
struct NativePhotoFragment
{
    float4 color : SV_Target;
    float depth : SV_Depth;
};
NativePhotoFragment NativePhotoOutput(float4 color, float3 worldPosition)
{
    float eye = dot(_PhotoNativeEyePlane, float4(worldPosition, 1));
    clip(float2(eye - _PhotoNativeRange.x, _PhotoNativeRange.y - eye));
    float z = dot(_PhotoNativeClipZPlane, float4(worldPosition, 1));
    // Original W-depth: (clipZ/clipW*scale+offset)*clipW.
    float nativeDepth = saturate(z * _PhotoNativeDepthScale + _PhotoNativeDepthOffset * eye);
    // Azahar ordinary DoDepthStencilTest line917 casts to u32 (truncates).
    nativeDepth = floor(nativeDepth * 16777215.0) / 16777215.0;
    NativePhotoFragment output;
    output.color = color;
#if defined(UNITY_REVERSED_Z)
    output.depth = 1 - nativeDepth;
#else
    output.depth = nativeDepth;
#endif
    return output;
}
#endif
