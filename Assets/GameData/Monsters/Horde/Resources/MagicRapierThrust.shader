Shader "Survivor/Horde/Magic Rapier"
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
            struct Varyings { float4 position : SV_POSITION; half4 color : COLOR0; };

            Varyings Vert(float3 vertex : POSITION, float4 tint : COLOR, uint instance : SV_InstanceID)
            {
                InitIndirectDrawArgs(0);
                Instance thrust = _HordeInstances[GetIndirectInstanceID(instance)];
                float phase = thrust.pose.x;
                float extension = smoothstep(0, .56, phase);
                float withdrawal = smoothstep(.58, 1, phase);
                vertex.z *= lerp(.22, 1, extension) - .45 * withdrawal;
                Varyings output;
                output.position = TransformWorldToHClip(mul(thrust.worldMatrix, float4(vertex,1)).xyz);
                output.color = half4(tint.rgb, tint.a * (1 - withdrawal));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(input.color.rgb * input.color.a, input.color.a);
            }
            ENDHLSL
        }
    }
}
