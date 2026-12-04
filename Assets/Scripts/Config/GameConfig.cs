using UnityEngine;

namespace LastFrontier.Config
{
    /// <summary>
    /// Единая точка игровых констант. Числа — только из balance-spec-agent.md
    /// и difficulty-spec.md (правило команды: баланс — единственный источник чисел).
    /// Создаётся как ассет: Create > LastFrontier > GameConfig, кладётся в
    /// Assets/ScriptableObjects/GameConfig.asset и назначается в GameManager.
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "LastFrontier/GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        [Header("Поле и линии (мировые координаты, как в HTML-версии)")]
        [Tooltip("X трёх линий; поле x ∈ [-4.5, 4.5]")]
        public float[] LaneX = { -2.3f, 0f, 2.3f };
        public float HeroZ = 6.2f;
        public float ZombieSpawnZ = -17f;
        public float FieldFarZ = -20f;

        [Header("Цикл БТС (50+50)")]
        public float WavePhaseSeconds = 50f;
        public float BossWindowSeconds = 50f;
        [Tooltip("Задержка материализации босса после вызова (подъём арены), с")]
        public float BossMaterializeDelay = 1.3f;

        [Header("Базовые числа зомби (difficulty-spec §1)")]
        public float ZombieBaseHp = 30f;
        public float ZombieBaseSpeed = 1.14f;
        public float ZombieSpeedGrowthPerMinute = 0.132f;
        public float ZombieSpeedGrowthCap = 0.78f;
        [Tooltip("Рост HP до 5-й минуты, доля/мин")]
        public float HpGrowthEarly = 0.22f;
        [Tooltip("Рост HP после 5-й минуты, доля/мин от достигнутого")]
        public float HpGrowthLate = 0.12f;
        public float HpGrowthKneeMinutes = 5f;

        [Header("Боссы: HP = ZombieBaseHp(t) * Mul * (1 + 0.8 * помощники)")]
        public float BossHelperHpFactor = 0.8f;

        [Header("Поле v3: разделитель и ряд колонн наград (v3-gameplay-tech §2)")]
        [Tooltip("X разделителя между зоной зомби и зоной наград")]
        public float DividerX = 3.35f;
        [Tooltip("X ряда колонн наград у правой кромки поля")]
        public float RewardColumnX = 4.35f;
        [Tooltip("Z шести слотов ряда; слот 0 — ближний (активный)")]
        public float[] RewardSlotZ = { 4.6f, 1.2f, -2.2f, -5.6f, -9.0f, -12.4f };
        public int RewardVisibleSlots = 6;

        [Header("Увечья v3 (Q3): падение безногого и HP Ползуна")]
        [Tooltip("Триггер падения безногого в Ползуна; дефолт — периодический шанс")]
        public FallTriggerMode FallTrigger = FallTriggerMode.PeriodicChance;
        [Tooltip("HP после превращения в Ползуна; дефолт — решение Wright: остаток минус 10%")]
        public CrawlerHpPolicy CrawlerHp = CrawlerHpPolicy.RemainingMinus10Percent;

        [Header("Пулы (капы из performance-budget)")]
        public int ProjectilePoolCap = 90;
        public int ParticlePoolCap = 130;

        public int LaneCount
        {
            get { return LaneX != null ? LaneX.Length : 0; }
        }

        public float BtsCycleSeconds
        {
            get { return WavePhaseSeconds + BossWindowSeconds; }
        }
    }

    /// <summary>
    /// Триггер падения безногого зомби (шов Q3 — оба кандидата концепции за
    /// одним переключателем; частота/порог — числа баланса в ZombieAgent).
    /// </summary>
    public enum FallTriggerMode
    {
        PeriodicChance,   // случайный шанс на отрезке пути (периодическая проверка)
        DamageThreshold   // порог накопленного урона с активации
    }

    /// <summary>
    /// Политика HP при превращении безногого в Ползуна. Дефолт — решение
    /// Wright (2026-12-03): текущий остаток HP минус 10%. Пересчёт MaxHp по
    /// множителю Ползуна дефолтом НЕ является.
    /// </summary>
    public enum CrawlerHpPolicy
    {
        RemainingMinus10Percent,
        MaxHpMultiplier
    }
}
