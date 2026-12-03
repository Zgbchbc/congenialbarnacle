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
}
