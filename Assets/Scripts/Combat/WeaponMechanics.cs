using System.Collections.Generic;
using LastFrontier.Entities;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Особые механики стволов при попадании. Все числа — knowledge-base §2 /
    /// balance-spec. Общие пути (пули, пробитие) — здесь же; состояние облака
    /// «Пекла» и подствольника «Ключа» живёт в Shooter (своё на стрелка).
    /// Буферы статические и переиспользуемые — ноль аллокаций в кадре боя.
    /// </summary>
    public static class WeaponMechanics
    {
        static readonly List<IZombieTarget> _buffer = new List<IZombieTarget>(32);
        static readonly List<IZombieTarget> _buffer2 = new List<IZombieTarget>(32);

        static StatusEffects Fx(IZombieTarget z) => z.Transform.GetComponent<StatusEffects>();

        static float Distance(Shooter owner, IZombieTarget z)
        {
            return Mathf.Abs(owner.transform.position.z - z.Position.z);
        }

        /// <summary>Базовое попадание: урон с зоной/критом/бонусом + событие для VFX/SFX.</summary>
        public static void DealHit(Shooter owner, WeaponDef w, IZombieTarget target, float damageScale = 1f, DamageKind kind = DamageKind.Bullet)
        {
            float dist = Distance(owner, target);
            float dmg = DamageCalculator.FinalDamage(w, w.Damage * damageScale, dist,
                                                     owner.DamageMultiplier, out bool crit);
            bool died = target.ApplyDamage(dmg, kind);
            CombatEvents.RaiseHit(owner, target, dmg, crit, died);
        }

        /// <summary>Точка входа из Projectile: снаряд долетел до переднего зомби линии.</summary>
        public static void OnProjectileHit(Projectile p, IZombieTarget target)
        {
            var w = p.Weapon;
            var owner = p.Owner;
            var alive = CombatServices.Zombies.Alive;

            // «Гром» в каноническом стеке — не механика, а профиль дробин (Pellet).
            if (w.Falloff == FalloffProfile.Pellet)
            {
                FireShotgun(owner, w, target, alive);
                return;
            }

            // Механики — канонические (Weapons.WeaponMechanic, интеграция A-2).
            switch (w.Mechanic)
            {
                case WeaponMechanic.Ricochet:
                    // Диск: 100% первой цели, рикошеты по соседним линиям 65% и 40%.
                    DealHit(owner, w, target, 1f, DamageKind.Disc);
                    Ricochet(owner, w, target, p.Lane - 1, 0.65f, alive);
                    Ricochet(owner, w, target, p.Lane + 1, 0.40f, alive);
                    break;

                case WeaponMechanic.Harpoon:
                    FireHarpoon(owner, w, target, alive);
                    break;

                case WeaponMechanic.Focus:
                    // «Швейка»: счётчик per-target у стрелка; каждый 6-й в ТУ ЖЕ цель +14; смена цели сбрасывает.
                    DealHit(owner, w, target);
                    if (owner.RegisterFocusHit(target))
                        target.ApplyDamage(14f * owner.DamageMultiplier, DamageKind.Bullet);
                    break;

                case WeaponMechanic.Frost:
                    DealHit(owner, w, target, 1f, DamageKind.Cryo);
                    Fx(target)?.ApplyCryoHit();
                    break;

                case WeaponMechanic.Chain:
                    // «Искра»: урон + замедление 30%/1.5 с; цепь — ASSUMPTION: переход на
                    // ближайшего соседа в радиусе 2.5 с уроном 50% (в базе знаний зафиксированы
                    // только «цепь + замедление» без чисел — сверить с balance-spec §«Искра»).
                    DealHit(owner, w, target, 1f, DamageKind.Electric);
                    Fx(target)?.ApplyChainSlow();
                    ChainToNeighbor(owner, w, target, alive);
                    break;

                case WeaponMechanic.GrenadeBounce:
                    // «Прыгун»: прямое попадание 30 + взрыв 50% (15). В упор (ближняя
                    // дистанция до взведения, ASSUMPTION порог 3 юн.) взрыва нет —
                    // только 30% кинетики. Отскок гранаты в полёте — VFX/Enemies.
                    {
                        float dist = Distance(owner, target);
                        if (dist < 3f)
                        {
                            DealHit(owner, w, target, 0.3f, DamageKind.Bullet);
                        }
                        else
                        {
                            DealHit(owner, w, target, 1f, DamageKind.Bullet);
                            Explode(owner, target.Position, w.Damage * 0.5f, 1.6f, 2.6f, 0.5f, DamageKind.Explosion);
                        }
                    }
                    break;

                default:
                    // «Комета»: отдельной механики в каноническом стеке нет — взрыв
                    // задан данными ствола (ExplosionDamage/радиусы): 85 в точке,
                    // центр 100%, к краю спад до 45% (balance-spec §«Комета»).
                    if (w.Data.ExplosionDamage > 0f)
                    {
                        Explode(owner, target.Position, w.Data.ExplosionDamage,
                                w.Data.ExplosionFullRadius, w.Data.ExplosionMaxRadius, 0.45f,
                                DamageKind.Explosion);
                        break;
                    }
                    // Обычные пули, болт, рельса, «Игла» (пробитие обрабатывает Projectile);
                    // «Пекло»/«Тенёта»/«Ступа» стреляют не снарядом пула (см. Shooter).
                    DealHit(owner, w, target);
                    break;
            }
        }

        static void Ricochet(Shooter owner, WeaponDef w, IZombieTarget from, int lane, float scale, IReadOnlyList<IZombieTarget> alive)
        {
            if (lane < 0 || lane >= CombatConfig.LaneCount) return;
            var next = Targeting.FrontInLane(alive, lane);
            if (next != null && next != from) DealHit(owner, w, next, scale, DamageKind.Disc);
        }

        /// <summary>
        /// «Гром»: дробины по зонам в переднего зомби; лишние дробины (если цель
        /// умерла раньше, чем кончились дробины) задевают следующего зомби той
        /// же линии (balance-spec §0.2).
        /// </summary>
        public static void FireShotgun(Shooter owner, WeaponDef w, IZombieTarget front, IReadOnlyList<IZombieTarget> alive)
        {
            float dist = Distance(owner, front);
            DamageCalculator.ShotgunPellets(w.Data, dist, out int pellets, out float perPellet);
            Targeting.CollectInLane(alive, owner.CurrentLane, _buffer);
            _buffer.Sort((a, b) => b.Position.z.CompareTo(a.Position.z)); // передние первыми

            int idx = 0;
            for (int i = 0; i < pellets && idx < _buffer.Count; i++)
            {
                var z = _buffer[idx];
                float dmg = perPellet * owner.DamageMultiplier;
                if (Random.value < CombatConfig.CritChance) dmg *= CombatConfig.CritMultiplier;
                bool died = z.ApplyDamage(dmg, DamageKind.Pellet);
                CombatEvents.RaiseHit(owner, z, dmg, false, died);
                if (died) idx++;
            }
        }

        /// <summary>
        /// «Якорь»: 34 урона; отброс цели на 2.5 юн. (Толстяк 1.2); на пути
        /// отброса цель таранит своих — 17 урона каждому задетому; босса/Гиганта
        /// не двигает, по ним +50% урона.
        /// </summary>
        static void FireHarpoon(Shooter owner, WeaponDef w, IZombieTarget target, IReadOnlyList<IZombieTarget> alive)
        {
            if (target.IsBossLike)
            {
                DealHit(owner, w, target, 1.5f, DamageKind.Harpoon);
                return;
            }
            DealHit(owner, w, target, 1f, DamageKind.Harpoon);

            float kb = target.IsFatty ? 1.2f : 2.5f;
            float zFrom = target.Position.z;
            float zTo = zFrom - kb; // отброс от героя — к спавну (−z)
            Targeting.CollectInRadius(alive, target.Position, kb + target.BodyRadius, _buffer2);
            for (int i = 0; i < _buffer2.Count; i++)
            {
                var other = _buffer2[i];
                if (other == target || !other.IsAlive) continue;
                if (other.Position.z <= zFrom && other.Position.z >= zTo &&
                    Mathf.Abs(other.Position.x - target.Position.x) < 0.8f)
                {
                    other.ApplyDamage(17f * owner.DamageMultiplier, DamageKind.Harpoon);
                }
            }
            target.ApplyKnockback(kb);
        }

        static void ChainToNeighbor(Shooter owner, WeaponDef w, IZombieTarget from, IReadOnlyList<IZombieTarget> alive)
        {
            Targeting.CollectInRadius(alive, from.Position, 2.5f, _buffer2);
            IZombieTarget best = null; float bestD = float.MaxValue;
            for (int i = 0; i < _buffer2.Count; i++)
            {
                var z = _buffer2[i];
                if (z == from) continue;
                float d = (z.Position - from.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = z; }
            }
            if (best != null)
            {
                DealHit(owner, w, best, 0.5f, DamageKind.Electric);
                Fx(best)?.ApplyChainSlow();
            }
        }

        /// <summary>Взрыв по площади: полный урон в радиусе fullRadius, спад к краю outerRadius. «Комета»: центр 100%, бока 45%, радиус полного урона 2.2.</summary>
        public static void Explode(Shooter owner, Vector3 center, float damage, float fullRadius, float outerRadius, float edgeScale, DamageKind kind)
        {
            // Событие взрыва наружу (звук boom_* — AudioDirector). Раньше Explode
            // ничего не публиковал, и все взрывы игры были беззвучны (ревью AV §1.2).
            CombatEvents.RaiseExplosion(center, owner != null && owner.Weapon != null ? owner.Weapon.Id : 0);
            var alive = CombatServices.Zombies.Alive;
            Targeting.CollectInRadius(alive, center, outerRadius, _buffer);
            for (int i = 0; i < _buffer.Count; i++)
            {
                var z = _buffer[i];
                float d = Vector3.Distance(z.Position, center);
                float scale = d <= fullRadius ? 1f : Mathf.Lerp(1f, edgeScale, (d - fullRadius) / Mathf.Max(0.01f, outerRadius - fullRadius));
                float dmg = damage * scale * owner.DamageMultiplier;
                bool died = z.ApplyDamage(dmg, kind);
                CombatEvents.RaiseHit(owner, z, dmg, false, died);
            }
        }

        /// <summary>Сеть «Тенёт»: стяжка в кучу за 0.3 с (позиции — модуль Enemies по событию) + обездвиживание/замедление через StatusEffects.</summary>
        public static void DeployNet(Shooter owner, Vector3 center)
        {
            var alive = CombatServices.Zombies.Alive;
            Targeting.CollectInRadius(alive, center, 1.8f, _buffer); // сеть Ø3.6
            for (int i = 0; i < _buffer.Count; i++)
            {
                var z = _buffer[i];
                Fx(z)?.ApplyNet(z.IsBossLike, z.IsFatty);
            }
            CombatEvents.RaiseNetDeployed(owner, center, _buffer);
        }
    }
}
