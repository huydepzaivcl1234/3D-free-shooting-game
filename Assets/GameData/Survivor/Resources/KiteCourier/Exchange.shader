Shader "Just Survival/Kite Exchange"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varying
            {
                float4 position:SV_POSITION;
                float3 local:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half3 tint:COLOR;
                float finish:TEXCOORD2;
            };
            Varying vert(float4 p:POSITION, half3 normal:NORMAL, half4 color:COLOR, float2 uv:TEXCOORD0)
            {
                Varying o;
                o.position=TransformObjectToHClip(p.xyz);
                o.local=p.xyz;
                o.normal=normal;
                o.tint=color.rgb;
                o.finish=uv.x;
                return o;
            }
            float grain(float2 p)
            {
                float3 a=frac(p.xyx*float3(.1031,.1030,.0973));
                a+=dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            half4 frag(Varying i):SV_Target
            {
                float3 p=i.local;
                half3 c=i.tint;
                half3 n=i.normal;
                float2 plane=p.xy+p.z*float2(.33,.54);
                float speck=grain(floor(plane*.6));
                float brush=grain(floor(plane*float2(.065,.8)));
                // Finish IDs are baked from the Forma material names.
                if(round(i.finish)==1)
                    return half4(c*(1.36+.12*sin(_Time.y*1.6)),1);
                if(round(i.finish)==2)
                {
                    float2 d=float2((frac(p.x/303+.5)-.5)*1.58,frac((p.y-161)/272)-1);
                    float pool=saturate(1-dot(d,d));
                    float edge=saturate((445-abs(p.x))*.013);
                    float perforation=step(length(frac(p.xy/13)-.5),.115);
                    c=(c*.85+pool*pool*half3(.145,.114,.074))*(.45+.55*edge);
                    c*=.92+.13*speck-.27*perforation;
                }
                else if(round(i.finish)==3)
                {
                    c+=half3(.015,.045,.044)*saturate((p.y-757)/78);
                    c+=half3(.015,.035,.042)*step(.79,frac((p.x+p.y*.68)/163));
                    c*=.88+.12*sin(p.y*1.36);
                }
                else
                {
                    float shade=saturate(dot(n,half3(-.43,.73,-.55)));
                    float edge=pow(saturate(dot(n,half3(-.2,.48,-.86))),12);
                    float depth=saturate((p.z+145)/215);
                    float pearl=saturate(1-abs(p.x+p.y*.24-12)/650);
                    c*=.40+.91*shade;
                    c*=.78+.21*depth+.10*pearl;
                    c*=.89+.13*speck+.1*brush;
                    c+=half3(.16,.15,.12)*edge;
                    if(brush>.974 && speck>.55)c+=.035;
                    if(brush<.021)c*=.57;
                }
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
