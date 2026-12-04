using UnityEngine;
using LastFrontier.Combat;

namespace LastFrontier.Weapons
{
    /// <summary>Зоны дистанции поля (balance-spec-agent.md §0.2).</summary>
    public enum DistanceZone
    {
        Near, // 0–8 юнитов от стрелка
        Mid,  // 8–15
        Far   // 15–23
    }

    /// <summary>
    /// Падение урона по зонам. Считается в момент ПОПАДАНИЯ по фактической
    /// дистанции стрелок → цель (balance-spec §3).
    /// Крит — глобальное правило игры (база знаний §2): 15%, ×2.
    /// </summary>
    public static class DamageFalloff
    {
        public const float NearZoneEnd = 8f;
        public const float MidZoneEnd = 15f;
        public const float FieldLength = 23.5f;

        public const float CritChance = 0.15f;
        public const float CritFactor = 2f;

        public static DistanceZone GetZone(float distance)
        {
            if (distance < NearZoneEnd) return DistanceZone.Near;
            if (distance < MidZoneEnd) return DistanceZone.Mid;
            return DistanceZone.Far;
        }

        /// <summary>Множитель урона профиля по зоне (для Flame/Acid — см. RangeFactor).</summary>
        public static float ZoneMultiplier(FalloffProfile profile, DistanceZone zone)
        {
            switch (profile)
            {
                case FalloffProfile.Bullet:
                    return zone == DistanceZone.Near ? 1f : zone == DistanceZone.Mid ? 0.95f : 0.85f;
                case FalloffProfile.Disc:
                    return zone == DistanceZone.Near ? 1f : zone == DistanceZone.Mid ? 0.85f : 0.70f;
                case FalloffProfile.Beam:
                    return zone == DistanceZone.Far ? 0.9f : 1f;
                case FalloffProfile.Pellet:
                case FalloffProfile.Piercing:
                case FalloffProfile.Rocket:
                default:
                    return 1f; // у «Грома» падение зашито в число/урон дробин по зонам
            }
        }

        /// <summary>
        /// Спад струй по дистанции: ×1,0 до FullRange, линейно до 0 на MaxRange,
        /// дальше снаряд/струя не достаёт («Факел» 10→14, «Ржавчина» 7→11).
        /// </summary>
        public static float RangeFactor(WeaponData data, float distance)
        {
            if (data.MaxRange > 0f && distance > data.MaxRange) return 0f;
            if (data.FullRange <= 0f || distance <= data.FullRange) return 1f;
            if (data.MaxRange <= data.FullRange) return 1f;
            return Mathf.Clamp01(1f - (distance - data.FullRange) / (data.MaxRange - data.FullRange));
        }

        /// <summary>
        /// Разброс по ОДИНОЧНОЙ цели (balance-spec §2.3/§2.14/§2.21): пули,
        /// ушедшие в разброс, в толпу не штрафуются — находят соседей.
        /// Поэтому промах бросается только если цель изолирована.
        /// </summary>
        public static bool RollSpreadMiss(WeaponData data, DistanceZone zone, bool targetIsIsolated)
        {
            // v3: при включённом угловом разбросе кубик промаха отключён —
            // промах решает геометрия выстрела (SpreadAngleDeg), а не таблица.
            if (CombatConfig.UseAngularSpread) return false;
            if (!targetIsIsolated) return false;
            float chance = zone == DistanceZone.Mid ? data.SpreadMidMissChance
                         : zone == DistanceZone.Far ? data.SpreadFarMissChance
                         : 0f;
            return chance > 0f && Random.value < chance;
        }

        public static bool IsIsolated(IWeaponTarget target, float neighbourRadius = 2f)
        {
            int neighbours = 0;
            for (int i = 0; i < TargetRegistry.All.Count; i++)
            {
                IWeaponTarget t = TargetRegistry.All[i];
                if (t == null || t == target || !t.IsAlive) continue;
                Vector3 d = t.Position - target.Position;
                d.y = 0f;
                if (d.sqrMagnitude <= neighbourRadius * neighbourRadius)
                    neighbours++;
            }
            return neighbours == 0;
        }
    }
}
