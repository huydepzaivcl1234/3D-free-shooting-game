Shader "Survivor/Horde/Energy Orb"
{
    Properties
    {
        _Tint("Tint", Color) = (1,1,1,1)
        _Cutoff("Cutoff", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+6" "RenderType"="Transparent" }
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
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float tail : TEXCOORD1;
                nointerpolation float opacity : TEXCOORD2;
            };

            Varyings Vert(float3 vertex : POSITION, uint instance : SV_InstanceID)
            {
                InitIndirectDrawArgs(0);
                Instance orb = _HordeInstances[GetIndirectInstanceID(instance)];
                float3 center = mul(orb.worldMatrix, float4(0,0,0,1)).xyz;
                float3 forward = mul((float3x3)orb.worldMatrix, float3(0,0,1));
                float radius = max(.01, length(forward));
                forward /= radius;
                float3 view = GetWorldSpaceNormalizeViewDir(center);
                Varyings output;
                output.tail = vertex.z >= 0 ? 1 : 0;
                // The area of an upgraded orb grows quadratically on screen.
                // Keep the same hit silhouette and trail; only roll off glow
                // when many large transparent disks would wash out the player.
                float depth = max(.01, -TransformWorldToView(center).z);
                float projectedRadius = radius * abs(UNITY_MATRIX_P._m11) * .5 / depth;
                float brightness = max(.035, rcp(1 + 2400 * projectedRadius * projectedRadius));
                output.opacity = (1 - orb.pose.z) * lerp(1, brightness, orb.pose.w);
                float3 worldPos;
                if (output.tail == 0)
                {
                    float3 right = UNITY_MATRIX_I_V._m00_m10_m20;
                    float3 up = UNITY_MATRIX_I_V._m01_m11_m21;
                    worldPos = center + (right * vertex.x + up * vertex.y) * radius * 1.65;
                    output.uv = vertex.xy;
                }
                else
                {
                    float t = vertex.z;
                    float3 tangent = normalize(forward - float3(-forward.z,0,forward.x) * orb.pose.y * t);
                    float3 side = cross(tangent, view);
                    side *= rsqrt(max(.0001, dot(side,side)));
                    worldPos = center - tangent * orb.pose.x * t + side * vertex.x * radius * lerp(.83,.06,t);
                    output.uv = float2(vertex.x,t);
                }
                output.position = TransformWorldToHClip(worldPos);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 cyan = half3(.03,.78,1);
                if (input.tail > 0)
                {
                    half crossSection = 1 - saturate(abs(input.uv.x));
                    half alpha = crossSection * (1 - input.uv.y) * .85h * input.opacity;
                    return half4(lerp(cyan, half3(.72,1,1), crossSection * crossSection) * alpha, alpha);
                }
                half d = length(input.uv);
                half alpha = (1 - smoothstep(.52,1.0,d)) * input.opacity;
                half core = 1 - smoothstep(.42h,.55h,d);
                half3 color = lerp(cyan, half3(1,1,1), core);
                return half4(color * alpha * 1.12h, alpha);
            }
            ENDHLSL
        }
    }
}
