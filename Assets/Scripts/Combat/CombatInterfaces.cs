using LastFrontier.Core;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Контракты между боевой системой и остальными модулями.
    ///
    /// ИНТЕГРАЦИЯ (аудит A-1): локальные enum DamageKind и ZombieKind УДАЛЕНЫ.
    /// Канонические типы: DamageKind — LastFrontier.Entities (Entities/Contracts.cs),
    /// ZombieKind — LastFrontier.Core (Core/GameEnums.cs, порядок членов Core:
    /// Normal, Fatty, Crawler, Jumper, Sleeper, Thrower, Honker, Giant).
    /// Внимание: порядок Combat-копии отличался (Crawler стоял шестым) —
    /// таблиц, индексируемых числовыми значениями ZombieKind, в модуле нет,
    /// ZombieStats ниже работает только switch-ем по именам.
    ///
    /// ASSUMPTION: модуль Enemies реализует IZombieTarget на своих
    /// MonoBehaviour; модуль Core даёт IRunClock; VFX/SFX подключаются
    /// через события CombatEvents.
    /// </summary>
    public interface IZombieTarget
    {
        Transform Transform { get; }
        Vector3 Position { get; }
        /// <summary>Логическая линия. В погоне пересчитывается каждый кадр как ближайшая к телу (фикс inLane).</summary>
        int Lane { get; }
        ZombieKind Kind { get; }
        /// <summary>Радиус тела: Толстяк 0.6, остальные 0.4 (CombatConfig.DefaultBodyRadius).</summary>
        float BodyRadius { get; }
        bool IsAlive { get; }
        /// <summary>Идёт к рубежу по своей линии (ещё не в погоне и не в атаке).</summary>
        bool IsAdvancing { get; }
        /// <summary>Дошёл до рубежа и перестраивается к герою / атакует.</summary>
        bool IsChasing { get; }
        /// <summary>Босс или Гигант: «Якорь» не двигает, сеть только замедляет.</summary>
        bool IsBossLike { get; }
        /// <summary>Толстяк: отброс и обездвиживание сети действуют слабее.</summary>
        bool IsFatty { get; }
        float CurrentHp { get; }
        float MaxHp { get; }

        /// <summary>Нанести урон. Возвращает true, если зомби умер от этого попадания.</summary>
        bool ApplyDamage(float amount, DamageKind kind);
        /// <summary>Отброс назад (к спавну, +дальность по −z мира: зомби отступает от героя, т.е. z уменьшается).</summary>
        void ApplyKnockback(float distance);
    }

    /// <summary>Коэффициенты типов зомби (канонический Core.ZombieKind) — ZDEF из difficulty-spec §0 и knowledge-base §3.</summary>
    public static class ZombieStats
    {
        /// <summary>Множитель HP типа к базе минуты (difficulty-spec ZDEF; Гигант ×30 — спека специалиста по зомби).</summary>
        public static float HpMultiplier(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return 2f;
                case ZombieKind.Jumper: return 0.85f;
                case ZombieKind.Sleeper: return 0.6f;
                case ZombieKind.Thrower: return 0.9f;
                case ZombieKind.Crawler: return 0.55f;
                case ZombieKind.Honker: return 0.9f;
                case ZombieKind.Giant: return 30f;
                default: return 1f;
            }
        }

        /// <summary>Множитель скорости типа (difficulty-spec ZDEF; Гигант — спека специалиста: 0.5/0.65 м/с абсолютные, см. ZombieChaseController).</summary>
        public static float SpeedMultiplier(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return 0.55f;
                case ZombieKind.Jumper: return 1.05f;
                case ZombieKind.Sleeper: return 0.7f;
                case ZombieKind.Thrower: return 0.8f;
                case ZombieKind.Crawler: return 0.6f;
                case ZombieKind.Honker: return 0.9f;
                default: return 1f;
            }
        }

        /// <summary>Урон удара у рубежа (difficulty-spec ZDEF).</summary>
        public static float StrikeDamage(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return 14f;
                case ZombieKind.Sleeper: return 10f;
                case ZombieKind.Jumper: return 9f;
                case ZombieKind.Thrower: return 6f;
                case ZombieKind.Crawler: return 6f;
                case ZombieKind.Giant: return 16f; // атака Гиганта ×2 от обычного удара (knowledge-base §3: «атака ×2»)
                default: return 8f; // Normal, Honker
            }
        }

        /// <summary>
        /// Момент нанесения урона внутри цикла атаки, с (knowledge-base §3):
        /// Обычный 0.30, Толстяк 0.48, Ползун 0.24; Гигант 0.50.
        /// Остальные — ASSUMPTION по аналогии, сверить с animation-spec-agent §13.3.
        /// </summary>
        public static float StrikeMoment(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return 0.48f;
                case ZombieKind.Crawler: return 0.24f;
                case ZombieKind.Giant: return 0.50f;
                default: return 0.30f;
            }
        }

        /// <summary>Полная длительность цикла атаки, с. ASSUMPTION (в спеках зафиксированы только моменты удара; Гигант 1.1 — из knowledge-base §3).</summary>
        public static float AttackCycleDuration(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return 1.4f;
                case ZombieKind.Crawler: return 0.8f;
                case ZombieKind.Giant: return 1.1f;
                default: return 1.0f;
            }
        }

        /// <summary>Радиус тела для предиката inLane.</summary>
        public static float BodyRadius(ZombieKind kind)
        {
            return kind == ZombieKind.Fatty ? 0.6f : CombatConfig.DefaultBodyRadius;
        }

        /// <summary>
        /// Множитель скорости безногого зомби (Mutilation.OneLeg) до превращения
        /// в Ползуна: применяется в ZombieAgent.KindSpeed поверх множителя типа.
        /// TODO: значение НЕ утверждено балансом (Q3) — 0.75 стоит как плейсхолдер
        /// «заметно медленнее»; концепция фиксирует только качественное требование.
        /// </summary>
        public const float LeglessSpeedMultiplier = 0.75f;

        /// <summary>
        /// Множитель урона безрукого зомби (knowledge-base §3): без одной руки ×0.7,
        /// без обеих ×0.4; HP безруких ×0.5 (difficulty-spec §0). У Метателя при
        /// «без двух» урон ×0.7 (фикс специалиста по зомби) — учитывает модуль Enemies.
        /// </summary>
        public static float ArmlessDamageMultiplier(int missingArms)
        {
            if (missingArms <= 0) return 1f;
            return missingArms == 1 ? 0.7f : 0.4f;
        }
    }

    /// <summary>ASSUMPTION: часы забега даёт модуль Core (минуты с начала забега для кривых HP/скорости).</summary>
    public interface IRunClock
    {
        float MinutesElapsed { get; }
        float SecondsElapsed { get; }
    }

    /// <summary>Запрос всех живых зомби поля. ASSUMPTION: реестр ведёт модуль Enemies/Spawner.</summary>
    public interface IZombieRegistry
    {
        System.Collections.Generic.IReadOnlyList<IZombieTarget> Alive { get; }
    }
}
