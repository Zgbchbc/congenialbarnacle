# Шейдеры VFX — «Последний рубеж» (Unity 2022.3, URP 14)

Агент: шейдерный программист Unity. Источник смыслов и палитр: `unity-design-vfx.md`
(§3.2 хит-флэш, §7 «Игла», §8.3 дуги/лужи Фазана, §9 «Мороз», §10.1–10.4 шейдерные
эффекты, §18 телеграфы, §20 структура ассетов). Механики-драйверы: `StatusEffects.cs`
(крио-стаки), `WeaponController` («Игла»), `DancerBoss.cs` (события
`TelegraphZone`/`ZoneStrike`), `FazanBoss.ElectrifiedPuddle` (лужи).

> ⚠️ Спека §20 кладёт шейдеры в `Assets/Art/VFX/Shaders/` — по заданию координатора
> эта папка: `Assets/Art/Shaders/`. При сборке проекта выбрать ОДНУ и поправить
> вторую ссылку; дубли недопустимы.

## Состав папки

| Файл | Что это |
|---|---|
| `BodyStatusCommon.hlsl` | Общий include: детерминированный 3D value-noise + `BSC_StatusMasks` — маски инея/яда/обугливания/растворения. Единая математика для графа и HLSL. |
| `BodyStatusCF.hlsl` | Custom Function для Shader Graph (функция `BodyStatusMasks`), обёртка над Common. |
| `SH_Body_Status.shader` | HLSL-фолбэк шейдера тела (полный аналог графа по параметрам). |
| `SH_Beam_Needle.shader` | Луч «Иглы»: ядро + fresnel-оболочка, параметр `_Charge`. Граф не нужен — чистый HLSL. |
| `SH_Cone_Spot.shader` | Конусы прожекторов Танцора: fresnel-объём, пыль, фазы телеграф/удар. Чистый HLSL. |
| `SH_Puddle_Electric.shader` | Вода/лужи Фазана: рябь, блик, дуговые нити по заряду. Чистый HLSL. |
| `SH_Ring_Wave.shader` | Кольцо ударной волны + контур зоны-телеграфа. Чистый HLSL. |

## Общие правила (все шейдеры папки)

1. **Ни одного клона материала в рантайме.** Один материал-шаблон на класс,
   per-instance параметры — только `MaterialPropertyBlock` (MPB). Имена свойств
   в графе и в HLSL-фолбэках совпадают дословно — C#-драйвер не знает, какой
   вариант шейдера висит на модели.
2. **Instancing включён** (`#pragma multi_compile_instancing` / в графе —
   галка Enable GPU Instancing у материала): MPB + instancing совместимы.
3. **Ни одного дополнительного Light** шейдеры не требуют и не создают.
4. Шум — процедурный (хеш в `BodyStatusCommon.hlsl`), текстур шума в проекте
   нет и не нужно: ноль сэмплов, детерминированность на всех GPU.
5. Туман: тела принимают сценовый туман (34/95) как все; прозрачные VFX-шейдеры
   туман НЕ принимают осознанно (конусы/лучи/кольца — ближний план, ≤15 м).

---

## 1. SH_Body_Status — единый шейдер тела (ГЛАВНЫЙ)

Один Shader Graph на всех зомби, боссов и Гиганта. Реализует §3.2 (хит-флэш),
§9/§10.2 (иней, яд, обугливание) и §10.1 (растворение прахом снизу вверх,
у замороженного трупа корка крошится первой). HLSL-фолбэк с той же математикой —
`SH_Body_Status.shader` + `BodyStatusCommon.hlsl`.

### 1.1. Создание графа

`Create → Shader Graph → URP → Lit Shader Graph`, имя `SH_Body_Status`.
Graph Settings: Surface = **Opaque**, Blending = Opaque, **Alpha Clipping = ON**
(Threshold управляется не свойством, а нодой Clip — см. §1.4, шаг F),
Two Sided = OFF, Fragment: Normal = Tangent, Clear Coat = OFF.
Material: Enable GPU Instancing = ON.

### 1.2. Свойства графа (Blackboard)

| Свойство | Тип | Default | Кто пишет |
|---|---|---|---|
| `_BaseMap` | Texture2D | атлас тела | модельер (материал) |
| `_BaseColor` | Color | (1,1,1,1) | модельер |
| `_NormalMap` | Texture2D | — | модельер |
| `_NormalScale` | Float | 1.0 | модельер |
| `_Smoothness` | Float (0–1) | 0.35 | модельер |
| `_BodyHeight` | Float | рост типа, м (зомби 2.0, босс по спеку) | сборщик префаба |
| `_HitFlash` | Float (0–1) | 0 | C# MPB, §1.6 |
| `_HitFlashStrength` | Float | 0.35 толпа / 0.25 боссы | сборщик префаба |
| `_Frost` | Float (0–1) | 0 | C# MPB |
| `_FrostSeed` | Float | random при спавне | C# MPB (один раз) |
| `_Poison` | Float (0–1) | 0 | C# MPB |
| `_Char` | Float (0–1) | 0 | C# MPB |
| `_Dissolve` | Float (0–1) | 0 | C# MPB |
| `_FrostColorA` | Color | #DFF4FF | константа спеки |
| `_FrostColorB` | Color | #A8CCE0 | константа спеки |
| `_PoisonColor` | Color | #9AC83A | константа спеки |
| `_CharColor` | Color | #2E2A26 | константа спеки |
| `_DissolveEdgeColor` | Color | #6E6A5E | константа спеки |

Все статусные свойства (`_HitFlash…_Dissolve`, `_FrostSeed`) помечаются
**Exposed = YES** (иначе MPB их не найдёт), остальные — по усмотрению модельера.

### 1.3. Custom Function — подключение

1. В папке графа лежит `BodyStatusCF.hlsl` (и рядом `BodyStatusCommon.hlsl` —
   CF его инклюдит; оба файла должны ехать в проект вместе).
2. Нода **Custom Function**: Type = **File**, Source = `BodyStatusCF`,
   Name = `BodyStatusMasks`, Precision = **Inherit** (есть `_float` и `_half`).
3. Inputs ноды (порядок и имена дословно): `ObjPos` (Vector3), `ObjNormal`
   (Vector3), `HNorm` (Float), `Frost` (Float), `FrostSeed` (Float),
   `Poison` (Float), `Char` (Float), `Dissolve` (Float).
4. Outputs: `FrostMask`, `PoisonMask`, `CharMask`, `DissolveClip`,
   `DissolveEdge` (все Float).

### 1.4. Структура графа по нодам

**Vertex Stage** — без изменений шаблона Lit (Position/Normal/Tangent — Pass Through).

**Fragment Stage:**

- **A. Подготовка.**
  - A1 `Position` (Space: **Object**) → вход `ObjPos` Custom Function.
  - A2 `Normal Vector` (Space: **Object**) → вход `ObjNormal`.
  - A3 `Divide`: A = выход `Position.Y` (Split A1 → G-канал), B = свойство
    `_BodyHeight` → `Saturate` → вход `HNorm`. *(Высота фрагмента 0..1.)*
  - A4 Свойства `_Frost`, `_FrostSeed`, `_Poison`, `_Char`, `_Dissolve` →
    одноимённые входы Custom Function.
- **B. Маски.** Custom Function `BodyStatusMasks` → 5 выходов (далее: FM, PM,
  CM, DC, DE).
- **C. Base Color (порядок наложений — как в спеке: иней поверх всего).**
  - C1 `Sample Texture 2D` `_BaseMap` (UV0) × `_BaseColor` → `albedo0`.
  - C2 `Lerp`: A=`albedo0`, B=`_CharColor`, T = `Multiply(CM, 0.92)` → `albedo1`
    *(обугливание почти полностью глушит исходный цвет)*.
  - C3 `Lerp`: A=`albedo1`, B=`Multiply(_PoisonColor, Lerp(0.75, 1.0, albedo1))`
    (потёки полупрозрачны: свой цвет просвечивает), T = `Multiply(PM, 0.85)`
    → `albedo2`.
  - C4 `Lerp` (иней): цвет инея по нормали мира: `Normal Vector` (Space: World)
    → Split → G → `Multiply 0.5` → `Add 0.5` → `Saturate` → `Lerp(A=_FrostColorB,
    B=_FrostColorA)` → `frostCol`; `Lerp`: A=`albedo2`, B=`frostCol`, T=FM →
    **Fragment: Base Color**.
- **D. Smoothness.**
  - D1 `Lerp`: A=`_Smoothness`, B=0.08, T=CM → `sm1` *(обугленное — матовое)*.
  - D2 `Lerp`: A=`sm1`, B=0.75, T=FM → **Fragment: Smoothness**
    *(лёд блестит: roughness 0.25 из спеки = smoothness 0.75)*.
- **E. Normal.** `Sample Texture 2D` `_NormalMap` → `Normal From Texture`
  (Scale=`_NormalScale`) → **Fragment: Normal (Tangent)**. Статусы нормаль не
  трогают (корка при _Frost ≥ 0.85 — см. §1.5).
- **F. Dissolve Clip.**
  - F1 Выход `DissolveClip` (DC) → вход **Fragment: Alpha**.
  - F2 Свойство-порог: Graph Inspector → Alpha Clipping Threshold = **0.0**
    (клиппит всё, где DC < 0; при `_Dissolve = 0` порог маски = +∞ по построению
    функции: progress ≤ 1.5 при threshold 0… стоп — см. примечание).
  - ⚠️ **Примечание по порогу.** В `BSC_StatusMasks` прогресс фрагмента
    достигает 1.5 только при `_Dissolve = 1` (threshold = _Dissolve × 1.5).
    При `_Dissolve = 0` threshold = 0, а progress ≥ 0 — часть фрагментов с
    progress < 0 не существует (progress ≥ 0 всегда), поэтому при 0 ничего не
    клиппится. Проверка: progress min = 0 + 0 + 0 = 0 → DC = 0, clip при
    DC < 0 не срабатывает (Alpha Clip в URP: `clip(alpha - threshold)`,
    при alpha = 0 и threshold = 0 значение 0 — фрагмент ЖИВ). ✔
- **G. Emission (кромка праха + хит-флэш).**
  - G1 `Multiply`: `_DissolveEdgeColor` × `Multiply(DE, 0.55)` → `edgeEm`
    *(тусклый пепел #6E6A5E с emissive #3A362E по спеке — суммарно 0.55)*.
  - G2 `Multiply`: (1,1,1) × `Multiply(_HitFlash, _HitFlashStrength)` → `flashEm`.
  - G3 `Add(G1, G2)` → **Fragment: Emission**.
- **H. Occlusion / Metallic** — шаблон Lit: Metallic = 0, Occlusion = 1
  (константы; PBR тела — из `_BaseMap`-пака модельера, MaskMap — на его стороне).

### 1.5. Корка при _Frost ≥ 0.85 (второй проход спеки §10.2)

Отдельный меш/проход НЕ делаем. В том же графе: ветка **Vertex → Offset**
не используется; вместо «normal-offset оболочки» — усиление FM: нода
`Smoothstep(0.85, 1.0, _Frost)` → `Multiply 0.15` → `Add` к T у C4 перед Lerp
(итоговый T зажимается Lerp'ом в 1). Визуально: полная непрозрачная корка +
D2 даёт smoothness 0.75 по всему телу. Этого достаточно на дистанциях игры;
честный объёмный shell-pass — кандидат на этап оптимизации, не раньше.

### 1.6. Кто дёргает параметры из C# (MaterialPropertyBlock)

Единый драйвер на тело — `BodyStatusView` (пишут программисты боя по этому ТЗ;
шейдерная сторона фиксирует только контракт):

```csharp
// Контракт MPB для SH_Body_Status. Один MPB на Renderer, без клонов материалов.
static readonly int IdHitFlash = Shader.PropertyToID("_HitFlash");
static readonly int IdFrost    = Shader.PropertyToID("_Frost");
static readonly int IdFrostSeed= Shader.PropertyToID("_FrostSeed");
static readonly int IdPoison   = Shader.PropertyToID("_Poison");
static readonly int IdChar     = Shader.PropertyToID("_Char");
static readonly int IdDissolve = Shader.PropertyToID("_Dissolve");
```

| Параметр | Владелец значения | Правило |
|---|---|---|
| `_FrostSeed` | спавнер зомби/боссов | один раз при выдаче из пула: `Random.value * 10` |
| `_Frost` | `StatusEffects` (бой) | стаки «Мороза»: `_Frost = stacks / 5`; заморозка = 1.0 на 0.7 с; таяние при сбросе — линейно за 0.3 с; иней «Искры» сюда НЕ пишется (другой эффект, §6.1 спеки) |
| `_Poison` | `StatusEffects` | DoT «Ржавчины»: рост 0→1 за время наложения, спад после конца DoT за 0.5 с |
| `_Char` | `StatusEffects` | DoT «Факела»: рост по времени горения, потолок 1.0; не спадает в бою |
| `_HitFlash` | получатель урона (`IDamageable`-сторона) | при попадании = 1, экспоненциальный спад с τ так, чтобы за 0.08 с уйти в ~0 (спека §3.2); боссам в материале `_HitFlashStrength = 0.25` |
| `_Dissolve` | контроллер смерти | труп лежит ровно 1.0 с (`_Dissolve = 0`), затем 0→1 за 0.6–0.8 с; при `_Dissolve = 1` тело возвращается в пул. У Гиганта — то же, машина — отдельный fade (§10.1 спеки) |

---

## 2. SH_Cone_Spot — конусы прожекторов Танцора (HLSL, графа нет)

Файл: `SH_Cone_Spot.shader`. Два прохода (BackSide ×0.55 + FrontSide) в одном
материале `MAT_Cone_Spot` — пул конусов арены Танцора (≤2 активных по спеке).

**Требование к мешу:** конус из пула, вершина у корпуса прожектора,
UV.y: 0 = вершина, 1 = основание (зона). Нормали — наружу.

| Параметр | Default | Кто дёргает |
|---|---|---|
| `_SpotColor` | #FFF2CC | визуальный слой арены: телеграф = #FFF2CC; удар = цвет спота линии |
| `_Intensity` | 1 | тот же слой: удар — пик 1.4 → спад до 0 за 0.25 с |
| `_Phase` | 0 | тот же слой: 0 = телеграф (пульс 4 Гц встроен), 1 = удар |
| `_Fade` | 1 | пул конусов: появление/уход конуса 0.15 с |
| `_DustSpeed`, `_DustScale` | 0.35 / 3.0 | константы материала |

**Связка с кодом:** `DancerBoss` публикует `TelegraphZone(lane)` и
`ZoneStrike(lane)` — подписчик (визуальный слой арены) на телеграф ставит конус
на линию и пишет MPB: `_Phase=0, _SpotColor=#FFF2CC, _Fade→1`; на удар:
`_Phase=1, _SpotColor=<цвет спота>, _Intensity=1.4` с твином в 0; после удара
`_Fade→0` и конус — в пул. Цвет спота по линиям задаёт дизайн арены, не шейдер.

Альтернатива графом (если понадобится править без кода): Lit-шаблон не нужен —
Unlit Graph, ноды: Fresnel Effect (Power 1.35) × Gradient по UV.y × Noise
(Scrolling, Simple Noise по Position Object + Time×(−0.35) по Y) → Alpha;
Color = свойство `_SpotColor`. HLSL-вариант равноценен и уже готов.

## 3. SH_Beam_Needle — луч «Иглы» (HLSL, графа нет)

Файл: `SH_Beam_Needle.shader`. Два материала из пула на стрелка:
`MAT_Beam_Needle_Core` (`_Core=1`) и `MAT_Beam_Needle_Shell` (`_Core=0`),
оба — Additive (Blend прописан в шейдере: SrcAlpha/One).
Геометрия: 2 вложенных цилиндра, UV.y: 0 = линза, 1 = цель;
радиус оболочки = 1.6 × радиус ядра.

| Параметр | Default | Кто дёргает |
|---|---|---|
| `_Color` | #8A5AC8 | константа материала оболочки |
| `_Charge` | 0 | `WeaponController` «Иглы»: заряд линии растёт +10%/с до +30% сверх базы за 3 с удержания линии → в шейдер нормализованно: `_Charge = clamp01(chargeSeconds / 3)`; смена линии (`NotifyAimChanged`) — сброс в 0 |
| `_Fade` | 1 | тот же контроллер: включение луча 0.06 с (разгорание линзы — §7 спеки), послесвечение при отпускании — спад 0.15 с |
| `_NoiseScale` | 6.0 | константа |

Толщина: шейдер усиливает яркость/ширину свечения оболочки через `_Charge`
(fresnel-степень 2.2→1.1); физический радиус меша оболочки код масштабирует
×(1 + 0.3 × _Charge) — суммарно читается как «луч толстеет с зарядом» (§7).
Перегрев: луч не рисуется; распад на искры и пар — частицы VFX, не шейдер.

## 4. SH_Puddle_Electric — вода и лужи Фазана (HLSL, графа нет)

Файл: `SH_Puddle_Electric.shader`, материал-шаблон `MAT_Puddle_Electric`,
по одному мешу-диску на лужу (префабы арен Фазана; в бою луж ≤3 по линиям).

| Параметр | Default | Кто дёргает |
|---|---|---|
| `_Charge` | 0 | `ElectrifiedPuddle` (FazanBoss.cs): телеграф — твин 0→1 за `PuddleTelegraphSeconds` (0.8 с); `Energize(duration)` — держать 1; конец — спад 1→0 за 0.3 с |
| `_FlickerSeed` | 0 | префаб лужи при инициализации арены: `lane * 0.37 + 0.13` (стабильная фаза на лужу) |
| `_Fade` | 1 | менеджер арены: появление/уход арены вместе с wipe |
| `_WaterColor`, `_ArcColor` | #212B30 / #57C8E8 | константы спеки §8.3 |

Дуговые завесы между трансформаторами и разряды по лужам — НЕ этот шейдер:
это LineRenderer-«молнии» §6.1/§8.3 (частицы/линии, зона ответственности VFX).

## 5. SH_Ring_Wave — кольцо волны и контуры зон (HLSL, графа нет)

Файл: `SH_Ring_Wave.shader`, материал-шаблон `MAT_Ring_Wave`, плоское кольцо
из пула зон; UV.x меша: 0 = внутренний край, 1 = внешний.

| Параметр | Кто дёргает | Правило |
|---|---|---|
| `_Progress` | код взрыва / зоны | 0→1 за жизнь кольца (волна 0.18–0.30 с по типу взрыва §4; телеграф — за длительность телеграфа) |
| `_Pulse` | код зоны | 0 = ударная волна (рост scale из кода до радиуса урона); 1 = телеграф (scale = радиус зоны сразу, пульс контура 4 Гц) |
| `_Color` | код взрыва | волна #4A4D50; телеграфы — цвет зоны по механике (красный контур машины Гиганта и т.п.) |
| `_Fill` | материал | ≤ 0.18 по спеке §10.4 |
| `_Seed` | пул зон | random на выдачу — разный шум растворения кромки |

## 6. Приёмка и ограничения

- [ ] Все тела толпы/боссов — на `SH_Body_Status` (граф или HLSL-фолбэк),
      ни одного клона материала в Profiler после спавна волны.
- [ ] Стаки «Мороза» считаются по инею без интерфейса: 1 стак — плечи,
      3 — торс, 5 — полная корка (§9 спеки).
- [ ] Труп: 1 с лёжки → dissolve снизу вверх, кромка тускло-пепельная,
      без кислотных цветов; замороженный труп крошится коркой первой.
- [ ] Конус Танцора днём выглядит объёмным светом, не прозрачным
      треугольником; телеграф #FFF2CC пульсирует, удар — цветом спота.
- [ ] Лужа Фазана в телеграфе читается контуром и редкими нитями,
      под напряжением — плотной сетью дуг; соседние лужи мерцают не в фазе.
- [ ] Хит-флэш виден на каждом попадании и не выбеливает боссов (0.25).
- Ограничение HLSL-фолбэка тела: один направленный свет, без Additional
  Lights и без MaskMap — на дистанциях игры (≥10 м до толпы) паритет с графом
  визуально полный; вблизи герой на граф не ставится (у героя — свой Lit).

---

## Отчёт шейдерного программиста

**Шейдеры (5 + 2 include):**
1. **SH_Body_Status** — единый шейдер тела: Shader Graph по нодам (§1) +
   равноценный HLSL-фолбэк `SH_Body_Status.shader`; маски — общий
   `BodyStatusCommon.hlsl`, подключение к графу — `BodyStatusCF.hlsl`.
2. **SH_Cone_Spot** — fresnel-конусы прожекторов Танцора (2 прохода, пыль,
   фазы телеграф/удар), HLSL.
3. **SH_Beam_Needle** — луч «Иглы»: аддитивное ядро + fresnel-оболочка,
   `_Charge` (толщина/яркость/скорость шума), HLSL.
4. **SH_Puddle_Electric** — вода и лужи Фазана: рябь, блик солнца, дуговые
   нити по `_Charge`, контур зоны, HLSL.
5. **SH_Ring_Wave** — кольцо ударной волны и пульсирующий контур телеграфов
   зон, HLSL.

**Главный одной строкой:** SH_Body_Status — один граф (и его HLSL-близнец) на
все тела игры: хит-флэш, иней по стакам, яд, обугливание и растворение прахом
управляются шестью float-параметрами через MaterialPropertyBlock, поэтому
статусы толпы стоят ноль клонов материалов и ноль лишних draw call.
