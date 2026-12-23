Shader "Survivor/Pickups/Pixel Billboard"
{
    Properties { [MainTexture] _BaseMap("Pickup atlas", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawIndexedArgs
            #include "UnityIndirect.cginc"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            struct Instance { float4x4 world; float4 pose; };
            StructuredBuffer<Instance> _HordeInstances;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 iconUV : TEXCOORD1;
                nointerpolation float heal : TEXCOORD2;
            };
            Varyings Vert(float3 vertex : POSITION, float2 uv : TEXCOORD0, uint index : SV_InstanceID)
            {
                InitIndirectDrawArgs(0);
                Instance i = _HordeInstances[GetIndirectInstanceID(index)];
                Varyings o;
                o.position = TransformWorldToHClip(mul(i.world,float4(vertex,1)).xyz);
                float2 tile = float2(i.pose.x - 4.0 * floor(i.pose.x * .25),floor(i.pose.x * .25));
                o.uv = (tile + lerp(0.5 / 64.0, 63.5 / 64.0, uv)) * float2(.25,.5);
                o.iconUV = uv;
                o.heal = i.pose.y;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                if (i.heal > .5)
                {
                    // Pixel cross with a dark outline; the blue atlas tile is for magnets only.
                    float2 p = abs(floor(i.iconUV * 16.0) - 7.5);
                    float lo = min(p.x, p.y), hi = max(p.x, p.y);
                    clip(min(2.6 - lo, 6.6 - hi));
                    if (lo > 1.6 || hi > 5.6) return half4(.30, .06, .09, 1);
                    return half4(1, .44, .47, 1);
                }
                half4 c = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
                clip(c.a - .36);
                return c;
            }
            ENDHLSL
        }
    }
}
