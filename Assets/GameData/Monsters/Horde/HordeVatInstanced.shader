Shader "Survivor/Horde/Indirect"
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
        _UseVat("Use VAT", Float) = 0
        [HideInInspector]_VatWidth("VAT row width", Float) = 0
        [HideInInspector]_VatRows("VAT rows per frame", Float) = 0
        _Cutoff("Alpha cutoff", Range(0,1)) = 0
        [HideInInspector]_GhostWhite("White ghost", Color) = (1,1,1,1)
        [HideInInspector]_GhostBlack("Black ghost", Color) = (.21,.19,.27,1)
        [HideInInspector]_GhostPurple("Purple ghost", Color) = (.62,.35,.94,1)
        [HideInInspector]_GhostRed("Red ghost", Color) = (.96,.26,.26,1)
        [HideInInspector]_GhostGold("Gold ghost", Color) = (1,.8,.25,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_local_fragment _ HORDE_ALPHA_TEST
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawIndexedArgs
            #include "UnityIndirect.cginc"
            struct Instance { float4x4 worldMatrix; float4 pose; };
            StructuredBuffer<Instance> _HordeInstances;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            Texture2D<float4> _VatPositionTex, _VatNormalTex;
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _BaseMap_ST, _EmissionColor;
            float4 _GhostWhite, _GhostBlack, _GhostPurple, _GhostRed, _GhostGold;
            float _Unlit;
            float _UseVat, _Cutoff;
            float _VatWidth, _VatRows;
            CBUFFER_END
            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 vatIndex : TEXCOORD1;
                uint vertex : SV_VertexID;
                uint instance : SV_InstanceID;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half fog : TEXCOORD2;
                nointerpolation half ally : TEXCOORD3;
                nointerpolation half appearance : TEXCOORD4;
                float3 worldPosition : TEXCOORD5;
                nointerpolation half stunned : TEXCOORD6;
            };
            Varyings Vert(Attributes input)
            {
                InitIndirectDrawArgs(0);
                Instance instance = _HordeInstances[GetIndirectInstanceID(input.instance)];
                float3 p = input.position;
                float3 n = input.normal;
                if (_UseVat > 0.5)
                {
                    int3 texel = int3(input.vertex, (int)instance.pose.x, 0);
                    if (_VatWidth > 0)
                    {
                        uint packed = (uint)input.vatIndex.x;
                        uint width = (uint)_VatWidth;
                        texel.xy = int2(packed % width, (uint)texel.y * (uint)_VatRows + packed / width);
                    }
                    p = _VatPositionTex.Load(texel).xyz;
                    n = _VatNormalTex.Load(texel).xyz;
                }

                Varyings output;
                output.worldPosition = mul(instance.worldMatrix, float4(p, 1)).xyz;
                output.positionCS = TransformWorldToHClip(output.worldPosition);
                output.normal = mul((float3x3)instance.worldMatrix, n);
                output.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.ally = instance.pose.y;
                output.appearance = instance.pose.w;
                output.stunned = instance.pose.z;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _Tint;
                #if defined(HORDE_ALPHA_TEST)
                clip(tex.a - _Cutoff);
                #endif
                Light light = GetMainLight();
                half3 normal = normalize(input.normal);
                half diffuse = saturate(dot(normal, light.direction));
                half3 tint = lerp(half3(1, 1, 1), half3(.52, 1, .78), input.ally);
                half3 lit = tex.rgb * tint * lerp(.55 + .45 * diffuse, 1, _Unlit) + _EmissionColor.rgb;
                if (input.appearance >= 2.0h)
                {
                    half3 ghost = input.appearance >= 6.0h ? _GhostGold.rgb : input.appearance >= 5.0h ? _GhostRed.rgb :
                        input.appearance >= 4.0h ? _GhostPurple.rgb : input.appearance >= 3.0h ? _GhostBlack.rgb : _GhostWhite.rgb;
                    lit *= ghost;
                }
                else if (input.appearance > .5h)
                {
                    half edge = 1 - saturate(dot(normal, GetWorldSpaceNormalizeViewDir(input.worldPosition)));
                    lit = lerp(lit, half3(1, .58, .09), .28h) + half3(.95, .55, .1) * edge * edge * .62h;
                }
                lit = lerp(lit, lit * .64h + half3(.24h, .39h, .13h), saturate(input.stunned) * .65h);
                return half4(MixFog(lit, input.fog), tex.a);
            }
            ENDHLSL
        }
    }
}
