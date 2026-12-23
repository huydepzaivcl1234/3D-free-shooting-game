Shader "Survivor/Shrines/Magnetic Field"
{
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
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Input { float3 pos:POSITION; float4 data:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; half3 uv:TEXCOORD0; };
   Output Vert(Input v)
   {
       UNITY_SETUP_INSTANCE_ID(v);
       Output o;
       float t=_Time.y;
       o.uv=v.data.xyz;
       if(v.data.z>=3)
       {
           float s,c; sincos(t*.61,s,c);
           v.pos.xz=mul(float2x2(c,-s,s,c),v.pos.xz);
           v.pos.y+=.049*sin(t*2+v.data.w);
           float3 p=TransformWorldToView(TransformObjectToWorld(v.pos));
           p.xy+=v.data.xy*float2(.041,.049)*length(TransformObjectToWorldDir(float3(1,0,0),false));
           o.pos=TransformWViewToHClip(p);
       }
       else
       {
           if(v.data.z>0)
               v.pos.y+=.034*sin(floor(t*14)+v.pos.x*31+v.data.z*3);
           o.pos=TransformObjectToHClip(v.pos);
       }
       return o;
   }
   half4 Frag(Output i):SV_Target
   {
       half2 p=i.uv.xy;
       half m=i.uv.z;
       if(m>=3)
       {
           half r=m==3?length(p):abs(p.x)+abs(p.y);
           clip(.99-r);
           half3 col=m==3?half3(1.35,.65,.04):half3(.03,.94,1.42);
           return half4(col*(.72+.45*step(.0,p.y-p.x)+.4*step(.74,r)),1);
       }
       half d=abs(p.x);
       half3 col=m==2?half3(.75,.15,1.5):half3(.04,.94,1.6);
       if(m==0){col=lerp(col,half3(.76,.14,1),step(0,p.x)); d=abs(d-.32);}
       return half4(col*(.37*pow(saturate(1-d),3)+1.55*step(d,.095)),0);
   }
   ENDHLSL
  }
 }
}
