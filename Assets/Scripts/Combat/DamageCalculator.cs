using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Расчёт урона одного попадания в терминах модуля боя.
    ///
    /// ИНТЕГРАЦИЯ (аудит A-2): собственные профили и таблицы удалены —
    /// все зоны/множители делегируются каноническому модулю Weapons
    /// (DamageFalloff + WeaponData.GetPelletPattern), числа — только из
    /// balance-spec через WeaponStatsTable. Здесь остаются только:
    /// отсечка за пределами поля (RangeZone.OutOfRange) и крит/бонус игрока.
    /// </summary>
    public static class DamageCalculator
    {
        /// <summary>Перевод зоны боя (4 зоны с OutOfRange) в зону канонического модуля (3 зоны).</summary>
        public static DistanceZone ToDistanceZone(float distance)
        {
            RangeZone zone = RangeZones.Of(distance);
            return zone == RangeZone.Near ? DistanceZone.Near
                 : zone == RangeZone.Mid ? DistanceZone.Mid
                 : DistanceZone.Far;
        }

        /// <summary>Множитель зоны для канонического профиля. За полем (>23,5) — 0.</summary>
        public static float ZoneMultiplier(FalloffProfile profile, float distance)
        {
            if (RangeZones.Of(distance) == RangeZone.OutOfRange) return 0f;
            return DamageFalloff.ZoneMultiplier(profile, ToDistanceZone(distance));
        }

        /// <summary>
        /// Дробовик «Гром»: число дробин и урон дробины по зоне — из
        /// канонических данных ствола (WeaponData.GetPelletPattern:
        /// ближняя 9×5, средняя 6×4, дальняя 3×3 по balance-spec §0.2).
        /// </summary>
        public static void ShotgunPellets(WeaponData data, float distance, out int pelletCount, out float perPellet)
        {
            if (RangeZones.Of(distance) == RangeZone.OutOfRange)
            {
                pelletCount = 0; perPellet = 0f;
                return;
            }
            data.GetPelletPattern(ToDistanceZone(distance), out pelletCount, out perPellet);
        }

        /// <summary>
        /// Итоговый урон попадания: профиль/дальность канонического ствола
        /// (для струй Flame/Acid — линейный спад RangeFactor; для остальных —
        /// зональный множитель × отсечка MaxRange через тот же RangeFactor)
        /// → крит → бонус урона игрока (кап бонуса ×3 — в Squad).
        /// </summary>
        public static float FinalDamage(WeaponDef weapon, float baseDamage, float distance,
                                        float playerDamageMultiplier, out bool isCrit)
        {
            WeaponData data = weapon.Data;
            float dmg;
            if (data.Falloff == FalloffProfile.Flame || data.Falloff == FalloffProfile.Acid)
            {
                dmg = baseDamage * DamageFalloff.RangeFactor(data, distance);
            }
            else
            {
                dmg = baseDamage * ZoneMultiplier(data.Falloff, distance);
                // RangeFactor для не-струйных профилей = 1 внутри MaxRange и 0 за ним.
                if (DamageFalloff.RangeFactor(data, distance) <= 0f) dmg = 0f;
            }
            isCrit = Random.value < CombatConfig.CritChance;
            if (isCrit) dmg *= CombatConfig.CritMultiplier;
            return dmg * playerDamageMultiplier;
        }
    }
}
