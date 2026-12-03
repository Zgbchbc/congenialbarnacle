// =============================================================================
// SH_Body_Status — HLSL-фолбэк единого шейдера тела (зомби/боссы/Гигант).
// ОСНОВНАЯ реализация — Shader Graph на Lit-шаблоне (структура по нодам —
// README.md §1); этот .shader — равноценный по параметрам и маскам вариант
// ручным HLSL: один направленный свет + ambient SH, без Additional Lights —
// для самых слабых устройств и для отладки масок без графа.
// Параметры статусов — ТЕ ЖЕ имена, что у графа: C#-драйвер (BodyStatusView)
// пишет их через MaterialPropertyBlock и не знает, какой вариант на модели.
// Источник смыслов: unity-design-vfx.md §3.2, §9, §10.1, §10.2.
// =============================================================================
Shader "LastFrontier/VFX/SH_Body_Status"
{
    Properties
    {
        _BaseMap        ("Base Map", 2D) = "white" {}
        _BaseColor      ("Base Color", Color) = (1,1,1,1)
        _BumpMap        ("Normal Map", 2D) = "bump" {}
        _BumpScale      ("Normal Scale", Float) = 1.0
        _Smoothness     ("Smoothness", Range(0,1)) = 0.35
        _BodyHeight     ("Body Height (m, for HNorm)", Float) = 2.0

        [Header(Status (driven by CSharp via MaterialPropertyBlock))]
        _HitFlash       ("Hit Flash 0..1", Range(0,1)) = 0
        _HitFlashStrength("Hit Flash Strength (0.35 crowd / 0.25 boss)", Float) = 0.35
        _Frost          ("Frost 0..1", Range(0,1)) = 0
        _FrostSeed      ("Frost Seed (per instance)", Float) = 0
        _Poison         ("Poison 0..1", Range(0,1)) = 0
        _Char           ("Char 0..1", Range(0,1)) = 0
        _Dissolve       ("Dissolve 0..1", Range(0,1)) = 0
        _FrostColorA    ("Frost Light", Color) = (0.875,0.957,1.0,1)   // #DFF4FF
        _FrostColorB    ("Frost Deep",  Color) = (0.659,0.800,0.878,1) // #A8CCE0
        _PoisonColor    ("Poison",      Color) = (0.604,0.784,0.227,1) // #9AC83A
        _CharColor      ("Char",        Color) = (0.180,0.165,0.149,1) // #2E2A26
        _DissolveEdgeColor("Dissolve Edge (ash)", Color) = (0.431,0.416,0.369,1) // #6E6A5E
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "BodyStatusCommon.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float  _BumpScale, _Smoothness, _BodyHeight;
            float  _HitFlash, _HitFlashStrength, _Frost, _FrostSeed;
            float  _Poison, _Char, _Dissolve;
            float4 _FrostColorA, _FrostColorB, _PoisonColor, _CharColor, _DissolveEdgeColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);  SAMPLER(sampler_BumpMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float3 objPos     : TEXCOORD2;
            float3 objNormal  : TEXCOORD3;
            float3 normalWS   : TEXCOORD4;
            float3 tangentWS  : TEXCOORD5;
            float3 bitangentWS: TEXCOORD6;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Varyings StatusVert(Attributes IN)
        {
            Varyings OUT;
            UNITY_SETUP_INSTANCE_ID(IN);
            UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
            VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
            VertexNormalInputs   nrm = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
            OUT.positionCS = pos.positionCS;
            OUT.positionWS = pos.positionWS;
            OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
            OUT.objPos = IN.positionOS.xyz;
            OUT.objNormal = IN.normalOS;
            OUT.normalWS = nrm.normalWS;
            OUT.tangentWS = nrm.tangentWS;
            OUT.bitangentWS = nrm.bitangentWS;
            return OUT;
        }

        // Единая точка расчёта масок: используется и Forward, и Shadow/Depth,
        // чтобы тень и глубина растворялись синхронно с видимым телом.
        void ComputeMasks(Varyings IN, out float frostM, out float poisonM,
                          out float charM, out float disClip, out float disEdge)
        {
            float hNorm = saturate(IN.objPos.y / max(_BodyHeight, 0.01));
            BSC_StatusMasks(IN.objPos, normalize(IN.objNormal), hNorm,
                            _Frost, _FrostSeed, _Poison, _Char, _Dissolve,
                            frostM, poisonM, charM, disClip, disEdge);
        }
        ENDHLSL

        // ------------------------------------------------------------- Forward
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex StatusVert
            #pragma fragment StatusFrag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 StatusFrag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float frostM, poisonM, charM, disClip, disEdge;
                ComputeMasks(IN, frostM, poisonM, charM, disClip, disEdge);
                if (_Dissolve > 0.001) clip(disClip);          // прах: фрагмент уходит

                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half  alpha  = baseSample.a * _BaseColor.a;

                float3x3 tbn = float3x3(normalize(IN.tangentWS), normalize(IN.bitangentWS), normalize(IN.normalWS));
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                half3 N = normalize(mul(nTS, tbn));
                half3 V = GetWorldSpaceNormalizeViewDir(IN.positionWS);

                // --- статусные перекраски (порядок спеки: иней поверх всего) ---
                half smoothness = _Smoothness;
                albedo = lerp(albedo, _CharColor.rgb, charM * 0.92);            // обугливание
                smoothness = lerp(smoothness, 0.08, charM);
                albedo = lerp(albedo, _PoisonColor.rgb * (0.75 + 0.25 * albedo), poisonM * 0.85); // потёки яда
                half3 frostCol = lerp(_FrostColorB.rgb, _FrostColorA.rgb, saturate(N.y * 0.5 + 0.5));
                albedo = lerp(albedo, frostCol, frostM);                        // иней/корка
                smoothness = lerp(smoothness, 0.75, frostM);                    // лёд блестит (rough 0.25)

                // --- свет: главный направленный + SH-ambient (Forward, 1 свет) ---
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = saturate(dot(N, mainLight.direction));
                half3 lit = albedo * (SampleSH(N) + mainLight.color * (ndl * mainLight.shadowAttenuation));
                // дешёвый fresnel-ободок инея: кромки ледяной корки светлее
                half fres = pow(1.0 - saturate(dot(N, V)), 2.0);
                lit += frostCol * (fres * frostM * 0.25);

                // --- эмиссив: кромка праха + хит-флэш (поверх всего) ---
                half3 emissive = _DissolveEdgeColor.rgb * (disEdge * 0.55);     // тусклый пепел, не магия
                emissive += half3(1,1,1) * (_HitFlash * _HitFlashStrength);     // §3.2: #FFF × 0.35 / 0.25
                lit += emissive;

                lit = MixFog(lit, ComputeFogFactor(IN.positionCS.z)); // туман сцены 34/95 — как у всех
                return half4(lit, alpha);
            }
            ENDHLSL
        }

        // -------------------------------------------------------- ShadowCaster
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex StatusVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            void ShadowFrag(Varyings IN)
            {
                float f, p, c, dc, de;
                ComputeMasks(IN, f, p, c, dc, de);
                if (_Dissolve > 0.001) clip(dc);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------- DepthOnly
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex StatusVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            void ShadowFrag(Varyings IN)
            {
                float f, p, c, dc, de;
                ComputeMasks(IN, f, p, c, dc, de);
                if (_Dissolve > 0.001) clip(dc);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
