Shader "Survivor/Horde/Skull"
{
    Properties
    {
        _BaseMap("Skull Albedo", 2D) = "white" {}
        _Tint("Tint", Color) = (1,1,1,1)
        _JawPivot("Jaw hinge", Vector) = (0,.889,-.174,0)
        _Cutoff("Cutoff", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+1" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawIndexedArgs
            #include "UnityIndirect.cginc"
            struct Instance { float4x4 worldMatrix; float4 pose; };
            StructuredBuffer<Instance> _HordeInstances;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _JawPivot;
            float _Cutoff;
            CBUFFER_END
            struct Attributes
            {
                float3 position : POSITION; float3 normal : NORMAL;
                float2 uv : TEXCOORD0; float4 color : COLOR;
                uint instance : SV_InstanceID;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0;
                half3 normal : TEXCOORD1; half fog : TEXCOORD2;
                nointerpolation half hit : TEXCOORD3;
            };
            Varyings Vert(Attributes input)
            {
                InitIndirectDrawArgs(0);
                Instance instance = _HordeInstances[GetIndirectInstanceID(input.instance)];
                float time = floor((_Time.y + instance.pose.x) * 12.0) / 12.0;
                float angle = step(.5, input.color.r) * abs(sin(time * 8.0)) * .42;
                float s, c; sincos(angle, s, c);
                float3 local = input.position - _JawPivot.xyz;
                local.yz = float2(c * local.y - s * local.z, s * local.y + c * local.z);
                float3 normal = input.normal;
                normal.yz = float2(c * normal.y - s * normal.z, s * normal.y + c * normal.z);
                Varyings output;
                output.positionCS = TransformWorldToHClip(mul(instance.worldMatrix, float4(local + _JawPivot.xyz, 1)).xyz);
                output.uv = input.uv;
                output.normal = mul((float3x3)instance.worldMatrix, normal);
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.hit = saturate(instance.pose.z);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _Tint;
                clip(tex.a - _Cutoff);
                half light = .63h + .37h * saturate(dot(normalize(input.normal), GetMainLight().direction));
                half3 color = lerp(tex.rgb * light, half3(1,.56,.43), input.hit * .75h);
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
