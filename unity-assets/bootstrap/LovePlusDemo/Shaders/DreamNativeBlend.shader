Shader "LovePlus/Dream Native Blend"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _SrcBlend ("Native source factor", Float) = 1
        _DstBlend ("Native destination factor", Float) = 1
        _Multiply ("Multiply neutral color", Float) = 0
        _UseTexturePalette ("Use native texture palette", Float) = 0
        _TextureBlack ("Native black register", Vector) = (0,0,0,0)
        _TextureWhite ("Native white register", Vector) = (1,1,1,1)
        _Color ("Tint", Color) = (1,1,1,1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        // CLYT Pic_Star's blend record is [Add, SrcAlpha, One, None].
        BlendOp Add
        Blend [_SrcBlend] [_DstBlend]
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Attributes
            {
                float4 position : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                half4 mask : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;
            float _Multiply;
            float _UseTexturePalette;
            fixed4 _TextureBlack, _TextureWhite;

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.color = input.color * _Color;
                float2 pixelSize = output.position.w / abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                output.mask = half4(input.position.xy * 2 - rect.xy - rect.zw,
                    .25 / (.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return output;
            }

            fixed4 frag(Varyings input) : SV_Target
            {
                // Preserve the native RGB and texture alpha. Black contributes
                // zero light through blending; it is never converted to alpha.
                fixed4 textureColor = tex2D(_MainTex, input.uv) + _TextureSampleAdd;
                if (_UseTexturePalette > .5)
                    textureColor = lerp(_TextureBlack, _TextureWhite, textureColor);
                fixed4 color = textureColor * input.color;
                #ifdef UNITY_UI_CLIP_RECT
                half2 clipAmount = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                color.a *= clipAmount.x * clipAmount.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - .001);
                #endif
                if (_UseTexturePalette < .5)
                    color.rgb = lerp(color.rgb * color.a, lerp(fixed3(1,1,1), color.rgb, color.a), _Multiply);
                return color;
            }
            ENDCG
        }
    }
}
