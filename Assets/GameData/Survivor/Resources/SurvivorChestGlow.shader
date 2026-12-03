Shader "Survivor/Chest Glow"
{
    Properties { _Tint("Tint", Color) = (1,1,1,1) _Beam("Beam", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+3" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _Beam;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 p : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.position = TransformObjectToHClip(p);
                o.uv = uv;
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half profile = saturate(1 - abs(input.uv.x * 2 - 1));
                half alpha = lerp(1, profile * profile * (1 - smoothstep(.1, 1, input.uv.y)), _Beam);
                return half4(_Tint.rgb * lerp(1, 1.8, _Beam), _Tint.a * alpha);
            }
            ENDHLSL
        }
    }
}
