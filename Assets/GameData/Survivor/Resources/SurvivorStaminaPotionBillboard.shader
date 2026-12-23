Shader "Survivor/Pickups/Stamina Potion"
{
    Properties { [MainTexture] _BaseMap("Potion artwork", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };
            Varyings Vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                o.position = TransformObjectToHClip(i.position);
                // Frame the uploaded bottle; leave the original texture unchanged.
                o.uv = float2(.25, .245) + i.uv * .50;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half brightest = max(color.r, max(color.g, color.b));
                #if defined(UNITY_COLORSPACE_GAMMA)
                clip(brightest - .18);
                #else
                clip(brightest - .027);
                #endif
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
