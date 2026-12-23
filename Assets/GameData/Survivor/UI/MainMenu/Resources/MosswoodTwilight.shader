Shader "JustSurvival/Menu/MosswoodTwilight"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float3 pos : POSITION; float4 color : COLOR; };
            struct Output { float4 pos : SV_POSITION; float4 color : COLOR; float2 plane : TEXCOORD0; };
            Output Vert(Input v)
            {
                Output o;
                o.pos = TransformObjectToHClip(v.pos);
                o.plane = v.pos.xy;
                o.color = v.color;
                return o;
            }
            float hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(.1031,.1030,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float ridge(float x)
            {
                return lerp(hash(floor(x)),hash(floor(x)+1),frac(x));
            }
            half4 Frag(Output i) : SV_Target
            {
                if(i.color.a > .5) return half4(i.color.rgb,1);
                float2 p = floor(i.plane * 18) / 18;
                // Keep only the old horizon silhouettes; the camera renders Opal Meridian behind them.
                float peak = 3.45 + 1.9*ridge(p.x*.36+11) + .55*ridge(p.x*1.7);
                float lineY = 1.55 + 1.6*ridge(p.x*.38+42);
                float x = p.x*1.3;
                float fir = (1-abs(frac(x)-.5)*2)*(.4+hash(floor(x)));
                clip(max(peak,lineY+fir)-p.y);
                float3 col=lerp(float3(.24,.32,.42),float3(.075,.13,.24),smoothstep(2,5.4,p.y));
                if(p.y<lineY+fir) col=lerp(float3(.077,.20,.22),float3(.018,.066,.105),smoothstep(1,3.8,p.y));
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}
