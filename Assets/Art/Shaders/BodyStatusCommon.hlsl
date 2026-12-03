// =============================================================================
// BodyStatusCommon.hlsl — общие функции статусов тела для «Последнего рубежа».
// Используется ДВУМЯ путями:
//   1) SH_Body_Status.shader (HLSL-фолбэк) — #include напрямую.
//   2) Shader Graph SH_Body_Status — через обёртку BodyStatusCF.hlsl
//      (Custom Function Node, режим File).
// Никаких uniform'ов здесь нет: все параметры приходят аргументами, чтобы один
// и тот же код работал и в графе (свойства графа), и в ручном шейдере.
// =============================================================================
#ifndef LASTFRONTIER_BODY_STATUS_COMMON
#define LASTFRONTIER_BODY_STATUS_COMMON

// --- Детерминированный 3D value-noise ---------------------------------------
// Хеш без текстур: одинаковый результат на всех GPU, ноль сэмплов памяти —
// важно для толпы (до 24 тел в кадре на среднем Android).

float BSC_Hash13(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

// Тринейный value-noise по целочисленной решётке, p — в «метрах шума»
// (масштаб задаёт вызывающий: 3–5 ед. на метр тела — крупные пятна праха).
float BSC_Noise3(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float n000 = BSC_Hash13(i);
    float n100 = BSC_Hash13(i + float3(1, 0, 0));
    float n010 = BSC_Hash13(i + float3(0, 1, 0));
    float n110 = BSC_Hash13(i + float3(1, 1, 0));
    float n001 = BSC_Hash13(i + float3(0, 0, 1));
    float n101 = BSC_Hash13(i + float3(1, 0, 1));
    float n011 = BSC_Hash13(i + float3(0, 1, 1));
    float n111 = BSC_Hash13(i + float3(1, 1, 1));
    return lerp(
        lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
        lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
}

// Двухоктавный шум: крупная форма + мелкое зерно кромки растворения.
float BSC_Fbm3(float3 p)
{
    return BSC_Noise3(p) * 0.65 + BSC_Noise3(p * 2.7) * 0.35;
}

// --- Маски статусов ----------------------------------------------------------
// objPos     — позиция фрагмента в объектном пространстве модели.
// objNormal  — нормаль в объектном пространстве (до нормал-карты).
// hNorm      — нормализованная высота фрагмента 0 (стопы) .. 1 (макушка):
//              считается вызывающим как saturate(objPos.y / _BodyHeight).
// Все выходы — маски 0..1, дальше граф/шейдер сам красит и клиппит.

void BSC_StatusMasks(
    float3 objPos, float3 objNormal, float hNorm,
    float frost, float frostSeed,
    float poison, float charAmount, float dissolve,
    out float frostMask, out float poisonMask, out float charMask,
    out float dissolveClip, out float dissolveEdge)
{
    // ИНЕЙ («Мороз»): растёт сверху вниз и оседает на вверх смотрящих гранях.
    // 1 стак (~0.2) — плечи/голова, 3 стака (~0.6) — торс, 5 (1.0) — всё тело.
    float frostNoise = BSC_Fbm3(objPos * 4.0 + frostSeed * 17.0);
    float frostTop = smoothstep(1.15 - frost * 1.25, 1.35 - frost * 1.25, hNorm + frostNoise * 0.25);
    float frostUp = saturate(objNormal.y * 0.6 + 0.55);       // плечи, верх головы, складки
    frostMask = saturate(frostTop * (0.45 + 0.55 * frostUp) + (frostNoise - 0.62) * frost * 0.8);
    frostMask = smoothstep(0.25, 0.75, frostMask) * step(0.001, frost);

    // ЯД («Ржавчина»): зелёные потёки СВЕРХУ ВНИЗ — шум вытянут по вертикали
    // (низкая частота по Y, высокая по XZ = вертикальные струйки).
    float streak = BSC_Fbm3(float3(objPos.x * 9.0, objPos.y * 1.6, objPos.z * 9.0) + frostSeed * 7.0);
    float poisonFront = smoothstep(1.1 - poison * 1.2, 1.3 - poison * 1.2, hNorm + streak * 0.3);
    poisonMask = smoothstep(0.45, 0.8, streak + poisonFront * 0.35) * step(0.001, poison) * (1.0 - frostMask);

    // ОБУГЛИВАНИЕ («Факел»): снизу вверх, зерно крупнее, чем у инея.
    float charNoise = BSC_Fbm3(objPos * 3.0 + frostSeed * 29.0);
    float charFront = smoothstep(charAmount * 1.25 - 0.15, charAmount * 1.25 + 0.15, (1.0 - hNorm) + charNoise * 0.3);
    charMask = charFront * step(0.001, charAmount) * (1.0 - frostMask);

    // РАСТВОРЕНИЕ ПРАХОМ: снизу вверх. «Прогресс» фрагмента = шум + бонус низа:
    // нижние фрагменты достигают порога раньше при том же _Dissolve.
    // Порядок по спеке §10.1/§10.2: иней крошится ПЕРВЫМ — там, где frostMask,
    // прогресс выше на 0.15, корка уходит раньше плоти.
    float disProgress = BSC_Fbm3(objPos * 3.5 + frostSeed * 11.0)
                      + (1.0 - hNorm) * 0.35
                      + frostMask * 0.15;
    float threshold = dissolve * 1.5;               // 1.5 = шум(≤1)+низ(0.35)+иней(0.15) запас
    dissolveClip = disProgress - threshold;         // < 0 → clip(-1)
    dissolveEdge = 1.0 - saturate(abs(dissolveClip) / 0.045); // полоса ≈0.03 м в ед. прогресса
    dissolveEdge *= step(0.001, dissolve) * step(dissolve, 0.999);
}

#endif // LASTFRONTIER_BODY_STATUS_COMMON
