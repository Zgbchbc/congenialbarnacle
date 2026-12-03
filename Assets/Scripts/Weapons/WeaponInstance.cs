using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Живое состояние ОДНОГО ствола у ОДНОГО стрелка (герой или помощник).
    /// У каждого помощника — свой экземпляр: свой магазин, своя перезарядка,
    /// своё облако «Пекла», свой запас подствольника «Ключа»
    /// (balance-spec §0.1, new-weapons-2 §2.20/§2.21). Чистый C#, без
    /// MonoBehaviour: состоянием управляет WeaponController.
    /// </summary>
    public sealed class WeaponInstance
    {
        public WeaponData Data { get; private set; }

        // --- Магазин и перезарядка (автоматическая, balance-spec §0.1) ---
        public int AmmoInMagazine { get; private set; }
        public bool IsReloading { get; private set; }
        public float ReloadTimer { get; private set; }
        public bool HasMagazine => Data != null && Data.MagazineSize > 0;
        public bool CanFire => Data != null && !IsReloading && !IsOverheated;

        // --- «Игла»: тепло и заряд линии ---
        public float Heat { get; private set; }          // секунд огня накоплено
        public bool IsOverheated { get; private set; }
        public float CooldownTimer { get; private set; }
        public float Charge { get; private set; }        // 0..ChargeMax, доля прибавки урона
        private float _chargeIdleTimer;

        // --- «Швейка»: счётчик фокуса (смена цели сбрасывает) ---
        private IWeaponTarget _focusTarget;
        private int _focusCount;

        // --- «Мороз»: стаки по целям ---
        private struct FrostState
        {
            public int Stacks;
            public float TimeSinceHit;
        }
        private readonly Dictionary<IWeaponTarget, FrostState> _frost =
            new Dictionary<IWeaponTarget, FrostState>();
        private readonly List<IWeaponTarget> _frostCleanup = new List<IWeaponTarget>();

        // --- «Пекло»: одно живое облако на стрелка ---
        public PekloCloud ActiveCloud { get; set; }
        public bool HasLiveCloud => ActiveCloud != null && ActiveCloud.IsAlive;

        // --- «Ключ»: подствольник (пассивная перезарядка обоих зарядов) ---
        public int SubCharges { get; private set; }
        public bool SubReloading { get; private set; }
        public float SubReloadTimer { get; private set; }

        public void Equip(WeaponData data)
        {
            Data = data;
            AmmoInMagazine = HasMagazine ? data.MagazineSize : 0;
            IsReloading = false;
            ReloadTimer = 0f;
            Heat = 0f;
            IsOverheated = false;
            CooldownTimer = 0f;
            Charge = 0f;
            _chargeIdleTimer = 0f;
            _focusTarget = null;
            _focusCount = 0;
            _frost.Clear();
            ActiveCloud = null;
            SubCharges = data != null ? data.SubCharges : 0;
            SubReloading = false;
            SubReloadTimer = 0f;
        }

        /// <summary>
        /// Тик таймеров. attackSpeedMultiplier — бонус скорости атаки:
        /// масштабирует и темп, и скорость перезарядки (balance-spec §0.1).
        /// </summary>
        public void Tick(float deltaTime, float attackSpeedMultiplier)
        {
            if (Data == null) return;

            if (IsReloading)
            {
                ReloadTimer -= deltaTime * attackSpeedMultiplier;
                if (ReloadTimer <= 0f)
                {
                    IsReloading = false;
                    AmmoInMagazine = Data.MagazineSize;
                }
            }

            if (IsOverheated)
            {
                CooldownTimer -= deltaTime;
                if (CooldownTimer <= 0f)
                {
                    IsOverheated = false;
                    Heat = 0f;
                }
            }

            // Заряд «Иглы» живёт только пока линия удерживается огнём.
            if (Charge > 0f)
            {
                _chargeIdleTimer += deltaTime;
                if (_chargeIdleTimer > 0.35f)
                    Charge = 0f;
            }

            // Стаки «Мороза» сгорают за FrostStackDecayTime без попаданий.
            if (_frost.Count > 0 && Data.FrostStackDecayTime > 0f)
            {
                _frostCleanup.Clear();
                foreach (KeyValuePair<IWeaponTarget, FrostState> pair in _frost)
                {
                    FrostState s = pair.Value;
                    s.TimeSinceHit += deltaTime;
                    if (s.TimeSinceHit >= Data.FrostStackDecayTime || pair.Key == null || !pair.Key.IsAlive)
                        _frostCleanup.Add(pair.Key);
                    else
                        _frost[pair.Key] = s;
                }
                for (int i = 0; i < _frostCleanup.Count; i++)
                    _frost.Remove(_frostCleanup[i]);
            }

            // Пассивная перезарядка подствольника «Ключа»: фоном, основной огонь не прерывает.
            if (SubReloading)
            {
                SubReloadTimer -= deltaTime;
                if (SubReloadTimer <= 0f)
                {
                    SubReloading = false;
                    SubCharges = Data.SubCharges;
                }
            }
        }

        /// <summary>Расход боеприпаса на выстрел; при пустом магазине стартует автоперезарядка.</summary>
        public void ConsumeAmmo(int rounds)
        {
            if (!HasMagazine) return;
            AmmoInMagazine = Mathf.Max(0, AmmoInMagazine - rounds);
            if (AmmoInMagazine <= 0 && Data.ReloadTime > 0f)
                StartReload();
        }

        public void StartReload()
        {
            if (!HasMagazine || IsReloading || Data.ReloadTime <= 0f) return;
            IsReloading = true;
            ReloadTimer = Data.ReloadTime;
        }

        /// <summary>«Игла»: учёт времени непрерывного огня. Возвращает true в момент перегрева.</summary>
        public bool AddHeat(float fireSeconds)
        {
            if (Data.HeatCapacity <= 0f || IsOverheated) return false;
            Heat += fireSeconds;
            if (Heat >= Data.HeatCapacity)
            {
                IsOverheated = true;
                CooldownTimer = Data.CooldownTime;
                Charge = 0f; // перегрев сбрасывает заряд (решение К3 базы знаний)
                return true;
            }
            return false;
        }

        /// <summary>«Игла»: удержание линии огнём растит заряд; смена линии — NotifyAimChanged().</summary>
        public void AddCharge(float deltaTime)
        {
            if (Data.ChargeMax <= 0f) return;
            _chargeIdleTimer = 0f;
            Charge = Mathf.Min(Data.ChargeMax, Charge + Data.ChargeRatePerSecond * deltaTime);
        }

        /// <summary>Смена линии прицела: заряд «Иглы» потерян (balance-spec §2.16).</summary>
        public void NotifyAimChanged() => Charge = 0f;

        /// <summary>
        /// «Швейка»: регистрирует попадание, возвращает бонусный урон этого
        /// попадания (0, если не юбилейный гвоздь). Смена цели сбрасывает счётчик.
        /// </summary>
        public float RegisterFocusHit(IWeaponTarget target)
        {
            if (Data.FocusEveryNHit <= 0 || target == null) return 0f;
            if (_focusTarget != target)
            {
                _focusTarget = target;
                _focusCount = 0;
            }
            _focusCount++;
            if (_focusCount >= Data.FocusEveryNHit)
            {
                _focusCount = 0;
                return Data.FocusBonusDamage;
            }
            return 0f;
        }

        /// <summary>
        /// «Мороз»: регистрирует попадание; out-параметры — актуальное
        /// замедление цели и длительность заморозки (0, если это не 5-й стак).
        /// </summary>
        public void RegisterFrostHit(IWeaponTarget target, out float slowPercent, out float freezeDuration)
        {
            slowPercent = 0f;
            freezeDuration = 0f;
            if (Data.FrostMaxStacks <= 0 || target == null) return;

            _frost.TryGetValue(target, out FrostState s);
            s.Stacks = Mathf.Min(Data.FrostMaxStacks, s.Stacks + 1);
            s.TimeSinceHit = 0f;
            if (s.Stacks >= Data.FrostMaxStacks)
            {
                freezeDuration = Data.FreezeDuration;
                s.Stacks = 0; // после заморозки стаки начинаются заново
            }
            else
            {
                slowPercent = s.Stacks * Data.FrostSlowPerStack;
            }
            _frost[target] = s;
            // Если сработал фриз при полном стеке — медленность заменяется заморозкой;
            // при неполном стеке slowPercent уже выставлен выше.
            if (freezeDuration > 0f)
                slowPercent = Data.FrostMaxStacks * Data.FrostSlowPerStack;
        }

        /// <summary>«Ключ»: попытка автозалпа подствольника. true = залп состоялся.</summary>
        public bool TryConsumeSubCharge()
        {
            if (Data.SubCharges <= 0 || SubCharges <= 0) return false;
            SubCharges--;
            if (!SubReloading)
            {
                SubReloading = true;
                SubReloadTimer = Data.SubReloadTime;
            }
            return true;
        }
    }
}
