// =============================================================================
// SH_Cone_Spot — «мягкий объём» прожекторов Танцора (unity-design-vfx.md §10.3).
// Меш-конус из пула: вершина (UV.y=0) — у корпуса прожектора, основание
// (UV.y=1) — на зоне удара. Два прохода в одном материале: BackSide (дальняя
// стенка, alpha ×0.55) + FrontSide — дешёвая имитация толщины объёма.
// Alpha: fresnel (кромка плотнее центра) × затухание к земле × шум пыли,
// прокручивающийся ВНИЗ вдоль конуса. Цвет и фазу дёргает визуальный слой
// арены по событиям DancerBoss.TelegraphZone / ZoneStrike (README §2):
//   телеграф: _SpotColor = #FFF2CC, _Phase = 0 (пульс 4 Гц ±15%)
//   удар:     _SpotColor = цвет спота, _Phase = 1, _Intensity пик → спад.
// Blending — Normal (не additive): днём аддитив на светлом фоне не виден,
// а телеграф обязан читаться. Глубину не пишем, тест глубины — включён.
// =============================================================================
Shader "LastFrontier/VFX/SH_Cone_Spot"
{
    Properties
    {
        _SpotColor ("Spot Color (C# / MPB)", Color) = (1.0,0.949,0.8,1) // #FFF2CC
        _Intensity ("Intensity (C# / MPB)", Range(0,2)) = 1
        _Phase     ("Phase 0 telegraph / 1 strike (C#)", Float) = 0
        _Fade      ("Global Fade (C#)", Range(0,1)) = 1
        _DustSpeed ("Dust Scroll Speed", Float) = 0.35
        _DustScale ("Dust Noise Scale", Float) = 3.0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "BodyStatusCommon.hlsl" // BSC_Noise3

        CBUFFER_START(UnityPerMaterial)
            float4 _SpotColor;
            float _Intensity, _Phase, _Fade, _DustSpeed, _DustScale;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 viewDirWS : TEXCOORD2; float3 objPos : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };

        Varyings Vert(Attributes IN)
        {
            Varyings OUT;
            UNITY_SETUP_INSTANCE_ID(IN);
            UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
            VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
            OUT.positionCS = pos.positionCS;
            OUT.uv = IN.uv;
            OUT.normalWS = GetVertexNormalInputs(IN.normalOS).normalWS;
            OUT.viewDirWS = GetWorldSpaceViewDir(pos.positionWS);
            OUT.objPos = IN.positionOS.xyz;
            return OUT;
        }

        half4 ConeFrag(Varyings IN, float sideMul)
        {
            float v = IN.uv.y;                        // 0 вершина → 1 земля
            float3 N = normalize(IN.normalWS);
            float3 V = normalize(IN.viewDirWS);
            // Кромка плотнее центра: у силуэта конуса путь луча сквозь «объём» длиннее.
            float fres = pow(1.0 - abs(dot(N, V)), 1.35);
            // Затухание к земле: у источника плотнее, у зоны — мягкий край.
            float grad = lerp(1.0, 0.38, v);
            // Пыль внутри луча: шум едет вниз (v растёт к земле → вычитаем время).
            float dust = BSC_Noise3(float3(IN.objPos.x * _DustScale, v * 4.0 - _Time.y * _DustSpeed, IN.objPos.z * _DustScale));
            float dustMul = 0.75 + 0.5 * dust;
            // Телеграф пульсирует 4 Гц ±15%; удар — ровный пик.
            float pulse = _Phase < 0.5 ? (1.0 + 0.15 * sin(_Time.y * 25.13)) : 1.0;
            float a = fres * grad * dustMul * pulse * _Intensity * _Fade;
            a *= _Phase < 0.5 ? 0.55 : 0.85;          // удар плотнее телеграфа
            return half4(_SpotColor.rgb, saturate(a) * sideMul);
        }
        ENDHLSL

        Pass
        {
            Name "ConeBack"
            Cull Front                                // дальняя стенка
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBack
            #pragma multi_compile_instancing
            half4 FragBack(Varyings IN) : SV_Target { return ConeFrag(IN, 0.55); }
            ENDHLSL
        }
        Pass
        {
            Name "ConeFront"
            Cull Back                                 // ближняя стенка
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragFront
            #pragma multi_compile_instancing
            half4 FragFront(Varyings IN) : SV_Target { return ConeFrag(IN, 1.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
