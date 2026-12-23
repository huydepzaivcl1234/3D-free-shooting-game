Shader "JustSurvival/Portal/Meridian Stone"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Stone atlas", 2D) = "grey" {}
        [NoScaleOffset] _EmissionMap ("Inlay atlas", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "MeridianStone"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);
            struct Input { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Output { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half3 n : TEXCOORD1; half fog : TEXCOORD2; };
            Output Vert(Input i)
            {
                Output o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.uv = i.uv;
                o.n = TransformObjectToWorldNormal(i.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Output i) : SV_Target
            {
                const half3 bounce = half3(.31h,.36h,.41h);
                Light sun = GetMainLight();
                half3 n=normalize(i.n);
                half l=saturate(dot(n,sun.direction)*.77h+.25h);
                half3 light=bounce + l*sun.color*.58h + saturate(n.y)*.22h;
                half3 stone=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb * light;
                stone += SAMPLE_TEXTURE2D(_EmissionMap,sampler_EmissionMap,i.uv).rgb*.92h;
                return half4(MixFog(stone,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}