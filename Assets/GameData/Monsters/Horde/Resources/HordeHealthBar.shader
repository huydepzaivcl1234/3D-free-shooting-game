Shader "Survivor/Horde/Health Bar"
{
    Properties
    {
        _Frame("Frame", Color) = (0.698, 0.604, 0.502, 1)
        _Track("Track", Color) = (0.278, 0.125, 0.2, 1)
        _FillStart("Health left", Color) = (1, 0.471, 0.271, 1)
        _FillEnd("Health right", Color) = (0.969, 0.4, 0.322, 1)
        _Ghost("Lost health", Color) = (1, 0.966, 0.928, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawIndexedArgs
            #include "UnityIndirect.cginc"

            struct Bar { float4 anchorAndHealth; float4 ghost; };
            StructuredBuffer<Bar> _HordeBars;
            float2 _HordeBarViewport;
            float2 _HordeBarTiming;
            float _HordeBarClock;
            CBUFFER_START(UnityPerMaterial)
                half4 _Frame, _Track, _FillStart, _FillEnd, _Ghost;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float2 fill : TEXCOORD1;
                nointerpolation float2 size : TEXCOORD2;
                nointerpolation half elite : TEXCOORD3;
            };

            Varyings Vert(float3 vertex : POSITION, uint instance : SV_InstanceID)
            {
                InitIndirectDrawArgs(0);
                Bar bar = _HordeBars[GetIndirectInstanceID(instance)];
                Varyings output;
                output.position = TransformWorldToHClip(bar.anchorAndHealth.xyz);
                output.elite = bar.ghost.z;
                output.size = lerp(float2(64, 8), float2(80, 12), output.elite) * (_HordeBarViewport.y / 1080.0);
                output.position.xy += (vertex.xy - 0.5) * 2.0 * output.size / _HordeBarViewport * output.position.w;
                output.uv = vertex.xy;
                float t = 1.0 - saturate((_HordeBarClock - bar.ghost.y - _HordeBarTiming.x) * _HordeBarTiming.y);
                output.fill.x = bar.anchorAndHealth.w;
                output.fill.y = max(output.fill.x, lerp(output.fill.x, bar.ghost.x, t * t));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 pixel = input.uv * input.size;
                float2 edge = min(pixel, input.size - pixel);
                float border = lerp(1.0, 2.0, input.elite);
                if (min(edge.x, edge.y) < border) return lerp(_Frame, half4(1, .75, .24, 1), input.elite);
                float ratio = (pixel.x - border) / (input.size.x - 2.0 * border);
                if (ratio < input.fill.x) return lerp(_FillStart, _FillEnd, ratio);
                return ratio < input.fill.y ? _Ghost : _Track;
            }
            ENDHLSL
        }
    }
}
