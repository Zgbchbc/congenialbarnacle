// =============================================================================
// SH_Beam_Needle — луч «Иглы» (unity-design-vfx.md §7, §10.3).
// ОДИН шейдер — ДВА материала из пула на стрелка:
//   MAT_Beam_Needle_Core  : _Core = 1, Blend = Additive (SrcAlpha, One)
//   MAT_Beam_Needle_Shell : _Core = 0, Blend = Additive (фиолетовая оболочка
//                           днём читается поверх светлого фона лучше alpha)
// Геометрия: два вложенных цилиндра из пула, UV.y: 0 = линза (дуло), 1 = цель.
// _Charge 0..1 дёргает WeaponController «Иглы»: заряд линии +10%/с до +30%
// сверх базы — здесь _Charge уже НОРМАЛИЗОВАН (0 = база, 1 = макс. заряд):
// он толстит оболочку (через fresnel-степень и alpha) и ускоряет прокрутку
// шума; физическую толщину меша дополнительно масштабирует код (README §3).
// =============================================================================
Shader "LastFrontier/VFX/SH_Beam_Needle"
{
    Properties
    {
        _Color   ("Shell Color", Color) = (0.541,0.353,0.784,1)  // #8A5AC8
        _Core    ("Is Core (1) / Shell (0)", Float) = 0
        _Charge  ("Charge 0..1 (C# / MPB)", Range(0,1)) = 0
        _Fade    ("Global Fade (pool in/out, C#)", Range(0,1)) = 1
        _NoiseScale ("Noise Scale along beam", Float) = 6.0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Beam"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BodyStatusCommon.hlsl" // BSC_Noise3

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Core, _Charge, _Fade, _NoiseScale;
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

            half4 Frag(Varyings IN) : SV_Target
            {
                float v = IN.uv.y;                       // 0 линза → 1 цель
                float along = 1.0 - v;                   // плотность у линзы выше
                // Прокрутка шума вдоль луча: скорость растёт с зарядом (0.6 → 2.2 ед/с).
                float scroll = _Time.y * (0.6 + 1.6 * _Charge);
                float noise = BSC_Noise3(float3(IN.objPos.x * 2.0, IN.objPos.y * 2.0, v * _NoiseScale - scroll));
                float flicker = 0.82 + 0.28 * noise;     // живое дрожание, не ровная труба

                float3 N = normalize(IN.normalWS);
                float3 V = normalize(IN.viewDirWS);
                float fres = pow(1.0 - abs(dot(N, V)), 1.6);

                float3 col; float alpha;
                if (_Core > 0.5)
                {
                    // ЯДРО: белое, аддитивное, градиент плотнее у линзы, центр ярче кромки.
                    float center = pow(abs(dot(N, V)), 1.5);
                    col = half3(1.0, 0.98, 1.0);
                    alpha = (0.25 + 0.75 * along) * (0.35 + 0.65 * center) * flicker;
                }
                else
                {
                    // ОБОЛОЧКА: fresnel — кромки плотнее центра; заряд = ярче и «толще»
                    // (степень fresnel падает → свечение шире от кромки к центру).
                    float p = lerp(2.2, 1.1, _Charge);
                    float shell = pow(1.0 - abs(dot(N, V)), p);
                    col = _Color.rgb * (1.0 + 0.6 * _Charge);
                    alpha = shell * (0.35 + 0.45 * along) * (0.55 + 0.65 * _Charge) * flicker;
                }
                return half4(col, alpha * _Fade);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
