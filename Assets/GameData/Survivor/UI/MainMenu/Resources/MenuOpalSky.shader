Shader "JustSurvival/Menu/Opal Sky"
{
    Properties
    {
        _Tint ("Sky tint", Color) = (.5,.5,.5,1)
        _Exposure ("Exposure", Range(0, 4)) = 1
        [NoScaleOffset] _Tex ("Opal Meridian cubemap", Cube) = "" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            samplerCUBE _Tex;
            half4 _Tex_HDR;
            half4 _Tint;
            half _Exposure;
            struct Input { float4 position : POSITION; };
            struct Output { float4 positionCS : SV_POSITION; float3 ray : TEXCOORD0; };
            Output Vert(Input v)
            {
                Output o;
                o.positionCS = UnityObjectToClipPos(v.position);
                o.ray = v.position.xyz;
                return o;
            }
            half4 Frag(Output i) : SV_Target
            {
                // Reframe only the backdrop so the actual in-game skies read above this low-angle menu camera.
                float3 p = normalize(i.ray * float3(1.38, 1.38, 1));
                const float tilt = 17 * UNITY_PI / 180;
                const float pan = 42 * UNITY_PI / 180;
                p.yz = float2(p.y * cos(tilt) + p.z * sin(tilt), p.z * cos(tilt) - p.y * sin(tilt));
                p.xz = float2(p.x * cos(pan) + p.z * sin(pan), p.z * cos(pan) - p.x * sin(pan));
                half3 sky = DecodeHDR(texCUBE(_Tex,p), _Tex_HDR);
                return half4(sky * _Tint.rgb * unity_ColorSpaceDouble.rgb * _Exposure,1);
            }
            ENDCG
        }
    }
}