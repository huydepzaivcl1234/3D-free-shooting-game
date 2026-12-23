Shader "Just Survival/Foe Punch Cue"
{
    Properties
    {
        _Tint ("Color", Color) = (1, .52, .12, 1)
        _Mode ("Mark vs. sector", Float) = 0
        _Progress ("Windup", Float) = 0
        _Pulse ("Impact", Float) = 0
        _Opacity ("Opacity", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+18" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _Mode, _Progress, _Pulse, _Opacity;
            CBUFFER_END

            struct Input { float4 positionOS : POSITION; float2 cue : TEXCOORD0; };
            struct Varying { float4 positionCS : SV_POSITION; float2 cue : TEXCOORD0; };
            Varying Vert(Input i)
            {
                Varying o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.cue = i.cue;
                return o;
            }
            half4 Frag(Varying i) : SV_Target
            {
                half d = length(i.cue);
                clip(1 - d);
                half edge = 1 - smoothstep(.975h, 1.0h, d);
                half alpha;
                half bleach;
                if (_Mode > .5h)
                {
                    half tick = 1 - smoothstep(.045h, .13h, min(abs(i.cue.x), abs(i.cue.y)));
                    half ring = 1 - smoothstep(.025h, .11h, abs(d - .80h));
                    alpha = max(ring * .96h, tick * smoothstep(.53h, .90h, d));
                    bleach = ring * .51h;
                }
                else
                {
                    half outline = max(smoothstep(.92h, .968h, d), 1 - smoothstep(.012h, .044h, i.cue.y));
                    half progressRadius = lerp(.11h, .90h, _Progress);
                    half chargeLine = (1 - smoothstep(.012h, .033h, abs(d-progressRadius))) * .29h;
                    half fill = .10h + .09h * _Progress + .31h * _Pulse;
                    alpha = max(outline * .84h, fill + chargeLine);
                    bleach = outline * .28h + _Pulse * .40h;
                }
                return half4(lerp(_Tint.rgb, half3(1,.94,.75), bleach),
                    saturate(alpha * edge * _Tint.a * _Opacity));
            }
            ENDHLSL
        }
    }
    Fallback Off
}

