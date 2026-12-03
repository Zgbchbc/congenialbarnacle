using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Контекст одного попадания. Оружие только ОПИСЫВАЕТ воздействие;
    /// как цель применяет урон/эффекты (и, например, что яд «Ржавчины»
    /// игнорирует прибавку HP толстяков, а замороженный взрывается после
    /// оттаивания) — решает сторона зомби/боссов в своей реализации.
    /// </summary>
    public struct HitContext
    {
        public WeaponId SourceWeapon;
        public float Damage;
        public bool IsCritical;

        // Отброс «Якоря»: направление (горизонтальное) и дистанция; 0 = отброса нет.
        public Vector3 KnockbackDirection;
        public float KnockbackDistance;

        // Контроль.
        public float SlowPercent;       // доля замедления 0..1
        public float SlowDuration;
        public float FreezeDuration;    // полная заморозка («Мороз», 5-й стак)
        public float ImmobilizeDuration; // сеть «Тенёт»
        public float StaggerDuration;   // разовый сбой шага (столкновение «Якоря»)

        // ДоТ.
        public float BurnDps;
        public float BurnDuration;
        public float PoisonDps;
        public float PoisonDuration;

        // Стяжка сети: HasPull = true, цель плавно смещается к PullTo за PullDuration;
        // PullMaxDistance > 0 ограничивает длину смещения (толстяк: 0,6).
        public bool HasPull;
        public Vector3 PullTo;
        public float PullDuration;
        public float PullMaxDistance;

        public static HitContext DamageOnly(WeaponId source, float damage, bool crit = false)
        {
            return new HitContext { SourceWeapon = source, Damage = damage, IsCritical = crit };
        }
    }

    /// <summary>
    /// Цель для системы оружия: зомби, босс, Гигант, интерактив арен.
    /// Реализуется на стороне врагов; оружие о врагах больше ничего не знает.
    /// </summary>
    public interface IWeaponTarget
    {
        Transform transform { get; }
        Vector3 Position { get; }
        bool IsAlive { get; }
        bool IsBoss { get; }    // боссы: нет отброса/обездвиживания, свои правила сети
        bool IsGiant { get; }   // Гигант: правила как у босса для «Якоря» и сети
        bool IsFatty { get; }   // толстяк: отброс 1,2 вместо 2,5; сеть 0,9 с и стяжка 0,6
        bool IsAirborne { get; } // прыгун в прыжке: гарпун/сеть по нему не работают как по земле
        void ReceiveHit(in HitContext hit);
    }

    /// <summary>
    /// Маркер цели «только герой»: колонна и ворота. По дизайну v2 огонь по ним
    /// ведёт только герой (в мёртвом Combat-стеке это была ветка IsHero у
    /// Shooter: «прицел по колонне/воротам — темп и событие выстрела», а
    /// помощники туда не стреляли вовсе). Снаряды помощников о такую цель
    /// останавливаются как о стену — без урона.
    /// </summary>
    public interface IHeroOnlyTarget { }

    /// <summary>Общее правило доступа к целям для всех путей урона Weapons.</summary>
    public static class WeaponTargetRules
    {
        public static bool CanDamage(IWeaponTarget target, WeaponController shooter)
            => !(target is IHeroOnlyTarget) || (shooter != null && shooter.IsHeroOwned);
    }

    /// <summary>
    /// Реестр разрушаемых интерактивов (колонна/ворота) для механик, которые
    /// ищут цели НЕ физическим рейкастом: потоки («Факел»/«Ржавчина») ходят по
    /// реестру. В TargetRegistry интерактивы НЕ входят сознательно: иначе сеть
    /// «Тенёт» стягивала бы колонну к центру, «Ступа» выбирала бы её как
    /// «самую плотную группу», а взрывы по радиусу жгли бы ворота без прицела.
    /// Интерактивы регистрируются сами (Awake/OnEnable на стороне Destruction).
    /// </summary>
    public static class DestructibleRegistry
    {
        public static readonly List<IWeaponTarget> All = new List<IWeaponTarget>(2);

        public static void Register(IWeaponTarget target)
        {
            if (target != null && !All.Contains(target))
                All.Add(target);
        }

        public static void Unregister(IWeaponTarget target)
        {
            if (target != null)
                All.Remove(target);
        }

        public static void Clear() => All.Clear();
    }

    /// <summary>
    /// Реестр живых целей. Нужен механикам без физики: сеть (стяжка группы),
    /// «Ступа» (самая плотная группа), цепь «Искры», взрывы по радиусу,
    /// столкновения отброса «Якоря». Цели регистрируются при спавне
    /// и снимаются при смерти/деспавне (OnEnable/OnDisable врагов).
    /// </summary>
    public static class TargetRegistry
    {
        public static readonly List<IWeaponTarget> All = new List<IWeaponTarget>(64);

        public static void Register(IWeaponTarget target)
        {
            if (target != null && !All.Contains(target))
                All.Add(target);
        }

        public static void Unregister(IWeaponTarget target)
        {
            if (target != null)
                All.Remove(target);
        }

        public static void Clear() => All.Clear();

        /// <summary>Живые цели в радиусе от точки (по горизонтальной дистанции поля).</summary>
        public static void QueryRadius(Vector3 center, float radius, List<IWeaponTarget> buffer)
        {
            buffer.Clear();
            float r2 = radius * radius;
            for (int i = 0; i < All.Count; i++)
            {
                IWeaponTarget t = All[i];
                if (t == null || !t.IsAlive) continue;
                Vector3 d = t.Position - center;
                d.y = 0f;
                if (d.sqrMagnitude <= r2)
                    buffer.Add(t);
            }
        }

        /// <summary>Ближайшая живая цель к точке, исключая заданную (и уже поражённых).</summary>
        public static IWeaponTarget FindNearest(Vector3 center, float maxDistance,
            IWeaponTarget excludeA, ICollection<IWeaponTarget> excludeSet = null)
        {
            IWeaponTarget best = null;
            float bestSq = maxDistance * maxDistance;
            for (int i = 0; i < All.Count; i++)
            {
                IWeaponTarget t = All[i];
                if (t == null || !t.IsAlive || t == excludeA) continue;
                if (excludeSet != null && excludeSet.Contains(t)) continue;
                Vector3 d = t.Position - center;
                d.y = 0f;
                float sq = d.sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = t;
                }
            }
            return best;
        }
    }
}
