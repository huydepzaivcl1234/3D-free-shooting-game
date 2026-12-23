Shader "JustSurvival/Portal/Meridian Vortex"
{
    Properties
    {
        _Intensity ("Brightness", Range(0, 2)) = 0.92
        _SwirlSpeed ("Rotation rate", Range(0, 2)) = 0.85
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-30" }
        Pass
        {
            Name "Meridian Vortex"
            Cull Off
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Intensity;
                half _SwirlSpeed;
            CBUFFER_END

            struct Input { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };

            Output Vert(Input i)
            {
                Output o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Output i) : SV_Target
            {
                const float tau = 6.2831853;
                float2 p = (i.uv - float2(.50, .53)) * float2(2.04, 2.13);
                float r = length(p);
                float a = atan2(p.y, p.x + 1e-5);
                float t = _Time.y * _SwirlSpeed;
                // Uneven ribbon spacing and counterflow keep the bands organic, not a rotating pinwheel.
                float bend = .24 * sin(3.0*a + 5.6*r - .66*t) + .095 * sin(7.0*a - 6.8*r + .86*t);
                float turn = a + 5.4*r - 1.64*r*r + .52*t + bend;
                float band = .5 + .5*cos(3.0*turn);
                float crossflow = .5 + .5*cos(2.0*turn - 11.2*r - .32*t + .32*sin(4.0*a + 7.1*r));
                float ring = smoothstep(.06,.23,r);
                float liquid = smoothstep(.18,.96,band) * ring;
                float stream = smoothstep(.64,.975,band) * ring;
                float fine = smoothstep(.84,.995,crossflow) * smoothstep(.22,.92,band) * ring;
                float lip = smoothstep(.67,1.03,r + .070 * sin(7.0*a + 1.4*t) - .040*cos(11.0*a - .57*t));
                float eye = 1.0 - smoothstep(.0,.29,r);

                // Sparse flecks in the same polar flow; one arithmetic cell, no emitters or extra pass.
                float2 polar = float2((a/tau+.5)*69.0 + 4.0*t + 8.0*r, 27.0*r + 2.8*t);
                float2 cell = floor(polar);
                cell.x -= floor(cell.x/69.0)*69.0;
                float seed = frac(dot(cell, float2(.7548777,.5698403)));
                float2 grainDelta = frac(polar) - (.26 + .48 * frac(seed * float2(4.19,7.43)));
                grainDelta.x *= .52;
                float speckles = (1.0-smoothstep(.008,.032,dot(grainDelta,grainDelta))) *
                    step(.82,seed) * smoothstep(.20,.42,r) * (1.0-smoothstep(.88,1.0,r));

                half3 emerald = lerp(half3(.006,.083,.018), half3(.044,.48,.044), liquid);
                half3 color = emerald + half3(.34,.63,.020)*(stream*.69 + fine*.27);
                color += half3(.60,.85,.030)*eye*.69;
                color += half3(.31,.47,.012)*lip*(.39+.28*band);
                color += half3(.75,.95,.11)*speckles*.83;
                color *= _Intensity;
                return half4(lerp(color, MixFog(color, i.fog), .43h), 1);
            }
            ENDHLSL
        }
    }
}