Shader "Just Survival/ImpactSpark"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 pos:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            Varyings vert(float3 p:POSITION, half4 color:COLOR, float2 uv:TEXCOORD0)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(p);
                o.color = color;
                o.uv = uv;
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half2 d = abs(i.uv*2-1);
                half a = saturate(1-d.x-d.y);
                return half4(i.color.rgb * (1.3h + a),i.color.a * saturate(a*4));
            }
            ENDHLSL
        }
    }
}
