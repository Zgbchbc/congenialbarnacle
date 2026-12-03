using UnityEngine;
using LastFrontier.Config;

namespace LastFrontier.Core
{
    /// <summary>
    /// Кривые сложности забега (difficulty-spec §1.4 и §1.1).
    /// Статика без состояния: на входе — секунды от старта забега.
    /// </summary>
    public static class DifficultyCurve
    {
        /// <summary>
        /// Базовое HP обычного зомби на минуте забега.
        /// Кусочная кривая вместо старых линейных +45%/мин (те к 10-й минуте
        /// давали приток HP толпы ~417/с при достижимом DPS игрока 230–290
        /// и убивали забег независимо от скилла):
        /// 0–5 мин: +22%/мин (к 5-й минуте x2.10);
        /// после 5 мин: +12%/мин от достигнутого (к 10-й x3.36 базы = 101 HP).
        /// </summary>
        public static float ZombieBaseHp(GameConfig cfg, float runSeconds)
        {
            float minutes = Mathf.Max(0f, runSeconds) / 60f;
            float knee = cfg.HpGrowthKneeMinutes;
            if (minutes <= knee)
            {
                return cfg.ZombieBaseHp * (1f + cfg.HpGrowthEarly * minutes);
            }
            float atKnee = 1f + cfg.HpGrowthEarly * knee;
            float grown = atKnee * (1f + cfg.HpGrowthLate * (minutes - knee));
            return cfg.ZombieBaseHp * grown;
        }

        /// <summary>Базовая скорость толпы, м/с: 1.14 + min(0.78; 0.132 * минуты).</summary>
        public static float ZombieBaseSpeed(GameConfig cfg, float runSeconds)
        {
            float minutes = Mathf.Max(0f, runSeconds) / 60f;
            float growth = Mathf.Min(cfg.ZombieSpeedGrowthCap,
                                     cfg.ZombieSpeedGrowthPerMinute * minutes);
            return cfg.ZombieBaseSpeed + growth;
        }

        /// <summary>
        /// HP босса: zHpBase(t) * mul * (1 + 0.8 * число помощников).
        /// Без масштабирования от помощников TTK босса падал с ~22 с
        /// в первом цикле до ~5 с в поздних (difficulty-spec §3).
        /// </summary>
        public static float BossHp(GameConfig cfg, float runSeconds, float mul, int helperCount)
        {
            float helpers = 1f + cfg.BossHelperHpFactor * Mathf.Max(0, helperCount);
            return ZombieBaseHp(cfg, runSeconds) * mul * helpers;
        }
    }
}
