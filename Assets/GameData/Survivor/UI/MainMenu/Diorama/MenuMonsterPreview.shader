Shader "Survivor/Menu/Monster Preview"
{
    Properties
    {
        _BaseMap("Albedo", 2D) = "white" {}
        _VatPositionTex("VAT position", 2D) = "black" {}
        _VatNormalTex("VAT normal", 2D) = "black" {}
        _Tint("Tint", Color) = (1,1,1,1)
        _Cull("Cull", Float) = 0
        _ZWrite("ZWrite", Float) = 1
        _SrcBlend("Source blend", Float) = 1
        _DstBlend("Destination blend", Float) = 0
        _Unlit("Unlit", Float) = 0
        [HDR]_EmissionColor("Emission", Color) = (0,0,0,0)
        _Cutoff("Alpha cutoff", Range(0,1)) = 0
        [HideInInspector]_UseVat("Use VAT", Float) = 0
        [HideInInspector]_VatWidth("VAT row width", Float) = 0
        [HideInInspector]_VatRows("VAT rows per frame", Float) = 0
        [HideInInspector]_MenuFrame("Menu frame", Float) = 0
        [HideInInspector]_JawPivot("Jaw pivot", Vector) = (0,0,0,0)
        [HideInInspector]_JawAngle("Jaw angle", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            Texture2D<float4> _VatPositionTex, _VatNormalTex;
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _BaseMap_ST, _EmissionColor, _JawPivot;
            float _Unlit, _Cutoff, _UseVat, _VatWidth, _VatRows, _MenuFrame, _JawAngle;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 vatIndex : TEXCOORD1;
                float4 color : COLOR;
                uint vertex : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                float3 p = input.position;
                float3 n = input.normal;
                if (_UseVat > .5)
                {
                    int3 texel = int3(input.vertex, (int)_MenuFrame, 0);
                    if (_VatWidth > 0)
                    {
                        uint packed = (uint)input.vatIndex.x;
                        uint width = (uint)_VatWidth;
                        texel.xy = int2(packed % width, (uint)texel.y * (uint)_VatRows + packed / width);
                    }
                    p = _VatPositionTex.Load(texel).xyz;
                    n = _VatNormalTex.Load(texel).xyz;
                }
                else if (_JawAngle > 0 && input.color.r > .5)
                {
                    float2 jaw = p.yz - _JawPivot.yz;
                    float s, c;
                    sincos(_JawAngle, s, c);
                    p.yz = float2(c * jaw.x - s * jaw.y, s * jaw.x + c * jaw.y) + _JawPivot.yz;
                    n.yz = float2(c * n.y - s * n.z, s * n.y + c * n.z);
                }

                Varyings output;
                output.positionCS = TransformObjectToHClip(p);
                output.normal = TransformObjectToWorldNormal(n);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _Tint;
                clip(color.a - _Cutoff);
                Light key = GetMainLight();
                half diffuse = saturate(dot(normalize(input.normal), key.direction));
                half3 lit = color.rgb * lerp(.55 + .45 * diffuse, 1, _Unlit) + _EmissionColor.rgb;
                return half4(MixFog(lit, input.fog), color.a);
            }
            ENDHLSL
        }
    }
}

