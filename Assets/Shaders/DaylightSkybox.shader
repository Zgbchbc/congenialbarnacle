// «Последний рубеж» — дневной градиентный скайбокс (художник по свету).
//
// Канон: unity-art-direction.md §2.1 + unity-textures-design-daylight.md §2.1.
// Четырёхстопный градиент неба дня, солнечный диск ВЫКЛЮЧЕН (солнце даёт свет,
// не картинку). Горизонт сшит с цветом тумана города #C3D5E4 на высоте ~8°,
// поэтому дальний план растворяется в небе без шва («правило одного фона»).
//
// Цвета свойств хранятся в ЛИНЕЙНОМ пространстве (проект — Linear):
// LightingSetup.cs выставляет их из hex через Color.linear. Значения по
// умолчанию ниже — те же hex, пересчитанные в linear вручную:
//   Zenith  #5E9BD6 -> (0.112, 0.328, 0.672)
//   Mid     #8FB9DF -> (0.275, 0.484, 0.739)
//   Low     #C3D5E4 -> (0.546, 0.666, 0.776)  == fog города
//   Horizon #CFE0EC -> (0.625, 0.745, 0.838)
Shader "LastFrontier/Skybox/Daylight Gradient"
{
    Properties
    {
        _ZenithColor  ("Zenith (90 deg)",  Color) = (0.112, 0.328, 0.672, 1)
        _MidColor     ("Mid (35 deg)",     Color) = (0.275, 0.484, 0.739, 1)
        _LowColor     ("Low (8 deg, fog)", Color) = (0.546, 0.666, 0.776, 1)
        _HorizonColor ("Horizon (0 deg)",  Color) = (0.625, 0.745, 0.838, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            float4 _ZenithColor;
            float4 _MidColor;
            float4 _LowColor;
            float4 _HorizonColor;

            v2f vert(appdata v)
            {
                v2f o;
                // Скайбокс-меш центрирован на камере: object-space позиция = направление.
                o.dir = v.vertex.xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float y = normalize(i.dir).y; // sin(угла над горизонтом)

                // Стопы по высоте: 0° horizon, ~8° low (sin=0.139), ~35° mid (sin=0.574), 90° zenith.
                float4 col = _HorizonColor;
                col = lerp(col, _LowColor,     smoothstep(0.0,   0.139, y));
                col = lerp(col, _MidColor,     smoothstep(0.139, 0.574, y));
                col = lerp(col, _ZenithColor,  smoothstep(0.574, 1.0,   y));
                // Под горизонтом — та же дымка, чуть глуше: жёсткой линии при наклоне камеры нет.
                col = lerp(col, _LowColor * 0.92, smoothstep(0.0, -0.25, y));
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}
