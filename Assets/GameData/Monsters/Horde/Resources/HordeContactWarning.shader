Shader "Survivor/Horde/Contact Warning"
{
    Properties
    {
        _Tint("Tint", Color) = (1,1,1,1)
        _Cutoff("Cutoff", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+3" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawIndexedArgs
            #include "UnityIndirect.cginc"

            struct Instance { float4x4 worldMatrix; float4 pose; };
            StructuredBuffer<Instance> _HordeInstances;
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float progress : TEXCOORD1; float ranged : TEXCOORD2; };

            Varyings Vert(float3 vertex : POSITION, uint instance : SV_InstanceID)
            {
                InitIndirectDrawArgs(0);
                Instance warning = _HordeInstances[GetIndirectInstanceID(instance)];
                Varyings output;
                output.position = TransformWorldToHClip(mul(warning.worldMatrix, float4(vertex, 1)).xyz);
                output.uv = vertex.xz;
                output.progress = warning.pose.x;
                output.ranged = warning.pose.y;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float d = length(input.uv);
                float edge = 1 - smoothstep(.975, 1, d);
                float rim = smoothstep(.88, .95, d);
                float fill = 1 - smoothstep(input.progress - .04, input.progress, d);
                if (input.ranged > .5 && d > .85)
                    rim *= step(.34, frac(atan2(input.uv.y, input.uv.x) * 1.909859 + .5));
                half alpha = edge * (.13h + .68h * rim + .22h * fill);
                half3 color = lerp(half3(1.0h, .08h, .10h), half3(1.0h, .22h, .12h), input.ranged);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
