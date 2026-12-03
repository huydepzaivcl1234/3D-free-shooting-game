Shader "Survivor/Horde/Rocket Effects"
{
    Properties { _Tint("Tint", Color) = (1,1,1,1) _Cutoff("Cutoff", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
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
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float2 kind : TEXCOORD1; };

            Varyings Vert(float3 vertex : POSITION, uint instance : SV_InstanceID)
            {
                InitIndirectDrawArgs(0);
                Instance effect = _HordeInstances[GetIndirectInstanceID(instance)];
                float3 local = vertex;
                float3 center = mul(effect.worldMatrix, float4(0,0,0,1)).xyz;
                float scale = length(mul((float3x3)effect.worldMatrix, float3(1,0,0)));
                if (effect.pose.y < .5)
                    local = UNITY_MATRIX_I_V._m00_m10_m20 * vertex.x + UNITY_MATRIX_I_V._m01_m11_m21 * vertex.z;
                else
                    center.y += .13;
                Varyings output;
                output.position = TransformWorldToHClip(center + local * scale);
                output.uv = vertex.xz;
                output.kind = effect.pose.xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float d = length(input.uv);
                half age = input.kind.x;
                half alpha;
                half3 color;
                if (input.kind.y < .5)
                {
                    half core = 1 - smoothstep(.15, .64, d);
                    alpha = (1 - smoothstep(.36, 1, d)) * lerp(.82h, .18h, age);
                    color = lerp(half3(1.70h, .34h, .055h), half3(.21h, .16h, .15h), age);
                    color += core * (1 - age) * half3(.8h, .63h, .16h);
                }
                else if (input.kind.y > 1.5)
                {
                    half rim = smoothstep(.91, .975, d) * (1 - smoothstep(.982, 1, d));
                    half glow = smoothstep(.78, .95, d) * (1 - smoothstep(.97, 1, d));
                    alpha = saturate(.70h * rim + (.18h + .12h * age) * glow);
                    color = lerp(half3(1.0h, .44h, .18h), half3(1.65h, 1.14h, .46h), rim);
                }
                else
                {
                    half rim = smoothstep(.64, .83, d) * (1 - smoothstep(.91, 1, d));
                    half center = (1 - smoothstep(0, .72, d)) * (1 - smoothstep(0, .32, age));
                    alpha = saturate(rim * (1 - age) + center * .7h);
                    color = lerp(half3(1.8h, .43h, .04h), half3(2.0h, 1.4h, .26h), center);
                }
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
