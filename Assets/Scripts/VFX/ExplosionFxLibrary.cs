using System;
using System.Collections.Generic;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.VFX
{
    /// <summary>Приоритет взрыва для пулов вспышек/колец (v3-vfx-tech §7.4):
    /// P0 («Пекло») держит гарантированный резерв по 1 слоту в каждом пуле.</summary>
    public enum FxPriority
    {
        P1 = 0,
        P0 = 1
    }

    /// <summary>
    /// Визуальный профиль одного взрывного ствола (v3-vfx-tech §6).
    /// Радиусы здесь — ВИЗУАЛЬНЫЕ (кольцо = MaxRadius, гарь = 2×FullRadius);
    /// боевые радиусы живут в WeaponData и этим файлом не дублируются.
    /// </summary>
    [Serializable]
    public sealed class ExplosionFxProfile
    {
        [Tooltip("Ствол-источник. None + IsCanister=false = Generic-профиль (неизвестный Id).")]
        public WeaponId Weapon = WeaponId.None;
        [Tooltip("Профиль канистры босса Комбата (событие BossEvents.CanisterExploded, ствола у неё нет).")]
        public bool IsCanisterProfile;
        public FxPriority Priority = FxPriority.P1;

        [Header("Вспышка и кольцо волны")]
        [Tooltip("Радиус вспышки-билборда, м («Пекло» — объёмная, 2.4).")]
        public float FlashRadius = 0.6f;
        [Tooltip("Время роста вспышки, с («Пекло»: шар растёт 0.12 с — unity-design-vfx §4).")]
        public float FlashGrowTime = 0.03f;
        [Tooltip("Удержание вспышки на полном размере, с («Пекло»: шар держится 0.10 с, потом гаснет).")]
        public float FlashHoldTime = 0f;
        [Tooltip("Кольцо растёт до этого радиуса (= боевой MaxRadius ствола), м.")]
        public float RingRadius = 3.0f;
        [Tooltip("Время роста кольца, с.")]
        public float RingTime = 0.22f;
        [Tooltip("Толстое кольцо (термобарика «Пекло»).")]
        public bool ThickRing;

        [Header("Огонь и искры (FxFire)")]
        public int FireCount = 8;
        [Tooltip("Жизнь частиц огня, с (канистра — дольше на +0.15 с).")]
        public float FireLifetime = 0.35f;
        public Color FireColor = new Color(1.0f, 0.72f, 0.30f, 1f); // #FFB84D

        [Header("Осколки и пыль (FxDebris)")]
        public int DebrisCount = 8;
        public Color DebrisColor = new Color(0.62f, 0.58f, 0.51f, 1f); // пыль #B9B2A4-семейство
        [Tooltip("Земляной фонтан строго вверх («Ступа») вместо радиального разлёта.")]
        public bool DebrisFountainUp;

        [Header("Дым (FxSmoke)")]
        public int SmokeCount = 4;
        public float SmokeLifetimeMin = 1.2f;
        public float SmokeLifetimeMax = 1.2f;
        public Color SmokeColor = new Color(0.29f, 0.30f, 0.31f, 1f); // #4A4D50
        [Tooltip("Начальная скорость подъёма клубов, м/с («Пекло» — столб, выше всех).")]
        public float SmokeRiseSpeed = 0.7f;

        [Header("Декаль гари")]
        [Tooltip("Диаметр пятна = 2 × ExplosionFullRadius ствола, м.")]
        public float ScorchDiameter = 3.6f;
        [Tooltip("Полная жизнь пятна, с. Эталон Wright: «Комета» = 2.0 с.")]
        public float ScorchLifetime = 1.5f;
    }

    /// <summary>
    /// Библиотека визуальных профилей взрывов (v3-vfx-tech §2.4, таблица §6).
    /// Один SO на всю систему. ExplosionFxDirector работает и БЕЗ этого ассета —
    /// на встроенных дефолтах <see cref="CreateDefaults"/> с теми же числами;
    /// ассет только переопределяет значения для настройки на устройстве.
    /// </summary>
    [CreateAssetMenu(fileName = "ExplosionFxLibrary", menuName = "Last Frontier/VFX/Explosion FX Library")]
    public sealed class ExplosionFxLibrary : ScriptableObject
    {
        public List<ExplosionFxProfile> Profiles = new List<ExplosionFxProfile>();

        /// <summary>Профиль ствола или null, если в библиотеке его нет.</summary>
        public ExplosionFxProfile Find(WeaponId id)
        {
            if (Profiles == null) return null;
            for (int i = 0; i < Profiles.Count; i++)
            {
                var p = Profiles[i];
                if (p != null && !p.IsCanisterProfile && p.Weapon == id) return p;
            }
            return null;
        }

        /// <summary>Профиль канистры Комбата или null.</summary>
        public ExplosionFxProfile FindCanister()
        {
            if (Profiles == null) return null;
            for (int i = 0; i < Profiles.Count; i++)
            {
                var p = Profiles[i];
                if (p != null && p.IsCanisterProfile) return p;
            }
            return null;
        }

        /// <summary>Generic-профиль (WeaponId.None, не канистра) или null.</summary>
        public ExplosionFxProfile FindGeneric()
        {
            if (Profiles == null) return null;
            for (int i = 0; i < Profiles.Count; i++)
            {
                var p = Profiles[i];
                if (p != null && !p.IsCanisterProfile && p.Weapon == WeaponId.None) return p;
            }
            return null;
        }

        /// <summary>
        /// Встроенные дефолтные профили — дословно таблица v3-vfx-tech §6 и
        /// дневные палитры §1.5 (дым #3E4145…#565A5E, огонь #D95F26/#FFB84D,
        /// пыль #B9B2A4). Используются директором при отсутствии ассета и
        /// редакторным инструментом при создании ассета.
        /// </summary>
        public static List<ExplosionFxProfile> CreateDefaults()
        {
            var list = new List<ExplosionFxProfile>(6);

            // «Комета» (РПГ референсов v3) — эталон Wright: вспышка → дым → гарь 2.0 с.
            list.Add(new ExplosionFxProfile
            {
                Weapon = WeaponId.Kometa,
                Priority = FxPriority.P1,
                FlashRadius = 0.8f,
                RingRadius = 4.0f,
                RingTime = 0.25f,
                FireCount = 12,
                FireLifetime = 0.4f,
                FireColor = new Color(1.0f, 0.72f, 0.30f, 1f),       // #FFB84D
                DebrisCount = 12,
                DebrisColor = new Color(0.55f, 0.51f, 0.45f, 1f),    // пыль/осколки
                SmokeCount = 7,
                SmokeLifetimeMin = 1.4f,
                SmokeLifetimeMax = 2.0f,
                SmokeColor = new Color(0.263f, 0.275f, 0.29f, 1f),   // #43464A
                SmokeRiseSpeed = 0.8f,
                ScorchDiameter = 4.4f,
                ScorchLifetime = 2.0f
            });

            // «Прыгун» (гранатомёт) — компактный и «сухой».
            list.Add(new ExplosionFxProfile
            {
                Weapon = WeaponId.Prygun,
                Priority = FxPriority.P1,
                FlashRadius = 0.5f,
                RingRadius = 2.4f,
                RingTime = 0.20f,
                FireCount = 6,
                FireLifetime = 0.3f,
                FireColor = new Color(1.0f, 0.72f, 0.30f, 1f),       // #FFB84D
                DebrisCount = 8,
                DebrisColor = new Color(0.29f, 0.30f, 0.31f, 1f),    // тёмные осколки #4A4D50
                SmokeCount = 3,
                SmokeLifetimeMin = 0.9f,
                SmokeLifetimeMax = 0.9f,
                SmokeColor = new Color(0.337f, 0.353f, 0.369f, 1f),  // #565A5E
                SmokeRiseSpeed = 0.6f,
                ScorchDiameter = 3.2f,
                ScorchLifetime = 1.3f
            });

            // «Ступа» (миномёт) — земляной фонтан вверх, огонь вторичен.
            list.Add(new ExplosionFxProfile
            {
                Weapon = WeaponId.Stupa,
                Priority = FxPriority.P1,
                FlashRadius = 0.6f,
                RingRadius = 4.5f,
                RingTime = 0.22f,
                FireCount = 4,
                FireLifetime = 0.3f,
                FireColor = new Color(0.85f, 0.37f, 0.15f, 1f),     // #D95F26
                DebrisCount = 10,
                DebrisColor = new Color(0.43f, 0.35f, 0.27f, 1f),    // земля #6E5A44
                DebrisFountainUp = true,
                SmokeCount = 4,
                SmokeLifetimeMin = 1.2f,
                SmokeLifetimeMax = 1.2f,
                SmokeColor = new Color(0.54f, 0.48f, 0.37f, 1f),     // земляная пыль #8A7A5E
                SmokeRiseSpeed = 0.7f,
                ScorchDiameter = 5.2f,
                ScorchLifetime = 1.8f
            });

            // «Пекло» (термобарика) — P0: чёрный столб дыма, самая долгая гарь.
            list.Add(new ExplosionFxProfile
            {
                Weapon = WeaponId.Peklo,
                Priority = FxPriority.P0,
                FlashRadius = 2.4f,
                FlashGrowTime = 0.12f,   // объёмный шар: рост 0.12 с + удержание 0.10 с (unity-design-vfx §4)
                FlashHoldTime = 0.10f,
                RingRadius = 2.8f,
                RingTime = 0.30f,
                ThickRing = true,
                FireCount = 10,
                FireLifetime = 0.5f,
                FireColor = new Color(0.91f, 0.53f, 0.18f, 1f),      // горящие #E8862E
                DebrisCount = 8,
                DebrisColor = new Color(0.35f, 0.33f, 0.30f, 1f),
                SmokeCount = 6,
                SmokeLifetimeMin = 2.0f,
                SmokeLifetimeMax = 2.5f,
                SmokeColor = new Color(0.18f, 0.18f, 0.19f, 1f),     // чёрный столб #2E2E30
                SmokeRiseSpeed = 1.4f,
                ScorchDiameter = 4.8f,
                ScorchLifetime = 2.6f
            });

            // Канистра босса Комбата — как «Комета» ×0.8, пламя оранжевее и дольше (+0.15 с).
            list.Add(new ExplosionFxProfile
            {
                Weapon = WeaponId.None,
                IsCanisterProfile = true,
                Priority = FxPriority.P1,
                FlashRadius = 0.64f,
                RingRadius = 3.2f,
                RingTime = 0.22f,
                FireCount = 10,
                FireLifetime = 0.55f,
                FireColor = new Color(0.95f, 0.55f, 0.16f, 1f),      // оранжевее «Кометы»
                DebrisCount = 10,
                DebrisColor = new Color(0.55f, 0.51f, 0.45f, 1f),
                SmokeCount = 5,
                SmokeLifetimeMin = 1.6f,
                SmokeLifetimeMax = 1.6f,
                SmokeColor = new Color(0.263f, 0.275f, 0.29f, 1f),   // #43464A
                SmokeRiseSpeed = 0.8f,
                ScorchDiameter = 3.6f,
                ScorchLifetime = 1.8f
            });

            // Generic — неизвестный/нулевой Id (как default в AudioDirector.BoomSoundId).
            list.Add(new ExplosionFxProfile
            {
                Weapon = WeaponId.None,
                IsCanisterProfile = false,
                Priority = FxPriority.P1,
                FlashRadius = 0.6f,
                RingRadius = 3.0f,
                RingTime = 0.22f,
                FireCount = 8,
                FireLifetime = 0.35f,
                FireColor = new Color(1.0f, 0.72f, 0.30f, 1f),       // #FFB84D
                DebrisCount = 8,
                DebrisColor = new Color(0.62f, 0.58f, 0.51f, 1f),    // пыль #B9B2A4
                SmokeCount = 4,
                SmokeLifetimeMin = 1.2f,
                SmokeLifetimeMax = 1.2f,
                SmokeColor = new Color(0.29f, 0.30f, 0.31f, 1f),     // #4A4D50
                SmokeRiseSpeed = 0.7f,
                ScorchDiameter = 3.6f,
                ScorchLifetime = 1.5f
            });

            return list;
        }
    }
}
