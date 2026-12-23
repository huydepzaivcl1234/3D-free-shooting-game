Shader "JustSurvival/Menu/MosswoodLights"
{
    Properties { _Clock("Menu clock",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Clock;
                float4 _Feet;
            CBUFFER_END
            struct Input { float3 pos:POSITION; float4 tint:COLOR; float4 data:TEXCOORD0; };
            struct Output { float4 pos:SV_POSITION; half3 tint:COLOR; float3 uv:TEXCOORD0; };
            Output Vert(Input v)
            {
                Output o;
                float t = _Clock+v.data.z;
                float drift = v.data.w;
                if(drift==2)
                {
                    float s,c; sincos(_Feet.w,s,c);
                    v.pos.xz=_Feet.xy+mul(float2x2(c,s,-s,c),v.pos.xz)*_Feet.z;
                    v.pos.y=.026;
                    o.pos=TransformObjectToHClip(v.pos);
                    o.tint=0; o.uv=float3(v.data.xy,2);
                    return o;
                }
                if(drift==3)
                {
                    o.pos=TransformObjectToHClip(v.pos);
                    o.tint=v.tint.rgb; o.uv=float3(v.data.xy,3);
                    return o;
                }
                v.pos.xy += float2(.32*sin(t*.77),.19*sin(t*1.12))*drift;
                o.pos=TransformObjectToHClip(v.pos);
                o.tint=v.tint.rgb*(.68+.32*sin(2*t));
                o.uv=float3(v.data.xy,v.tint.a);
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                float2 p=i.uv.xy;
                if(i.uv.z>2.5)
                {
                    float y=p.y+.14*sin(p.x*12+_Clock*.21)+.08*sin(p.x*23-_Clock*.17);
                    float f=saturate(1-y*y)*saturate(1-p.x*p.x);
                    return half4(i.tint*f*f,f*f*.19);
                }
                if(i.uv.z>1.5)
                {
                    float2 d=(abs(p)-float2(.265,0))*float2(3.7,2.2);
                    float a=.46*saturate(1-dot(p,p))+.47*saturate(1-dot(d,d));
                    return half4(.002,.004,.008,a);
                }
                float r = length(i.uv.xy);
                float glow = pow(saturate(1-r),3)*.37;
                return half4(i.tint*(glow+2*step(r,i.uv.z*.12)),0);
            }
            ENDHLSL
        }
    }
}
