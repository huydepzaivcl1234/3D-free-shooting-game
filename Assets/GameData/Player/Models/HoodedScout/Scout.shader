Shader "Just Survival/Scout"
{
    Properties
    {
        _BaseMap("Leather and armour", 2D) = "white" {}
        [HideInInspector] _HitFlash("Impact", Range(0,1)) = 0
        _BaseColor("Tunic", Color) = (1,1,1,1)
        [HideInInspector] _ScoutTunic("Tunic mask", Float) = 1
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _HitFlash;
            CBUFFER_END
            struct V {float4 pos:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; half4 mask:COLOR;};
            struct F {float4 pos:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; half3 n:TEXCOORD2; half2 mf:TEXCOORD3;};
            F vert(V v)
            {
                F o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.n = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.mf = half2(v.mask.r, ComputeFogFactor(o.pos.z));
                return o;
            }
            half4 frag(F i):SV_Target
            {
                half3 c = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half dye = smoothstep(.15h,.8h,i.mf.x) * smoothstep(.008h,.065h,c.r-c.b);
                half3 cloth = min(1.0h,Luminance(c)*3.8h) * _BaseColor.rgb;
                c = lerp(c,cloth,dye);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 n = normalize(i.n);
                half3 lit = max(.97h, SampleSH(n)) + sun.color * saturate(dot(n,sun.direction)) * sun.shadowAttenuation;
                half3 shaded = c * min(1.65h,lit);
                half3 impact = lerp(half3(1.35h,.08h,.025h),half3(1.9h,1.45h,1.12h),_HitFlash);
                return half4(MixFog(lerp(shaded,impact,_HitFlash),i.mf.y),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Simple Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Simple Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Simple Lit/DepthNormals"
    }
}
