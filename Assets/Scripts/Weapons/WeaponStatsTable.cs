namespace LastFrontier.Weapons
{
    /// <summary>
    /// ЭТАЛОННЫЕ ЧИСЛА ВСЕХ 21 СТВОЛА — перенесены 1:1 из balance-spec-agent.md
    /// (раздел 1 и §2, стволы 1–17) и new-weapons-2-spec.md (раздел 1 и §2,
    /// стволы 18–21). Начальник постановил: баланс — единственный источник
    /// чисел. Менять цифры можно только вслед за изменением этих спек.
    /// Из таблицы редактор строит ScriptableObject-ассеты WeaponData
    /// (WeaponAssetBuilder) и сверяет DPS-потолки: пик ≤ 60, устойчивый ≤ 45.
    /// </summary>
    public static class WeaponStatsTable
    {
        public struct Row
        {
            public WeaponId Id;
            public string DisplayName;
            public WeaponTier Tier;
            public WeaponMechanic Mechanic;
            public float Damage;
            public float FireRate;
            public int MagazineSize;
            public float ReloadTime;
            public int ProjectilesPerShot;
            public FalloffProfile Falloff;
            public float MaxRange;
            public float FullRange;
            public float SpreadMidMissChance;
            public float SpreadFarMissChance;
            public float ProjectileSpeed;
            public int PelletCountNear; public float PelletDamageNear;
            public int PelletCountMid; public float PelletDamageMid;
            public int PelletCountFar; public float PelletDamageFar;
            public float ExplosionDamage;
            public float ExplosionFullRadius;
            public float ExplosionMaxRadius;
            public float BurnDps; public float BurnDuration;
            public float PoisonDps; public float PoisonDuration;
            public float SlowPercent; public float SlowDuration;
            public int ChainCount; public float ChainDamageFactor; public float ChainRange;
            public float FrostSlowPerStack; public int FrostMaxStacks;
            public float FreezeDuration; public float FrostStackDecayTime;
            public int FocusEveryNHit; public float FocusBonusDamage;
            public bool Pierce;
            public int RicochetMaxHits; public float[] RicochetDamageFactors; public float RicochetRange;
            public float UnarmedDamageFactor; public float ArmAfterFieldFraction; public float ProjectileGravity;
            public float TelegraphTime;
            public float HeatCapacity; public float CooldownTime;
            public float ChargeRatePerSecond; public float ChargeMax;
            public float KnockbackDistance; public float KnockbackFattyDistance;
            public float CollisionDamage; public float CollisionStaggerTime; public float BossDamageFactor;
            public float NetRadius; public float NetDeployRange;
            public float NetImmobilizeDuration; public float NetFattyImmobilizeDuration;
            public float NetFattyPullDistance; public float NetPullDuration; public float NetBossSlowPercent;
            public float CloudRadius; public float CloudLifetime;
            public int SubPellets; public float SubPelletDamage;
            public int SubCharges; public float SubReloadTime; public float SubTriggerRange;
            /// <summary>Контрольные DPS из спек (пик.→уст.) для валидатора.</summary>
            public float ExpectedPeakDps;
            public float ExpectedSustainedDps;
        }

        public static readonly Row[] All =
        {
            // 1. Ржавый пистолет (A) — стартовый якорь баланса. 10 / 2,5/с / 15 / 1,2 с.
            new Row { Id = WeaponId.RustyPistol, DisplayName = "Ржавый пистолет", Tier = WeaponTier.A,
                Damage = 10f, FireRate = 2.5f, MagazineSize = 15, ReloadTime = 1.2f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Bullet, ProjectileSpeed = 80f,
                ExpectedPeakDps = 25f, ExpectedSustainedDps = 20.8f },

            // 2. Двойные револьверы (A) — 16×2, залп 1,25/с, магазин 12 (6 залпов), перер. 2,5 с.
            new Row { Id = WeaponId.DualRevolvers, DisplayName = "Двойные револьверы", Tier = WeaponTier.A,
                Damage = 16f, FireRate = 1.25f, MagazineSize = 12, ReloadTime = 2.5f, ProjectilesPerShot = 2,
                Falloff = FalloffProfile.Bullet, ProjectileSpeed = 80f,
                ExpectedPeakDps = 40f, ExpectedSustainedDps = 26.3f },

            // 3. ПП «Жало» (A) — 5 / 10/с / 30 / 1,8 с; разброс по одиночной цели: средняя 15%, дальняя 25%.
            new Row { Id = WeaponId.Zhalo, DisplayName = "ПП «Жало»", Tier = WeaponTier.A,
                Damage = 5f, FireRate = 10f, MagazineSize = 30, ReloadTime = 1.8f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Bullet, SpreadMidMissChance = 0.15f, SpreadFarMissChance = 0.25f,
                ProjectileSpeed = 80f,
                ExpectedPeakDps = 50f, ExpectedSustainedDps = 31.3f },

            // 4. Дробовик «Гром» (B) — дробины по зонам 9×5 → 6×4 → 3×3; 1,1/с / 6 / 2,4 с.
            new Row { Id = WeaponId.Grom, DisplayName = "Дробовик «Гром»", Tier = WeaponTier.B,
                Damage = 5f, FireRate = 1.1f, MagazineSize = 6, ReloadTime = 2.4f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Pellet, ProjectileSpeed = 55f,
                PelletCountNear = 9, PelletDamageNear = 5f,
                PelletCountMid = 6, PelletDamageMid = 4f,
                PelletCountFar = 3, PelletDamageFar = 3f,
                ExpectedPeakDps = 49.5f, ExpectedSustainedDps = 34.4f },

            // 5. Винтовка «Барьер» (A) — потолок DPS игры: 12 / 5/с / 30 / 2,0 с.
            new Row { Id = WeaponId.Barrier, DisplayName = "Винтовка «Барьер»", Tier = WeaponTier.A,
                Damage = 12f, FireRate = 5f, MagazineSize = 30, ReloadTime = 2.0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Bullet, ProjectileSpeed = 90f,
                ExpectedPeakDps = 60f, ExpectedSustainedDps = 45f },

            // 6. Арбалет «Тихий зуб» (A) — 42, пробивает всю линию; взвод в темпе (перезарядки нет).
            new Row { Id = WeaponId.QuietTooth, DisplayName = "Арбалет «Тихий зуб»", Tier = WeaponTier.A,
                Damage = 42f, FireRate = 0.5f, MagazineSize = 1, ReloadTime = 0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Piercing, Pierce = true, ProjectileSpeed = 45f,
                ExpectedPeakDps = 21f, ExpectedSustainedDps = 21f },

            // 7. Огнемёт «Факел» (B) — поток: 3/тик, 10 тиков/с, 70 тиков, перер. 3,0 с;
            //    струя ×1,0 до 10 юн., спад до 0 на 14; горение 6/с × 3 с.
            new Row { Id = WeaponId.Fakel, DisplayName = "Огнемёт «Факел»", Tier = WeaponTier.B,
                Mechanic = WeaponMechanic.Stream,
                Damage = 3f, FireRate = 10f, MagazineSize = 70, ReloadTime = 3.0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Flame, MaxRange = 14f, FullRange = 10f,
                BurnDps = 6f, BurnDuration = 3f,
                ExpectedPeakDps = 30f, ExpectedSustainedDps = 25f },

            // 8. Электрошокер «Искра» (B) — 16 / 1,6/с / 4 / 1,6 с; только ближняя+средняя зоны;
            //    замедление 30% на 1,5 с, цепь на 2 соседей по 60%.
            new Row { Id = WeaponId.Iskra, DisplayName = "Электрошокер «Искра»", Tier = WeaponTier.B,
                Mechanic = WeaponMechanic.Chain,
                Damage = 16f, FireRate = 1.6f, MagazineSize = 4, ReloadTime = 1.6f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Bullet, MaxRange = 15f, ProjectileSpeed = 70f,
                SlowPercent = 0.30f, SlowDuration = 1.5f,
                ChainCount = 2, ChainDamageFactor = 0.60f, ChainRange = 3.5f,
                ExpectedPeakDps = 25.6f, ExpectedSustainedDps = 15.6f },

            // 9. Ракетница «Комета» (C) — 85 + AoE: полный урон R2,2, спад до 0 на R4; 0,3/с / 2 / 2,8 с.
            new Row { Id = WeaponId.Kometa, DisplayName = "Ракетница «Комета»", Tier = WeaponTier.C,
                Damage = 85f, FireRate = 0.3f, MagazineSize = 2, ReloadTime = 2.8f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Rocket, ProjectileSpeed = 40f,
                ExplosionDamage = 85f, ExplosionFullRadius = 2.2f, ExplosionMaxRadius = 4f,
                ExpectedPeakDps = 25.5f, ExpectedSustainedDps = 17.9f },

            // 10. Рельса «Полярис» (C) — 110, пробитие линии; 0,4/с / 3 / вентиляция 2,0 с.
            new Row { Id = WeaponId.Polaris, DisplayName = "Рельса «Полярис»", Tier = WeaponTier.C,
                Damage = 110f, FireRate = 0.4f, MagazineSize = 3, ReloadTime = 2.0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Piercing, Pierce = true, ProjectileSpeed = 140f,
                ExpectedPeakDps = 44f, ExpectedSustainedDps = 34.7f },

            // 11. Гранатомёт «Прыгун» (A) — 30 + взрыв 50% соседям; дуга, 1 отскок (~58% пути);
            //     до взведения (отскок или 40% поля) прямое попадание — 30% кинетики без взрыва.
            new Row { Id = WeaponId.Prygun, DisplayName = "Гранатомёт «Прыгун»", Tier = WeaponTier.A,
                Mechanic = WeaponMechanic.GrenadeBounce,
                Damage = 30f, FireRate = 0.8f, MagazineSize = 4, ReloadTime = 2.2f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Rocket, ProjectileSpeed = 26f,
                ExplosionDamage = 15f, ExplosionFullRadius = 2.2f, ExplosionMaxRadius = 2.2f,
                UnarmedDamageFactor = 0.30f, ArmAfterFieldFraction = 0.40f, ProjectileGravity = 12f,
                ExpectedPeakDps = 24f, ExpectedSustainedDps = 16.7f },

            // 12. Криомет «Мороз» (B) — 7 / 3/с / 30 / 2,0 с; стаки −8% ×5 = −40%,
            //     5-е попадание — заморозка 0,7 с; стаки сгорают за 2 с без попаданий.
            new Row { Id = WeaponId.Moroz, DisplayName = "Криомет «Мороз»", Tier = WeaponTier.B,
                Mechanic = WeaponMechanic.Frost,
                Damage = 7f, FireRate = 3f, MagazineSize = 30, ReloadTime = 2.0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Bullet, ProjectileSpeed = 50f,
                FrostSlowPerStack = 0.08f, FrostMaxStacks = 5,
                FreezeDuration = 0.7f, FrostStackDecayTime = 2.0f,
                ExpectedPeakDps = 21f, ExpectedSustainedDps = 17.5f },

            // 13. Дискомёт «Циркулярка» (B) — 24 / 1,2/с / 5 / 2,0 с; рикошеты 100% → 65% → 40%.
            new Row { Id = WeaponId.Circular, DisplayName = "Дискомёт «Циркулярка»", Tier = WeaponTier.B,
                Mechanic = WeaponMechanic.Ricochet,
                Damage = 24f, FireRate = 1.2f, MagazineSize = 5, ReloadTime = 2.0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Disc, ProjectileSpeed = 38f,
                RicochetMaxHits = 3, RicochetDamageFactors = new[] { 1f, 0.65f, 0.40f }, RicochetRange = 6f,
                ExpectedPeakDps = 28.8f, ExpectedSustainedDps = 19.5f },

            // 14. Гвоздомёт «Швейка» (A) — 4, каждый 6-й в ту же цель +14; 6/с / 40 / 2,2 с;
            //     на дальней зоне 10% гвоздей мимо одиночной цели.
            new Row { Id = WeaponId.Shveyka, DisplayName = "Гвоздомёт «Швейка»", Tier = WeaponTier.A,
                Mechanic = WeaponMechanic.Focus,
                Damage = 4f, FireRate = 6f, MagazineSize = 40, ReloadTime = 2.2f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Bullet, SpreadFarMissChance = 0.10f, ProjectileSpeed = 85f,
                FocusEveryNHit = 6, FocusBonusDamage = 14f,
                ExpectedPeakDps = 38f, ExpectedSustainedDps = 27.5f },

            // 15. Миномёт «Ступа» (C) — 50 AoE по самой плотной группе вне линии прицела;
            //     телеграф 0,8 с; полный урон R2,6, спад до 0 на R4,5; 0,5/с / 4 / 3,0 с.
            new Row { Id = WeaponId.Stupa, DisplayName = "Миномёт «Ступа»", Tier = WeaponTier.C,
                Mechanic = WeaponMechanic.Mortar,
                Damage = 50f, FireRate = 0.5f, MagazineSize = 4, ReloadTime = 3.0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Rocket,
                ExplosionDamage = 50f, ExplosionFullRadius = 2.6f, ExplosionMaxRadius = 4.5f,
                TelegraphTime = 0.8f,
                ExpectedPeakDps = 25f, ExpectedSustainedDps = 18.2f },

            // 16. Лазер «Игла» (C) — 48, пробивает линию; заряд +10%/с удержания до +30%
            //     (сброс при смене линии и при перегреве); перегрев после 6 с огня, остывание 2,0 с.
            new Row { Id = WeaponId.Igla, DisplayName = "Лазер «Игла»", Tier = WeaponTier.C,
                Mechanic = WeaponMechanic.Beam,
                Damage = 48f, FireRate = 0.8f, MagazineSize = 0, ReloadTime = 0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Beam,
                HeatCapacity = 6f, CooldownTime = 2.0f,
                ChargeRatePerSecond = 0.10f, ChargeMax = 0.30f,
                ExpectedPeakDps = 49.9f, ExpectedSustainedDps = 34f },

            // 17. Кислотник «Ржавчина» (A) — поток: 4/тик, 5 тиков/с, 40 тиков, перер. 2,5 с;
            //     веер ×1,0 до 7 юн., спад до 0 на 11; яд 6/с × 3 с (плоский).
            new Row { Id = WeaponId.Rust, DisplayName = "Кислотник «Ржавчина»", Tier = WeaponTier.A,
                Mechanic = WeaponMechanic.Stream,
                Damage = 4f, FireRate = 5f, MagazineSize = 40, ReloadTime = 2.5f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Acid, MaxRange = 11f, FullRange = 7f,
                PoisonDps = 6f, PoisonDuration = 3f,
                ExpectedPeakDps = 20f, ExpectedSustainedDps = 20f },

            // 18. Гарпун «Якорь» (B) — 34 + отброс 2,5 (толстяк 1,2) за 0,25 с; столкновение 17 + сбой шага 0,3 с;
            //     босса/Гиганта не двигает — по ним урон ×1,5; не пробивает. 0,7/с / 3 / 2,4 с.
            new Row { Id = WeaponId.Yakir, DisplayName = "Гарпун «Якорь»", Tier = WeaponTier.B,
                Mechanic = WeaponMechanic.Harpoon,
                Damage = 34f, FireRate = 0.7f, MagazineSize = 3, ReloadTime = 2.4f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Piercing, ProjectileSpeed = 42f,
                KnockbackDistance = 2.5f, KnockbackFattyDistance = 1.2f,
                CollisionDamage = 17f, CollisionStaggerTime = 0.3f, BossDamageFactor = 1.5f,
                ExpectedPeakDps = 23.8f, ExpectedSustainedDps = 15.3f },

            // 19. Сетемёт «Тенёта» (B) — сеть Ø3,6: стяжка за 0,3 с + обездвиживание 1,8 с
            //     (толстяк 0,9 с и стяжка 0,6; босс/Гигант — замедление 50%); дальность 16. 0,5/с / 2 / 2,8 с.
            new Row { Id = WeaponId.Teneta, DisplayName = "Сетемёт «Тенёта»", Tier = WeaponTier.B,
                Mechanic = WeaponMechanic.Net,
                Damage = 2f, FireRate = 0.5f, MagazineSize = 2, ReloadTime = 2.8f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Piercing, MaxRange = 16f, ProjectileSpeed = 30f,
                NetRadius = 1.8f, NetDeployRange = 15f,
                NetImmobilizeDuration = 1.8f, NetFattyImmobilizeDuration = 0.9f,
                NetFattyPullDistance = 0.6f, NetPullDuration = 0.3f, NetBossSlowPercent = 0.50f,
                ExpectedPeakDps = 1f, ExpectedSustainedDps = 1f },

            // 20. Термобарика «Пекло» (C) — двухстадийно: выстрел 1 — облако R2,4 на 3,0 с без урона;
            //     выстрел 2 — подрыв 55 всем внутри без падения по радиусу; облако одно на стрелка.
            //     0,6/с / 4 / 3,0 с. Damage здесь — урон подрыва; капсула урона не наносит.
            new Row { Id = WeaponId.Peklo, DisplayName = "Термобарика «Пекло»", Tier = WeaponTier.C,
                Mechanic = WeaponMechanic.Thermobaric,
                Damage = 55f, FireRate = 0.6f, MagazineSize = 4, ReloadTime = 3.0f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Rocket, ProjectileSpeed = 34f,
                CloudRadius = 2.4f, CloudLifetime = 3.0f,
                ExpectedPeakDps = 16.5f, ExpectedSustainedDps = 11.4f },

            // 21. Карабин «Ключ» (A) — пули 8 / 4/с / 20 / 1,8 с; подствольник Masterkey:
            //     2 заряда картечи 6×4, автозалп в ближней зоне (≤8), пассивная перезарядка 3,5 с на оба.
            new Row { Id = WeaponId.Klyuch, DisplayName = "Карабин «Ключ»", Tier = WeaponTier.A,
                Mechanic = WeaponMechanic.DualContour,
                Damage = 8f, FireRate = 4f, MagazineSize = 20, ReloadTime = 1.8f, ProjectilesPerShot = 1,
                Falloff = FalloffProfile.Bullet, SpreadFarMissChance = 0.10f, ProjectileSpeed = 85f,
                SubPellets = 6, SubPelletDamage = 4f, SubCharges = 2,
                SubReloadTime = 3.5f, SubTriggerRange = 8f,
                ExpectedPeakDps = 32f, ExpectedSustainedDps = 23.5f },
        };

        public static Row Get(WeaponId id)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Id == id)
                    return All[i];
            return default(Row);
        }
    }
}
