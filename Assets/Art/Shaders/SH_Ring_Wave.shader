// =============================================================================
// SH_Ring_Wave — кольцо ударной волны и контуры зон-телеграфов
// (unity-design-vfx.md §4, §10.4). Плоское кольцо из пула зон: UV.x — радиальная
// координата меша (0 = внутренний край, 1 = внешний), рост — scale из кода,
// растворение кромки — _Progress шумом к концу жизни.
// Режимы одним параметром _Pulse:
//   0 — ударная волна: тёмное #4A4D50 кольцо (днём тёмное видно лучше светлого).
//   1 — телеграф зоны: пульс кромки sin 4 Гц ±15% alpha, заливка ≤ 0.18 —
//       зона читается КОНТУРОМ, не заливкой.
// _Progress и _Pulse дёргает код пула зон/взрывов через MPB (README §5).
// =============================================================================
Shader "LastFrontier/VFX/SH_Ring_Wave"
{
    Properties
    {
        _Color    ("Color", Color) = (0.290,0.302,0.314,1)  // #4A4D50
        _Progress ("Progress 0..1 (C# / MPB)", Range(0,1)) = 0
        _Pulse    ("Pulse Mode 0 wave / 1 telegraph (C#)", Float) = 0
        _Fill     ("Fill Alpha (telegraph <= 0.18)", Range(0,1)) = 0.15
        _Seed     ("Noise Seed (C# / MPB)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+6" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Ring"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BodyStatusCommon.hlsl" // BSC_Noise3

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Progress, _Pulse, _Fill, _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 objPos : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = GetVertexPositionInputs(IN.positionOS.xyz).positionCS;
                OUT.uv = IN.uv;
                OUT.objPos = IN.positionOS.xyz;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float x = IN.uv.x;                        // 0 внутр. край → 1 внешн.
                float ang = atan2(IN.objPos.z, IN.objPos.x);
                float noise = BSC_Noise3(float3(cos(ang) * 3.0 + _Seed, sin(ang) * 3.0, _Seed));
                float alpha;
                if (_Pulse > 0.5)
                {
                    // Телеграф: контур у внешнего края + слабая заливка, пульс 4 Гц.
                    float contour = smoothstep(0.72, 0.97, x);
                    float pulse = 1.0 + 0.15 * sin(_Time.y * 25.13 + _Seed * 20.0);
                    alpha = (contour * 0.75 + _Fill) * pulse;
                    alpha *= 1.0 - _Progress * 0.35;      // к удару контур чуть бледнеет — удар даёт вспышка
                }
                else
                {
                    // Волна: профиль-горб по радиусу, к концу жизни кромку ест шум.
                    float band = sin(x * 3.14159);
                    float eat = smoothstep(_Progress * 1.2 - 0.25, _Progress * 1.2 + 0.25, noise + band * 0.55);
                    alpha = band * 0.45 * (1.0 - _Progress) * eat + band * 0.2 * (1.0 - _Progress);
                }
                return half4(_Color.rgb, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
