using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Combat
{
    // =====================================================================
    // АДАПТЕР (интеграция, аудит A-2). Канонический стек оружия — модуль
    // Weapons: числа живут ТОЛЬКО в Weapons/WeaponStatsTable.cs, данные —
    // в Weapons.WeaponData. Бывшая параллельная таблица Combat (свои
    // FalloffProfile/WeaponMechanic и таблица WeaponTable.All с числами)
    // УДАЛЕНА, чтобы баланс не жил в двух местах.
    //
    // Combat.WeaponDef оставлен как тонкий адаптер для Shooter/Projectile/
    // CombatEvents: он оборачивает канонический WeaponData и отдаёт поля
    // в терминах боевой системы. Новые механики и числа — только в Weapons.
    // =====================================================================

    /// <summary>Адаптер над каноническим Weapons.WeaponData для модуля боя.</summary>
    public sealed class WeaponDef
    {
        /// <summary>Канонические данные ствола (модуль Weapons).</summary>
        public readonly WeaponData Data;

        internal WeaponDef(WeaponData data)
        {
            Data = data;
        }

        public int Id => (int)Data.Id;
        public WeaponId WeaponId => Data.Id;
        public string Name => Data.DisplayName;
        public char Tier => Data.Tier == WeaponTier.A ? 'A' : Data.Tier == WeaponTier.B ? 'B' : 'C';
        public float Damage => Data.Damage;
        public float FireRate => Data.FireRate;

        /// <summary>
        /// Выстрелов в магазине. Для «Иглы» (MagazineSize = 0, предел — перегрев)
        /// адаптер отдаёт 60 тиков по 0,1 с = 6 с огня: Shooter ведёт тепло
        /// «Иглы» своим счётчиком, а магазин ему нужен только как предохранитель.
        /// </summary>
        public int Magazine => Data.MagazineSize > 0 ? Data.MagazineSize : 60;

        /// <summary>
        /// Пауза перезарядки. Для «Иглы» перезарядки нет (ReloadTime = 0) —
        /// её роль играет остывание после перегрева (CooldownTime).
        /// </summary>
        public float ReloadSeconds => Data.ReloadTime > 0f ? Data.ReloadTime : Data.CooldownTime;

        public FalloffProfile Falloff => Data.Falloff;
        public WeaponMechanic Mechanic => Data.Mechanic;
        /// <summary>Жёсткий предел дальности; 0 = без отсечки (в пределах поля).</summary>
        public float MaxRange => Data.MaxRange;
    }

    /// <summary>
    /// Таблица стволов модуля боя: строится из канонической
    /// Weapons.WeaponStatsTable (единственный источник чисел) — каждая строка
    /// превращается в runtime-WeaponData, обёрнутый адаптером WeaponDef.
    /// </summary>
    public static class WeaponTable
    {
        public const int TotalWeapons = 21; // = Weapons.WeaponCollection.TotalWeapons

        private static WeaponDef[] _all;

        public static WeaponDef[] All
        {
            get
            {
                if (_all == null) Build();
                return _all;
            }
        }

        public static WeaponDef ById(int id)
        {
            var all = All;
            for (int i = 0; i < all.Length; i++)
                if (all[i].Id == id) return all[i];
            return all[0];
        }

        public static WeaponDef ById(WeaponId id) => ById((int)id);

        private static void Build()
        {
            var rows = WeaponStatsTable.All;
            _all = new WeaponDef[rows.Length];
            for (int i = 0; i < rows.Length; i++)
                _all[i] = new WeaponDef(ToData(rows[i]));
        }

        /// <summary>Строка эталонной таблицы → runtime-WeaponData (поля 1:1).</summary>
        private static WeaponData ToData(WeaponStatsTable.Row r)
        {
            var d = ScriptableObject.CreateInstance<WeaponData>();
            d.name = "WeaponData_" + r.Id;
            d.Id = r.Id;
            d.DisplayName = r.DisplayName;
            d.Tier = r.Tier;
            d.Mechanic = r.Mechanic;
            d.Damage = r.Damage;
            d.FireRate = r.FireRate;
            d.MagazineSize = r.MagazineSize;
            d.ReloadTime = r.ReloadTime;
            d.ProjectilesPerShot = r.ProjectilesPerShot;
            d.Falloff = r.Falloff;
            d.MaxRange = r.MaxRange;
            d.FullRange = r.FullRange;
            d.SpreadMidMissChance = r.SpreadMidMissChance;
            d.SpreadFarMissChance = r.SpreadFarMissChance;
            d.ProjectileSpeed = r.ProjectileSpeed;
            d.PelletCountNear = r.PelletCountNear;
            d.PelletDamageNear = r.PelletDamageNear;
            d.PelletCountMid = r.PelletCountMid;
            d.PelletDamageMid = r.PelletDamageMid;
            d.PelletCountFar = r.PelletCountFar;
            d.PelletDamageFar = r.PelletDamageFar;
            d.ExplosionDamage = r.ExplosionDamage;
            d.ExplosionFullRadius = r.ExplosionFullRadius;
            d.ExplosionMaxRadius = r.ExplosionMaxRadius;
            d.BurnDps = r.BurnDps;
            d.BurnDuration = r.BurnDuration;
            d.PoisonDps = r.PoisonDps;
            d.PoisonDuration = r.PoisonDuration;
            d.SlowPercent = r.SlowPercent;
            d.SlowDuration = r.SlowDuration;
            d.ChainCount = r.ChainCount;
            d.ChainDamageFactor = r.ChainDamageFactor;
            d.ChainRange = r.ChainRange;
            d.FrostSlowPerStack = r.FrostSlowPerStack;
            d.FrostMaxStacks = r.FrostMaxStacks;
            d.FreezeDuration = r.FreezeDuration;
            d.FrostStackDecayTime = r.FrostStackDecayTime;
            d.FocusEveryNHit = r.FocusEveryNHit;
            d.FocusBonusDamage = r.FocusBonusDamage;
            d.Pierce = r.Pierce;
            d.RicochetMaxHits = r.RicochetMaxHits;
            d.RicochetDamageFactors = r.RicochetDamageFactors;
            d.RicochetRange = r.RicochetRange;
            d.UnarmedDamageFactor = r.UnarmedDamageFactor;
            d.ArmAfterFieldFraction = r.ArmAfterFieldFraction;
            d.ProjectileGravity = r.ProjectileGravity;
            d.TelegraphTime = r.TelegraphTime;
            d.HeatCapacity = r.HeatCapacity;
            d.CooldownTime = r.CooldownTime;
            d.ChargeRatePerSecond = r.ChargeRatePerSecond;
            d.ChargeMax = r.ChargeMax;
            d.KnockbackDistance = r.KnockbackDistance;
            d.KnockbackFattyDistance = r.KnockbackFattyDistance;
            d.CollisionDamage = r.CollisionDamage;
            d.CollisionStaggerTime = r.CollisionStaggerTime;
            d.BossDamageFactor = r.BossDamageFactor;
            d.NetRadius = r.NetRadius;
            d.NetDeployRange = r.NetDeployRange;
            d.NetImmobilizeDuration = r.NetImmobilizeDuration;
            d.NetFattyImmobilizeDuration = r.NetFattyImmobilizeDuration;
            d.NetFattyPullDistance = r.NetFattyPullDistance;
            d.NetPullDuration = r.NetPullDuration;
            d.NetBossSlowPercent = r.NetBossSlowPercent;
            d.CloudRadius = r.CloudRadius;
            d.CloudLifetime = r.CloudLifetime;
            d.SubPellets = r.SubPellets;
            d.SubPelletDamage = r.SubPelletDamage;
            d.SubCharges = r.SubCharges;
            d.SubReloadTime = r.SubReloadTime;
            d.SubTriggerRange = r.SubTriggerRange;
            return d;
        }
    }
}
