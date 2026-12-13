Shader "Hidden/LovePlus/ComposedDrawProbe"
{
    Properties
    {
        _MainTex ("Loader primary binding", 2D) = "white" {}
        _NativeLighting ("Native lighting", Float) = 0
        _NativeLightingLut ("Native LUT", 2D) = "black" {}
        _NativeConstant0 ("Constant zero", Color) = (1,1,1,1)
        _NativeTevCount ("Stage count", Float) = 0
        _NativeTex0 ("Unit zero", 2D) = "white" {}
        _NativeTex1 ("Unit one", 2D) = "white" {}
        _NativeTex2 ("Unit two", 2D) = "white" {}
        _ProbeDepth ("Controlled near-to-far depth", Float) = 0.5
        _UseCapturedDepth ("Original depth mapping", Float) = 0
        _NativeAlphaTest ("Alpha enabled", Float) = 0
        _NativeAlphaFunction ("Alpha function", Float) = 1
        _NativeAlphaReference ("Alpha reference", Float) = 0
        _NativeCull ("Cull", Float) = 0
        _NativeZTest ("Depth compare", Float) = 8
        _NativeZWrite ("Depth write", Float) = 0
        _NativeColorMask ("Color mask", Float) = 15
        _NativeSrcBlend ("Source RGB", Float) = 1
        _NativeDstBlend ("Destination RGB", Float) = 0
        _NativeSrcBlendAlpha ("Source alpha", Float) = 1
        _NativeDstBlendAlpha ("Destination alpha", Float) = 0
        _NativeBlendOp ("RGB equation", Float) = 0
        _NativeBlendOpAlpha ("Alpha equation", Float) = 0
        _NativeStencilCompare ("Stencil compare", Float) = 8
        _NativeStencilReadMask ("Stencil read mask", Float) = 255
        _NativeStencilWriteMask ("Stencil write mask", Float) = 0
        _NativeStencilRef ("Stencil reference", Float) = 0
        _NativeStencilFail ("Stencil fail", Float) = 0
        _NativeStencilZFail ("Stencil depth fail", Float) = 0
        _NativeStencilPass ("Stencil pass", Float) = 0
    }
    SubShader
    {
        Pass
        {
            Cull [_NativeCull]
            ZWrite [_NativeZWrite]
            ZTest [_NativeZTest]
            ColorMask [_NativeColorMask]
            Blend [_NativeSrcBlend] [_NativeDstBlend], [_NativeSrcBlendAlpha] [_NativeDstBlendAlpha]
            BlendOp [_NativeBlendOp], [_NativeBlendOpAlpha]
            Stencil
            {
                Ref [_NativeStencilRef]
                ReadMask [_NativeStencilReadMask]
                WriteMask [_NativeStencilWriteMask]
                Comp [_NativeStencilCompare]
                Fail [_NativeStencilFail]
                ZFail [_NativeStencilZFail]
                Pass [_NativeStencilPass]
            }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ LOVEPLUS_CAPTURED_DEPTH
            #include "UnityCG.cginc"
            #include "Assets/Resources/LovePlusDemo/Shaders/NativeLighting.cginc"
            #include "Assets/Resources/LovePlusDemo/Shaders/NativeTev.cginc"
            #include "Assets/Resources/LovePlusDemo/Shaders/NativeRenderState.cginc"
            float _Output, _ProbeDepth, _UseCapturedDepth;
            float4 _CapturedDepthMap;
            float4 _WitnessColor;
            float4 _CoordinateIndices;
            struct Input
            {
                float4 clip : TEXCOORD0;
                float4 uv01 : TEXCOORD1;
                float2 uv2 : TEXCOORD2;
                float4 quaternion : TEXCOORD3;
                float3 view : TEXCOORD4;
                float4 color : TEXCOORD5;
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float4 uv01 : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float4 quaternion : TEXCOORD2;
                float3 view : TEXCOORD3;
                float4 color : TEXCOORD4;
                float2 nativeDepth : TEXCOORD5;
            };
            Output vert(Input input)
            {
                Output output;
                output.position = input.clip;
                // Native clipping is -W <= Z <= 0, independently of W/Z
                // framebuffer mapping. Preserve that clip volume first.
                float clipDepth = _UseCapturedDepth > 0 ? -input.clip.z : _ProbeDepth * input.clip.w;
                #if UNITY_REVERSED_Z
                output.position.z = input.clip.w - clipDepth;
                #else
                output.position.z = clipDepth * (1 - UNITY_NEAR_CLIP_VALUE) + UNITY_NEAR_CLIP_VALUE * input.clip.w;
                #endif
                #if UNITY_UV_STARTS_AT_TOP
                output.position.y = -output.position.y;
                #endif
                output.uv01 = input.uv01;
                output.uv2 = input.uv2;
                output.quaternion = input.quaternion;
                output.view = input.view;
                output.color = input.color;
                output.nativeDepth = float2(input.clip.z * _CapturedDepthMap.x + input.clip.w * _CapturedDepthMap.y, input.clip.w);
                return output;
            }
            float2 Coordinates(Output input, int index)
            {
                return index == 0 ? input.uv01.xy : index == 1 ? input.uv01.zw : input.uv2;
            }
            float LogicalDepth(Output input)
            {
                if (_UseCapturedDepth > 0)
                    return saturate(_CapturedDepthMap.z == 0 ? input.nativeDepth.x : input.nativeDepth.x / input.nativeDepth.y);
                #if UNITY_REVERSED_Z
                return 1 - input.position.z;
                #else
                return input.position.z;
                #endif
            }
            float4 FragmentColor(Output input)
            {
                if (_Output == 5) return float4(LogicalDepth(input), 0, 0, 1);
                if (_Output == 4)
                {
                    NativeAlphaTest(_WitnessColor.a, 0);
                    return _WitnessColor;
                }
                float4 primary = 0, secondary = 0;
                NativeViewLighting(NativeInterpolatedNormal(input.quaternion), input.view, primary, secondary);
                if (_Output == 0) return primary;
                if (_Output == 1) return secondary;
                float4 tex0 = 0, tex1 = 0, tex2 = 0;
                if (_NativeSamplerCount > 0) tex0 = NativeSample(_NativeTex0, Coordinates(input, (int)_CoordinateIndices.x), _NativeTextureSize0.xy, _NativeSampler0, _NativeSamplerBias0);
                if (_NativeSamplerCount > 1) tex1 = NativeSample(_NativeTex1, Coordinates(input, (int)_CoordinateIndices.y), _NativeTextureSize1.xy, _NativeSampler1, _NativeSamplerBias1);
                if (_NativeSamplerCount > 2) tex2 = NativeSample(_NativeTex2, Coordinates(input, (int)_CoordinateIndices.z), _NativeTextureSize2.xy, _NativeSampler2, _NativeSamplerBias2);
                float4 vertex = floor(saturate(input.color) * 255 + .5) / 255;
                float4 color = EvaluateNativeTevSamples(tex0, tex1, tex2, vertex, primary, secondary, _NativeConstant0, _NativeTevConstants[1]);
                if (_Output == 3) NativeAlphaTest(color.a, 0);
                return color;
            }
            struct FragmentOutput
            {
                float4 color : SV_Target;
                #if defined(LOVEPLUS_CAPTURED_DEPTH)
                float depth : SV_Depth;
                #endif
            };
            FragmentOutput frag(Output input)
            {
                FragmentOutput output;
                output.color = FragmentColor(input);
                #if defined(LOVEPLUS_CAPTURED_DEPTH)
                float depth = LogicalDepth(input);
                #if UNITY_REVERSED_Z
                output.depth = 1 - depth;
                #else
                output.depth = depth;
                #endif
                #endif
                return output;
            }
            ENDCG
        }
    }
}
