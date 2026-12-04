using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Константы боевой системы. Все числа — из balance-spec-agent.md,
    /// difficulty-spec.md и knowledge-base.md (§2–§4). Координаты мира едины
    /// с HTML-версией: герой z≈+6.2, спавн зомби z≈−17, поле x∈[−4.5; 4.5].
    /// </summary>
    public static class CombatConfig
    {
        // --- Поле и линии -------------------------------------------------
        public const float HeroZ = 6.2f;
        public const float SpawnZ = -17f;
        public const float FieldHalfWidth = 4.5f;

        /// <summary>Оси трёх линий. Шаг между линиями 2.3 (полушаг 1.15 — из фикса inLane).</summary>
        public static readonly float[] LanesX = { -2.3f, 0f, 2.3f };
        public const int LaneCount = 3;

        /// <summary>Радиус тела по умолчанию; у Толстяка 0.6 (см. ZombieKind).</summary>
        public const float DefaultBodyRadius = 0.4f;

        /// <summary>
        /// Допуск предиката inLane: зомби в погоне — цель линии, если
        /// |x − LanesX[lane]| ≤ bodyRadius + LaneCoverTolerance.
        /// </summary>
        public const float LaneCoverTolerance = 0.35f;

        // --- Зоны дистанции (balance-spec §0.2) ---------------------------
        public const float NearZoneMax = 8f;
        public const float MidZoneMax = 15f;
        public const float FarZoneMax = 23f;

        // --- Крит (knowledge-base §2) --------------------------------------
        public const float CritChance = 0.15f;
        public const float CritMultiplier = 2f;

        // --- Кривые забега -------------------------------------------------
        /// <summary>
        /// Базовое HP обычного зомби по минуте забега. Кусочная кривая,
        /// принятая в HTML-сборке №1 взамен смертельной линейной +45%/мин
        /// (difficulty-spec §1.4): +22%/мин до 5-й минуты, далее +12%/мин.
        /// </summary>
        public static float ZombieBaseHp(float minutes)
        {
            if (minutes <= 5f) return 30f * (1f + minutes * 0.22f);
            return 30f * (1f + 5f * 0.22f + (minutes - 5f) * 0.12f);
        }

        /// <summary>Базовая скорость толпы, м/с (difficulty-spec §0): 1.14 + min(0.78; 0.132·мин).</summary>
        public static float ZombieBaseSpeed(float minutes)
        {
            return 1.14f + Mathf.Min(0.78f, 0.132f * minutes);
        }

        /// <summary>Общий скоростной коэффициент особи из difficulty-spec: ×0.82 × rand(0.9–1.1) при спавне.</summary>
        public const float ZombieSpeedGlobalFactor = 0.82f;

        // --- Погоня у рубежа (knowledge-base §3) ---------------------------
        /// <summary>Макс. скорость поворота зомби в погоне, рад/с. Магнитный снап запрещён.</summary>
        public const float ChaseMaxTurnRate = 1.9f;
        /// <summary>Макс. боковое ускорение при перестроении к герою, м/с². ASSUMPTION: спека задаёт только «ограничение ускорения» без числа; 3.0 — умеренное значение, подлежит сверке с аниматором.</summary>
        public const float ChaseMaxLateralAccel = 3f;
        /// <summary>Боковая скорость Толстяка в погоне ~0.5 м/с (из разбора бага inLane) — самый медленный.</summary>
        public const float FattyChaseLateralSpeed = 0.5f;
        /// <summary>Дистанция от героя, на которой зомби переходит в режим атаки у рубежа.</summary>
        public const float AttackRange = 1.1f;

        // --- Герой и помощники (knowledge-base §4, §7) ---------------------
        /// <summary>ASSUMPTION: спеки не фиксируют стартовое HP героя (лечение от ворот «в пределах hpMax», +100 HP не растит максимум). 100 — заглушка ядра забега, вынести в конфиг ранa при появлении модуля Core.</summary>
        public const float HeroMaxHpDefault = 100f;
        /// <summary>Кап отряда v3: герой + до 20 помощников (v3-concept §6, баллистика §2.7).</summary>
        public const int MaxHelpers = 20;
        /// <summary>Перебор помощников сверх капа конвертируется в лечение: +5 HP за очко (difficulty-spec).</summary>
        public const float HelperOverflowHeal = 5f;
        /// <summary>Помощник стреляет тем же стволом и темпом, что герой; его урон в балансе помощников не урезается (×0.8 — только отдача модели, knowledge-base §4).</summary>

        // --- Бонусы ворот/панели (knowledge-base §7) -----------------------
        public const float BonusStep = 0.25f;          // +25% за шаг
        public const float AttackSpeedBonusCap = 2f;   // кап ×2
        public const float DamageBonusCap = 3f;        // кап ×3
        public const float MinFireInterval = 0.05f;    // пол интервала стрельбы, с

        // --- Баллистика v3: snapshot-выстрел, без магнита ------------------
        /// <summary>v3-режим: честный угловой разброс ствола (WeaponData.SpreadAngleDeg)
        /// вместо кубика промаха DamageFalloff.RollSpreadMiss. При true кубик всегда
        /// возвращает false; старая логика жива только при выключенном флаге.</summary>
        public const bool UseAngularSpread = true;
        /// <summary>Q8 концепции (открыт): помощники без зомби в конусе стреляют по
        /// активной колонне наград. true — заглушка плана баллистики §2.4 п.3 до
        /// решения Wright; меняется без кода.</summary>
        public const bool HelperShootColumnsWhenIdle = true;
        /// <summary>X разделителя зон v3 (зомби слева / колонны справа). Должно
        /// совпадать с GameConfig.DividerX модуля геймплея.</summary>
        public const float ZoneDividerX = 3.35f;
        /// <summary>Полуугол конуса ведения огня помощника от −Z, градусы (§2.4).</summary>
        public const float HelperConeHalfAngleDeg = 16f;
        /// <summary>Личная ошибка помощника по yaw: диапазон персонального значения, градусы (§2.4).</summary>
        public const float HelperYawErrorMinDeg = 1.5f;
        public const float HelperYawErrorMaxDeg = 3.0f;
        /// <summary>Личная ошибка помощника по pitch: диапазон персонального значения, градусы (§2.4).</summary>
        public const float HelperPitchErrorMinDeg = 0.5f;
        public const float HelperPitchErrorMaxDeg = 1.0f;
        /// <summary>Кольцевое расписание переоценки целей: не более N помощников за кадр на всех (§2.4).</summary>
        public const int HelperAimReevalsPerFrame = 4;
        /// <summary>Полуугол свободы прицела героя от −Z, градусы (§2.2).</summary>
        public const float HeroAimMaxAngleDeg = 65f;

        // --- Снаряды --------------------------------------------------------
        /// <summary>Скорость пулевого снаряда, м/с. ASSUMPTION: в HTML снаряды летели ~5× быстрее прежних после фиксов FPS; 40 м/с даёт пересечение поля за ~0.6 с без тунеллирования при swept-тесте.</summary>
        public const float BulletSpeed = 40f;
        /// <summary>Кап активных снарядов из пула (железное правило №4 базы знаний).</summary>
        public const int ProjectilePoolCap = 90;
    }

    /// <summary>Зона дистанции цели относительно стрелка.</summary>
    public enum RangeZone { Near, Mid, Far, OutOfRange }

    public static class RangeZones
    {
        public static RangeZone Of(float distance)
        {
            if (distance <= CombatConfig.NearZoneMax) return RangeZone.Near;
            if (distance <= CombatConfig.MidZoneMax) return RangeZone.Mid;
            if (distance <= CombatConfig.FarZoneMax) return RangeZone.Far;
            return RangeZone.OutOfRange;
        }
    }
}
