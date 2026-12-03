// =============================================================================
// SH_Puddle_Electric — вода и лужи под напряжением, арена Фазана
// (unity-design-vfx.md §8.3, §18; механика — FazanBoss.ElectrifiedPuddle).
// Плоский диск-меш на земле, UV — полярные из центра (uv*2-1 = радиальный XY).
// Слои: тёмная вода с бегущей рябью и бликом солнца → дуговые нити #57C8E8
// (риджевый шум, порог зависит от заряда) → светящаяся кромка-контур зоны.
// Состояния дёргает ElectrifiedPuddle через MPB (README §4):
//   _Charge 0     — обычная лужа: рябь и блик, дуг нет.
//   _Charge 0..1  — телеграф 0.8 с: редкие нити, кромка нарастает (код крутит).
//   _Charge 1     — под напряжением: плотные дуги, мерцание, кромка полная.
//   _FlickerSeed  — индивидуальный сдвиг фазы мерцания на лужу.
// =============================================================================
Shader "LastFrontier/VFX/SH_Puddle_Electric"
{
    Properties
    {
        _WaterColor  ("Water Color", Color) = (0.13,0.17,0.19,1)
        _ArcColor    ("Arc Color", Color) = (0.341,0.784,0.910,1)   // #57C8E8
        _Charge      ("Charge 0..1 (C# / MPB)", Range(0,1)) = 0
        _FlickerSeed ("Flicker Seed (C# / MPB)", Float) = 0
        _Fade        ("Global Fade (C#)", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Name "Puddle"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BodyStatusCommon.hlsl" // BSC_Noise3 / BSC_Fbm3

            CBUFFER_START(UnityPerMaterial)
                float4 _WaterColor, _ArcColor;
                float _Charge, _FlickerSeed, _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float2 c = IN.uv * 2.0 - 1.0;             // -1..1, центр лужи = 0
                float r = length(c);
                float disc = 1.0 - smoothstep(0.86, 1.0, r);   // мягкий край диска

                // Рябь: два бегущих шума → псевдонормаль для блика.
                float t = _Time.y;
                float rip1 = BSC_Noise3(float3(IN.positionWS.x * 3.0 + t * 0.35, 0.0, IN.positionWS.z * 3.0 - t * 0.22));
                float rip2 = BSC_Noise3(float3(IN.positionWS.x * 7.0 - t * 0.5, 5.0, IN.positionWS.z * 7.0 + t * 0.4));
                float3 N = normalize(float3((rip1 - 0.5) * 0.55, 1.0, (rip2 - 0.5) * 0.55));
                Light sun = GetMainLight();
                float3 V = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float3 H = normalize(sun.direction + V);
                float spec = pow(saturate(dot(N, H)), 60.0) * 0.6;        // блик солнца на воде
                float fres = pow(1.0 - saturate(dot(float3(0,1,0), V)), 2.0);
                float3 water = _WaterColor.rgb * (0.8 + 0.35 * rip1) + spec + fres * 0.12;

                // Дуговые нити: риджевый шум (1-|2n-1|) даёт тонкие ветвящиеся линии;
                // порог падает с зарядом: телеграф — редкие нити, полная — плотная сеть.
                float ridge = 1.0 - abs(BSC_Fbm3(float3(IN.positionWS.x * 2.6, t * 1.7 + _FlickerSeed * 13.0, IN.positionWS.z * 2.6)) * 2.0 - 1.0);
                float arcThresh = lerp(1.01, 0.86, _Charge);              // при 0 дуг нет вовсе
                float arcs = smoothstep(arcThresh, arcThresh + 0.05, ridge);
                // Мерцание разрядов: быстрый шум по времени, у каждой лужи своя фаза.
                float flick = 0.55 + 0.45 * BSC_Noise3(float3(_FlickerSeed * 31.0, t * 9.0, 0.0));
                float3 arcCol = _ArcColor.rgb * arcs * flick * _Charge * 2.2;

                // Кромка-контур зоны (телеграф читается контуром, не заливкой — §10.4).
                float rim = smoothstep(0.78, 0.9, r) * (1.0 - smoothstep(0.93, 1.0, r));
                float3 rimCol = _ArcColor.rgb * rim * _Charge * (0.7 + 0.3 * sin(t * 12.0 + _FlickerSeed * 40.0));

                float3 col = water + arcCol + rimCol;
                float alpha = disc * (0.82 + 0.18 * fres) * _Fade;
                alpha = max(alpha, saturate(arcs * _Charge) * disc * _Fade); // дуги видны и на просвет
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
