using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Данные одного ствола (ScriptableObject).
    /// ВСЕ числа — только из balance-spec-agent.md (стволы 1–17) и
    /// new-weapons-2-spec.md (стволы 18–21). Эталонные значения лежат в
    /// WeaponStatsTable; ассеты генерируются из неё редактором
    /// (меню Last Frontier ▸ Build Weapon Assets) и сверяются валидатором.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponData", menuName = "Last Frontier/Weapon Data", order = 1)]
    public sealed class WeaponData : ScriptableObject
    {
        [Header("Идентификация")]
        public WeaponId Id = WeaponId.None;
        public string DisplayName = "";
        public WeaponTier Tier = WeaponTier.A;
        public WeaponMechanic Mechanic = WeaponMechanic.None;

        [Header("Базовый баланс (balance-spec §1)")]
        [Tooltip("Урон одного снаряда/тика/дробины ближней зоны")]
        public float Damage = 10f;
        [Tooltip("Выстрелов (тиков) в секунду внутри магазина")]
        public float FireRate = 1f;
        [Tooltip("Выстрелов в магазине; 0 = без магазина (перегрев «Иглы»)")]
        public int MagazineSize = 1;
        [Tooltip("Пауза автоматической перезарядки, с; 0 = перезарядки нет (взвод арбалета в темпе)")]
        public float ReloadTime = 0f;
        [Tooltip("Снарядов за один выстрел (2 = залп револьверов)")]
        public int ProjectilesPerShot = 1;

        [Header("Дистанция")]
        public FalloffProfile Falloff = FalloffProfile.Bullet;
        [Tooltip("Жёсткий предел дальности, юниты; 0 = предел поля (23,5)")]
        public float MaxRange = 0f;
        [Tooltip("Для Flame/Acid: дистанция полного урона; дальше — линейный спад до 0 на MaxRange")]
        public float FullRange = 0f;
        [Tooltip("Шанс промаха по ОДИНОЧНОЙ цели на средней зоне (разброс «Жала»)")]
        public float SpreadMidMissChance = 0f;
        [Tooltip("Шанс промаха по ОДИНОЧНОЙ цели на дальней зоне")]
        public float SpreadFarMissChance = 0f;
        /// <summary>v3: собственный конус ствола, градусы. Честный угловой разброс,
        /// применяемый WeaponController поверх направления выстрела в момент выстрела
        /// (замена кубика промаха при CombatConfig.UseAngularSpread). 0 = ствол точный.
        /// Значения по стволам — за балансом; в WeaponStatsTable поле пока НЕ внесено (стык).</summary>
        public float SpreadAngleDeg = 0f;
        public float ProjectileSpeed = 60f;

        [Header("Дробины по зонам (только «Гром», профиль Pellet)")]
        public int PelletCountNear = 0;
        public float PelletDamageNear = 0f;
        public int PelletCountMid = 0;
        public float PelletDamageMid = 0f;
        public int PelletCountFar = 0;
        public float PelletDamageFar = 0f;

        [Header("Взрыв по площади («Комета», «Прыгун», «Ступа»)")]
        [Tooltip("Урон взрыва соседним целям; 0 = взрыва нет")]
        public float ExplosionDamage = 0f;
        [Tooltip("Радиус полного урона взрыва")]
        public float ExplosionFullRadius = 0f;
        [Tooltip("Радиус, на котором урон взрыва спадает до 0")]
        public float ExplosionMaxRadius = 0f;

        [Header("ДоТ-эффекты")]
        public float BurnDps = 0f;      // «Факел»: горение 6/с
        public float BurnDuration = 0f; // 3 с
        public float PoisonDps = 0f;    // «Ржавчина»: яд 6/с, плоский (игнорирует прибавку HP толстяков — на стороне цели)
        public float PoisonDuration = 0f; // 3 с

        [Header("Контроль")]
        [Tooltip("«Искра»: замедление цели, доля (0,30 = −30% скорости)")]
        public float SlowPercent = 0f;
        public float SlowDuration = 0f;
        [Tooltip("«Искра»: число соседей по цепи и доля урона цепи")]
        public int ChainCount = 0;
        public float ChainDamageFactor = 0f;
        public float ChainRange = 3.5f;
        [Tooltip("«Мороз»: замедление за стак (0,08), максимум стаков (5), заморозка на 5-м (0,7 с), сгорание стаков за 2 с")]
        public float FrostSlowPerStack = 0f;
        public int FrostMaxStacks = 0;
        public float FreezeDuration = 0f;
        public float FrostStackDecayTime = 0f;
        [Tooltip("«Швейка»: каждый N-й гвоздь в ту же цель даёт бонусный урон")]
        public int FocusEveryNHit = 0;
        public float FocusBonusDamage = 0f;

        [Header("Пробитие и рикошеты")]
        public bool Pierce = false; // болт «Тихого зуба», ядро «Поляриса»
        [Tooltip("«Циркулярка»: всего попаданий диска (1 + рикошеты) и множители по попаданиям")]
        public int RicochetMaxHits = 0;
        public float[] RicochetDamageFactors = new float[0];
        public float RicochetRange = 6f;

        [Header("«Прыгун»: взведение взрывателя")]
        [Tooltip("Доля кинетического урона при прямом попадании до взведения (0,30), без взрыва")]
        public float UnarmedDamageFactor = 0f;
        [Tooltip("Доля пролёта поля, после которой граната взведена даже без отскока (0,40)")]
        public float ArmAfterFieldFraction = 0f;
        public float ProjectileGravity = 0f;

        [Header("«Ступа»: миномёт")]
        [Tooltip("Время телеграфа-круга до падения мины, с (0,8)")]
        public float TelegraphTime = 0f;

        [Header("«Игла»: тепло и заряд линии")]
        [Tooltip("Секунд непрерывного огня до перегрева (6)")]
        public float HeatCapacity = 0f;
        [Tooltip("Остывание после перегрева, с (2,0); работает как перезарядка")]
        public float CooldownTime = 0f;
        [Tooltip("Рост заряда при удержании линии: +10%/с до +30%; сброс при смене линии и при перегреве")]
        public float ChargeRatePerSecond = 0f;
        public float ChargeMax = 0f;

        [Header("«Якорь»: отброс и столкновение")]
        public float KnockbackDistance = 0f;       // 2,5 обычному
        public float KnockbackFattyDistance = 0f;  // 1,2 толстяку
        public float CollisionDamage = 0f;         // 17 целям на пути отброса
        public float CollisionStaggerTime = 0f;    // 0,3 с сбоя шага
        [Tooltip("Множитель урона по боссу/Гиганту вместо отброса (×1,5)")]
        public float BossDamageFactor = 1f;

        [Header("«Тенёта»: сеть")]
        public float NetRadius = 0f;               // 1,8 (сеть Ø3,6)
        public float NetDeployRange = 0f;          // раскрытие не дальше 15 юнитов
        public float NetImmobilizeDuration = 0f;   // 1,8 с обычным
        public float NetFattyImmobilizeDuration = 0f; // 0,9 с толстяку
        public float NetFattyPullDistance = 0f;    // стяжка толстяка — только 0,6 к центру
        public float NetPullDuration = 0f;         // стяжка за 0,3 с
        [Tooltip("Босс/Гигант: вместо обездвиживания — замедление 50% на время сети")]
        public float NetBossSlowPercent = 0f;

        [Header("«Пекло»: облако")]
        public float CloudRadius = 0f;   // 2,4
        public float CloudLifetime = 0f; // 3,0 с, затем рассеивается без взрыва

        [Header("«Ключ»: подствольник Masterkey (второй контур)")]
        public int SubPellets = 0;          // 6 дробин
        public float SubPelletDamage = 0f;  // ×4
        public int SubCharges = 0;          // запас 2 заряда
        public float SubReloadTime = 0f;    // 3,5 с на оба заряда, пассивная
        public float SubTriggerRange = 0f;  // автозалп только в ближней зоне ≤8

        [Header("Визуал снаряда (ammo-critic: у каждого ствола — свой снаряд)")]
        [Tooltip("Меш снаряда основного контура (шаблон модельера боеприпасов, нос — локальный −Z). " +
                 "Null = визуал не назначен: снаряд летит со встроенным визуалом префаба (легаси).")]
        public Mesh ProjectileMesh;
        [Tooltip("Материал снаряда (слот 0). Если задан ProjectileMaterials — он в приоритете.")]
        public Material ProjectileMaterial;
        [Tooltip("Полный набор материалов по слотам меша (двухматериальные шаблоны: «Барьер», «Полярис»). Пусто = ProjectileMaterial.")]
        public Material[] ProjectileMaterials;
        [Tooltip("Масштаб визуала снаряда. Общий шаблон сферы дробин/капель различается именно масштабом (спека §3.1).")]
        public Vector3 ProjectileScale = Vector3.one;
        [Tooltip("Меш снаряда второго контура («Ключ»: стальные дробины подствольника). Null = как основной контур не подменяется.")]
        public Mesh SubProjectileMesh;
        public Material SubProjectileMaterial;
        public Vector3 SubProjectileScale = Vector3.one;

        [Header("Вращение и покачивание меша в полёте (только визуал)")]
        [Tooltip("Скорость вращения меша вокруг SpinAxisLocal, об/с; 0 = без вращения. " +
                 "«Прыгун» — кувырок 2, «Пекло» — 1 (×0,5 от «Прыгуна»), «Тенёта» — 0,5, диск «Циркулярки» — 15.")]
        public float SpinRateRevPerSec = 0f;
        [Tooltip("Ось вращения в локальном пространстве МЕША (нос меша = −Z). По умолчанию поперечная (кувырок).")]
        public Vector3 SpinAxisLocal = Vector3.right;
        [Tooltip("Амплитуда покачивания меша в полёте, градусы; 0 = нет. Болт — рысканье, «Комета» — покачивание хвоста.")]
        public float WobbleDeg = 0f;
        [Tooltip("Частота покачивания, Гц")]
        public float WobbleHz = 0f;
        [Tooltip("Ось покачивания в локальном пространстве меша")]
        public Vector3 WobbleAxisLocal = Vector3.up;
        [Tooltip("Время затухания покачивания, с; 0 = покачивание весь полёт (болт затухает за 0,1 с)")]
        public float WobbleDecayTime = 0f;

        [Header("Трассер / след снаряда (TrailRenderer, без источников света)")]
        public ProjectileTrailMode TrailMode = ProjectileTrailMode.None;
        public Color TrailColor = Color.white;
        [Tooltip("Время жизни следа, с: «Барьер» 0,15, «Полярис» 0,12")]
        public float TrailDuration = 0.15f;
        [Tooltip("Ширина следа (TrailRenderer.widthMultiplier)")]
        public float TrailWidth = 0.03f;
        [Tooltip("Трассерный — каждый N-й снаряд стрелка (0 = нет): «Жало» — 3, «Ключ» — 1. Работает при TrailMode = TracerShots.")]
        public int TracerEveryN = 0;

        [Header("«Тенёта»: визуал раскрытой сети")]
        [Tooltip("Меш раскрытой сети Ø3,6 (рецепт models-projectiles §4.1). Null = встроенный визуал префаба NetEffect.")]
        public Mesh NetMesh;
        public Material NetMaterial;

        [Header("Гильзы (выброс — CasingEjector на стрелке)")]
        [Tooltip("Калибр выбрасываемой гильзы основного контура; None = гильз нет")]
        public CasingType Casing = CasingType.None;
        [Tooltip("Револьверы: гильзы остаются в барабане и выбрасываются звёздочкой только при перезарядке")]
        public bool CasingsOnReloadOnly = false;
        [Tooltip("Калибр гильзы второго контура («Ключ»: подствольник — 12 кал.)")]
        public CasingType SubCasing = CasingType.None;

        /// <summary>Пиковый DPS по одной цели в ближней зоне (без критов и бонусов игрока).</summary>
        public float PeakDps
        {
            get
            {
                if (Id == WeaponId.Grom)
                    return PelletCountNear * PelletDamageNear * FireRate;
                if (Id == WeaponId.Peklo)
                    return Damage / (2f / FireRate); // честный цикл: распыл + подрыв
                float perShot = Damage * Mathf.Max(1, ProjectilesPerShot);
                if (FocusEveryNHit > 0)
                    perShot += FocusBonusDamage / FocusEveryNHit; // «Швейка» по одной цели: 38
                float peak = perShot * FireRate;
                if (ChargeMax > 0f)
                    peak *= 1f + ChargeMax; // «Игла» на полном заряде линии: 49,9
                return peak;
            }
        }

        /// <summary>Устойчивый DPS: полный магазин / (время опустошения + перезарядка).</summary>
        public float SustainedDps
        {
            get
            {
                if (Id == WeaponId.Peklo)
                    return 2f * Damage / (MagazineSize / FireRate + ReloadTime);
                if (MagazineSize <= 0)
                {
                    // «Игла»: магазина нет, предел — перегрев: доля цикла огня
                    // 6/(6+2), средний заряд за удержание ~половина максимума → ~34.
                    return PeakDps / (1f + ChargeMax) * (1f + ChargeMax * 0.5f)
                        * HeatCapacity / (HeatCapacity + CooldownTime);
                }
                float perShot = Damage * Mathf.Max(1, ProjectilesPerShot);
                if (Id == WeaponId.Grom)
                    perShot = PelletCountNear * PelletDamageNear;
                float volleys = MagazineSize / (float)Mathf.Max(1, ProjectilesPerShot);
                float cycle = volleys / FireRate + ReloadTime;
                float total = perShot * volleys;
                if (FocusEveryNHit > 0)
                    total += (MagazineSize / FocusEveryNHit) * FocusBonusDamage; // целые бонусы за магазин
                float sustained = total / cycle;
                if (BurnDps > 0f)
                    sustained += BurnDps * (volleys / FireRate) / cycle; // «Факел»: догорание за время струи → ~25
                return sustained;
            }
        }

        /// <summary>Число дробин и урон дробины «Грома» по зоне дистанции.</summary>
        public void GetPelletPattern(DistanceZone zone, out int count, out float damagePerPellet)
        {
            switch (zone)
            {
                case DistanceZone.Mid:
                    count = PelletCountMid; damagePerPellet = PelletDamageMid; break;
                case DistanceZone.Far:
                    count = PelletCountFar; damagePerPellet = PelletDamageFar; break;
                default:
                    count = PelletCountNear; damagePerPellet = PelletDamageNear; break;
            }
        }
    }
}
