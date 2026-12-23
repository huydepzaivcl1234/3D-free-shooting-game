Shader "Just Survival/Kite Cabinet"
{
    Properties {
        _Wheel ("Rotor",Float) = 0
        _Shine ("Reflection",Float) = 0
        _Masonry ("Mosswood slate",2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Masonry); SAMPLER(sampler_Masonry);
            CBUFFER_START(UnityPerMaterial)
            float _Wheel, _Shine;
            CBUFFER_END
            struct Varying { float4 pos:SV_POSITION; half3 color:COLOR; float3 local:TEXCOORD0; };
            Varying vert(float4 at:POSITION, half4 tint:COLOR)
            {
                Varying o;
                o.pos=TransformObjectToHClip(at.xyz);
                o.color=tint.rgb;
                o.local=at.xyz;
                return o;
            }
            float grain(float2 p)
            {
                float3 h=frac(p.xyx*float3(.1031,.103,.0973));
                h+=dot(h,h.yzx+33.33);
                return frac((h.x+h.y)*h.z);
            }
            half4 frag(Varying i):SV_Target
            {
                float3 p=i.local;
                float2 uv=p.xy+float2(.31,.55)*p.z;
                float2 cell=floor(uv*.52);
                half3 c=i.color;
                // Inset masonry and the pools of light beneath the brass reflectors.
                if(p.z>159 && p.y>165 && abs(p.x)<464)
                {
                    float2 stone=frac(p.xy/float2(530,482))*.78+.11;
                    half3 tile=SAMPLE_TEXTURE2D_LOD(_Masonry,sampler_Masonry,stone,0).rgb;
                    float2 spot=float2((frac(p.x/312+.5)-.5)*2,(p.y-702)/225);
                    float glow=saturate(1-dot(spot,spot));
                    c=tile*half3(.64,1.18,1.38)+half3(.13,.096,.043)*glow*glow;
                }
                else
                {
                    // Pixel-scale pitting and horizontal tool marks on the metal.
                    float n=grain(cell);
                    float mark=grain(floor(cell/float2(6,1)));
                    c*=.83+.22*n+.1*mark;
                    if(mark>.977 && n>.3) c+=.067;
                    if(mark<.025) c*=.58;
                    if(c.r>c.b*1.5) c*=.85+.42*pow(abs(sin(p.x*.029+p.y*.014)),7);
                }
                if(_Wheel>.5)
                {
                    float r=length(p.xy);
                    float2 cut=frac(float2(atan2(p.y,p.x)*2.54648,r/98));
                    half3 tile=SAMPLE_TEXTURE2D_LOD(_Masonry,sampler_Masonry,.13+cut*.74,0).rgb;
                    float brushed=sin(floor(r)*2.32)*.06;
                    c*=.84+brushed+tile*3.4;
                    float band=saturate(1-abs(p.x+p.y*.35-145*sin(_Time.y*7))*.018);
                    c+=_Shine*band*band*half3(.23,.3,.28);
                }
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
