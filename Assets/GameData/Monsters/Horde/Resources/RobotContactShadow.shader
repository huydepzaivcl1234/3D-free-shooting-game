Shader "Survivor/Robot Contact Shadow"
{
    Properties { _Tint("Tint", Color) = (1,1,1,1) _Cutoff("Cutoff", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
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
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(float3 vertex : POSITION, uint instance : SV_InstanceID)
            {
                InitIndirectDrawArgs(0);
                Varyings output;
                output.positionCS = TransformWorldToHClip(mul(_HordeInstances[GetIndirectInstanceID(instance)].worldMatrix,
                    float4(vertex, 1)).xyz);
                output.uv = vertex.xz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half fade = saturate(1 - dot(input.uv, input.uv));
                return half4(0, 0, 0, .38h * fade * fade);
            }
            ENDHLSL
        }
    }
}
