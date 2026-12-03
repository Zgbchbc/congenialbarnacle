// «Последний рубеж» — контракты модуля боссов и арен.
// Остальные модули (игрок, зомби, оружие, спавнер) подключаются через эти
// интерфейсы; модуль боссов не зависит от конкретных классов игры.
//
// ИНТЕГРАЦИЯ (аудит A-1): IDamageable и DamageKind здесь УДАЛЕНЫ —
// канонические определения живут в Entities/Contracts.cs
// (LastFrontier.Entities), единый владелец контрактов — интегратор.
// Локальные интерфейсы модуля (IPlayerTarget, IZombieUnit, IZombieCorpse,
// IBossWorld) остаются здесь и наследуют канонический IDamageable.
using System;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    /// <summary>Идентификаторы боссов. Порядок = порядок кнопок вызова и первой колоды БТС.</summary>
    public enum BossId
    {
        Dancer = 0,      // 🎭 Танцор
        Hammer = 1,      // 🔨 Молотобоец
        Sower = 2,       // 🌱 Сеятель
        Kombat = 3,      // 🚒 Пожарный «Комбат»
        Razdelshchik = 4,// 🥩 Мясник «Раздельщик»
        Fazan = 5,       // ⚡ Электрик «Фазан»
        Glavvrach = 6,   // 💉 Хирург «Главврач»
    }

    /// <summary>Герой глазами боссов: боссы не двигают героя напрямую, кроме крюка Раздельщика (ForceMoveToLane).</summary>
    public interface IPlayerTarget
    {
        Transform Transform { get; }
        int CurrentLane { get; }
        Vector3 Position { get; }
        bool IsAlive { get; }

        /// <summary>Удар в «хитах» (1 хит = урон одного удара обычного зомби у рубежа).</summary>
        void TakeHit(int hits, GameObject source);
        /// <summary>Плоский урон (бросок машины Гиганта = 45).</summary>
        void TakeFlatDamage(float amount, GameObject source);
        /// <summary>Дебафф прицела от шприца Главврача: экран «плывёт» на duration секунд.</summary>
        void ApplyAimDebuff(float duration);
        /// <summary>Принудительная смена линии (крюк Раздельщика). Единственная атака, двигающая героя.</summary>
        void ForceMoveToLane(int lane);
        /// <summary>Сбивание прицела брызгами (струя Комбата).</summary>
        void ApplySprayBlind(float duration);
    }

    /// <summary>Обычный зомби глазами боссов и Гиганта.</summary>
    public interface IZombieUnit : IDamageable
    {
        int Lane { get; }
        Vector3 Position { get; }
        bool IsBoss { get; }
        bool IsGiant { get; }
        void Kill(GameObject source);
        /// <summary>Идти к точке (приманка Раздельщика) на duration секунд, не атакуя героя.</summary>
        void GatherTo(Vector3 point, float duration);
        /// <summary>Множитель скорости: sourceId — владелец модификатора, снимается по истечении duration.</summary>
        void AddSpeedModifier(string sourceId, float multiplier, float duration);
        /// <summary>Щит на N хитов (подпитка Фазана).</summary>
        void AddHitShield(int hits, float duration);
        /// <summary>Замедление зоной обломка машины: доля 0..1.</summary>
        void AddSlowZone(string sourceId, float fraction);
        void RemoveSlowZone(string sourceId);
    }

    /// <summary>Труп зомби для реанимации Главврача.</summary>
    public interface IZombieCorpse
    {
        bool IsRevived { get; }
        Vector3 Position { get; }
        int Lane { get; }
        /// <summary>Остаточное HP добивания: труп уничтожается, если получит урон >= этого значения (×2 HP обычного).</summary>
        float FinishHp { get; }
        void ApplyFinishDamage(float amount);
        /// <summary>Поднять: 50% HP, +15% скорости, живёт lifeSeconds, потом падает окончательно.</summary>
        IZombieUnit Revive(float hpFraction, float speedMultiplier, float lifeSeconds);
    }

    /// <summary>Мир глазами модуля боссов: линии, герой, базовые числа волны, время забега.</summary>
    public interface IBossWorld
    {
        IPlayerTarget Player { get; }
        float LaneX(int lane);                       // мировая X линии (3 линии: 0,1,2)
        int LaneCount { get; }                       // 3
        int NearestLane(float x);
        float HeroLineZ { get; }                     // z рубежа героя (~+6.2)
        float SpawnZ { get; }                        // z спавна (~-17)
        float BaseZombieHp { get; }                  // HP обычного зомби текущей минуты (шкала ×HP боссов)
        float BaseZombieSpeed { get; }               // 1.14 м/с
        float BaseZombieHitDamage { get; }           // урон 1 «хита»
        int HelperCount { get; }                     // число помощников (HP босса × (1 + 0.8 * H))
        float RunTimeSeconds { get; }
        bool BossActive { get; }

        System.Collections.Generic.IReadOnlyList<IZombieUnit> ZombiesInRadius(Vector3 center, float radius);
        System.Collections.Generic.IReadOnlyList<IZombieUnit> AllZombies { get; }
        IZombieCorpse NearestCorpse(Vector3 from, float maxDistance);
    }

    /// <summary>Глобальные события модуля (UI, звук, аналитика подписываются здесь).</summary>
    public static class BossEvents
    {
        public static event Action<BossId> BossSummoned;      // кнопка/БТС: вызов принят, арена поднимается
        public static event Action<BossBase> BossSpawned;     // босс материализовался (конец подъёма арены ~1.3 с)
        public static event Action<BossBase> BossDefeated;
        public static event Action<BossId> ArenaTransitionStarted;
        public static event Action<BossId> ArenaReady;        // арена поднята, улица скрыта
        public static event Action ArenaReturnedToStreet;
        public static event Action<WeakPoint> WeakPointDestroyed;
        public static event Action GiantSpawned;
        public static event Action GiantTelegraph;           // старт телеграфа броска машины (1.2 с): звук giant_lift — AudioDirector
        public static event Action GiantCarReleased;         // машина отпущена: зона видна весь полёт
        public static event Action GiantCarLanded;
        public static event Action<Vector3> CanisterLaunched; // канистра Комбата покатилась: звук kombat_canister
        public static event Action<Vector3> CanisterExploded; // канистра взорвалась: звук boom_canister

        internal static void RaiseBossSummoned(BossId id) => BossSummoned?.Invoke(id);
        internal static void RaiseBossSpawned(BossBase b) => BossSpawned?.Invoke(b);
        internal static void RaiseBossDefeated(BossBase b) => BossDefeated?.Invoke(b);
        internal static void RaiseArenaTransitionStarted(BossId id) => ArenaTransitionStarted?.Invoke(id);
        internal static void RaiseArenaReady(BossId id) => ArenaReady?.Invoke(id);
        internal static void RaiseArenaReturned() => ArenaReturnedToStreet?.Invoke();
        internal static void RaiseWeakPointDestroyed(WeakPoint wp) => WeakPointDestroyed?.Invoke(wp);
        internal static void RaiseGiantSpawned() => GiantSpawned?.Invoke();
        internal static void RaiseGiantTelegraph() => GiantTelegraph?.Invoke();
        internal static void RaiseGiantCarReleased() => GiantCarReleased?.Invoke();
        internal static void RaiseGiantCarLanded() => GiantCarLanded?.Invoke();
        internal static void RaiseCanisterLaunched(Vector3 pos) => CanisterLaunched?.Invoke(pos);
        internal static void RaiseCanisterExploded(Vector3 pos) => CanisterExploded?.Invoke(pos);
    }
}
