Shader "Survivor/Shrines/Emissive VFX"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _BaseMap ("Pixel mask", 2D) = "black" {}
        [HDR] _Tint ("Emission tint", Color) = (1,1,1,1)
        [Toggle(_SHRINE_FLAME)] _Flow ("Flame motion", Float) = 0
        _Progress ("Charge fill", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _SHRINE_FLAME
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Flow;
                half _Progress;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                half brightness = 1.0;
                #if defined(_SHRINE_FLAME)
                    float time = floor(_Time.y * 12.0) / 12.0;
                    uv.x += .022 * sin(uv.y * 11.0 - time * 4.0 + uv.x * 6.0);
                    brightness = .82 + .18 * sin(time * 5.0 - uv.y * 12.0);
                #endif
                half4 mask = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                clip(mask.a - .0039);
                #if !defined(_SHRINE_FLAME)
                    UNITY_BRANCH if (_Progress > 0.0 && _Progress < 1.0)
                    {
                        float2 fromCenter = uv - .5;
                        float angle = frac(atan2(fromCenter.x, fromCenter.y) / 6.2831853 + 1.0);
                        brightness = lerp(.37, 1.0, step(angle, _Progress));
                    }
                    else if (_Progress <= 0.0) brightness = .37;
                #endif
                return half4(_Tint.rgb * mask.rgb, mask.a * _Tint.a * brightness);
            }
            ENDHLSL
        }
    }
}
