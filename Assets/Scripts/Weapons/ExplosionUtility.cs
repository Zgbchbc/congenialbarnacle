using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Контекст стрелка для урона из снарядов/эффектов: бонусы игрока
    /// (+урон от ворот/панели применяется на стороне WeaponController)
    /// и параметры крита. Передаётся в снаряды при спавне.
    /// </summary>
    public struct WeaponFireContext
    {
        public float DamageMultiplier;
        public WeaponController Shooter;

        public bool RollCrit() => Random.value < DamageFalloff.CritChance;

        public float ApplyCrit(float damage, bool crit)
            => crit ? damage * DamageFalloff.CritFactor : damage;
    }

    /// <summary>
    /// Взрывы по радиусу (горизонтальная дистанция поля).
    /// «Комета»: полный урон до R2,2, спад до 0 на R4 (balance-spec §2.9).
    /// «Ступа»: полный урон до R2,6, спад до 0 на R4,5 (§2.15).
    /// «Пекло»: объёмный взрыв — БЕЗ падения внутри облака (new-weapons-2 §2.20),
    /// для него — ExplodeFlat.
    /// </summary>
    public static class ExplosionUtility
    {
        private static readonly List<IWeaponTarget> Buffer = new List<IWeaponTarget>(32);

        /// <summary>
        /// Взрыв канонического оружейного стека: позиция, ствол-источник.
        /// Подписчик — AudioDirector (boom_rocket/boom_mortar/boom_peklo).
        /// Раньше взрывы ничего не публиковали — «Комета»/«Ступа»/«Пекло»
        /// взрывались в тишине (ревью AV §1.2, главный пробел №1).
        /// </summary>
        public static event System.Action<Vector3, WeaponId> Exploded;

        public static void Explode(Vector3 center, float damage, float fullRadius, float maxRadius,
            WeaponId source, in WeaponFireContext ctx, IWeaponTarget exclude = null)
        {
            if (damage <= 0f || maxRadius <= 0f) return;
            Exploded?.Invoke(center, source);
            TargetRegistry.QueryRadius(center, maxRadius, Buffer);
            for (int i = 0; i < Buffer.Count; i++)
            {
                IWeaponTarget t = Buffer[i];
                if (t == exclude) continue;
                Vector3 d = t.Position - center;
                d.y = 0f;
                float dist = d.magnitude;
                float factor = dist <= fullRadius
                    ? 1f
                    : Mathf.Clamp01(1f - (dist - fullRadius) / Mathf.Max(0.01f, maxRadius - fullRadius));
                if (factor <= 0f) continue;
                bool crit = ctx.RollCrit();
                float dmg = ctx.ApplyCrit(damage * factor * ctx.DamageMultiplier, crit);
                t.ReceiveHit(HitContext.DamageOnly(source, dmg, crit));
            }
        }

        /// <summary>Объёмный взрыв без падения по радиусу («Пекло»: внутри облака все получают одинаково).</summary>
        public static void ExplodeFlat(Vector3 center, float damage, float radius,
            WeaponId source, in WeaponFireContext ctx)
        {
            if (damage <= 0f || radius <= 0f) return;
            Exploded?.Invoke(center, source);
            TargetRegistry.QueryRadius(center, radius, Buffer);
            for (int i = 0; i < Buffer.Count; i++)
            {
                IWeaponTarget t = Buffer[i];
                bool crit = ctx.RollCrit();
                float dmg = ctx.ApplyCrit(damage * ctx.DamageMultiplier, crit);
                t.ReceiveHit(HitContext.DamageOnly(source, dmg, crit));
            }
        }
    }
}
