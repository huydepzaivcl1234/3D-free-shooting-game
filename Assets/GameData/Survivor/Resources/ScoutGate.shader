Shader "JustSurvival/ScoutGate" {
 SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline"}
 Pass {
 Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 float _Clock, _Open;
 struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
 V vert(float3 p:POSITION,float2 uv:TEXCOORD0){
 V o;o.pos=TransformObjectToHClip(p);o.uv=uv;return o;
 }
 float hash(float2 p){float3 v=frac(p.xyx*float3(.1031,.11369,.13787));v+=dot(v,v.yzx+19.19);return frac((v.x+v.y)*v.z);}
 float noise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
 return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
 float4 frag(V v):SV_Target {
 float t=_Clock,k=_Open;
 float3 cyan=float3(.05,.89,1);
 float2 q=(v.uv-.5)*6;
 float2 b=q+float2(0,1.37*(1-k));
 float r=length(b),d=r/max(.035,k);
 float a=atan2(b.y,b.x+.00001)+.24*t;
 float2 w=float2(cos(a+d*2),sin(a+d*2))*d;
 float f=noise(w*4+t*.65)+.5*noise(w*12-t*.6);
 float whirl=sin(a*7-d*16+f*6+t*3);
 float heat=saturate(.31+.38*f+.17*whirl);
 float3 c=lerp(float3(.001,.018,.049),float3(.002,.67,.88),heat*heat);
 c+=cyan*pow(saturate(d*.76),5)+float3(.6,1,1)*pow(saturate(1-d*.83),4);
 float ring=abs(d-1.42);
 float2 tile=float2(frac(a*3.183099)-.5,(d-1.42)*3);
 float2 g=abs(tile);
 float rune=min(max(abs(g.x-.15),g.y-.25),max(abs(g.x+g.y-.2),g.x-.16));
 if(frac(floor(a*3.183099)*.37)<.5)rune=min(max(abs(g.y-g.x*1.25),g.x-.18),max(abs(tile.x),g.y-.25));
 float band=1-smoothstep(.114,.129,ring);
 float3 stone=float3(.016,.05,.077)*(.45+f)*(1-smoothstep(.43,.48,g.x));
 stone+=cyan*(1-smoothstep(.018,.043,rune))+.25*cyan*exp(-15*abs(rune));
 c=lerp(c,stone,band);
 c+=float3(.43,1,1)*exp(-86*abs(ring-.135));
 c+=cyan*exp(-90*abs(d-1.18-.055*sin(5*a+t*5)-.15*f));
 float alpha=(1-smoothstep(1.54,1.75,d))*smoothstep(0,.17,k);
 float2 s=q*4; s.y-=t*2.6;
 float id=hash(floor(s));
 float spark=pow(saturate(1-2*length(frac(s)-.5)),10)*step(.69,id);
 spark*=saturate(1-length(b)*.38)*smoothstep(0,.5,t)*(1-smoothstep(8,9.3,t));
 c+=cyan*exp(-75*abs(d-1.7+.21*f))*smoothstep(6.7,7.2,t);
 return float4(c+cyan*spark*6,saturate(alpha+spark*5));
 }
 ENDHLSL
 }
 }
}
