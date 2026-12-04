using System.Collections.Generic;
using LastFrontier.Entities;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Один стрелок: герой или помощник. Огонь АВТОМАТИЧЕСКИЙ (железное
    /// правило №3): игрок только целится. У каждого стрелка — свой магазин,
    /// таймер перезарядки и особые состояния («Игла», «Пекло», «Ключ»);
    /// помощники независимы (аналог hAmmo из HTML).
    ///
    /// Бонусы темпа/урона выставляет Squad; темп масштабирует и перезарядку
    /// (balance-spec §0.1); счётчик магазина сменой линии не сбрасывается;
    /// при смене ствола магазин нового полон.
    ///
    /// v3: урона по колонне наград здесь НЕТ — единственный вход урона по ней
    /// IDamageable.ApplyDamage физическим снарядом стека Weapons. Помощники
    /// при прицеле героя по колонне продолжают огонь по последней боевой линии.
    /// </summary>
    public sealed class Shooter : MonoBehaviour
    {
        [Tooltip("Точка дула (muzzle). Подствольник «Ключа» (muzzle2) стреляет из той же точки отдельным событием выстрела.")]
        public Transform Muzzle;

        public bool IsHero;
        public bool IsAlive { get; private set; } = true;
        /// <summary>Дирижёр боя ставит false, когда палец убран / пауза / забег не идёт.</summary>
        public bool CanFire = true;

        public WeaponDef Weapon { get; private set; }
        public int AmmoInMag { get; private set; }
        public bool IsReloading => _reloadT > 0f;
        public float DamageMultiplier = 1f;
        public float AttackSpeedMultiplier = 1f;

        /// <summary>Линия огня помощника (= линия героя). Задаёт дирижёр при спавне.</summary>
        public System.Func<int> LaneProvider;
        /// <summary>Полный прицел героя (линия/колонна/ворота) из AimController. У помощников null.</summary>
        public System.Func<AimTarget> AimProvider;

        public int CurrentLane { get; private set; } = 1;

        float _fireT, _reloadT;

        // «Швейка»: фокус-счётчик per-target
        IZombieTarget _focusTarget;
        int _focusCount;
        // «Игла»: заряд линии и перегрев
        int _chargeLane = -1;
        float _charge;   // 0..0.30
        float _heat;     // секунды непрерывного огня; перегрев на 6
        // «Пекло»: одно облако на стрелка, живёт 3.0 с
        Vector3 _cloudPos;
        float _cloudT;
        bool _cloudActive;
        // «Ключ»: подствольник — 2 заряда, пассивная перезарядка 3.5 с/заряд
        int _underCharges = 2;
        float _underReloadT;
        // «Ступа»: взрывы после телеграфа 0.8 с
        struct PendingMortar { public Vector3 Center; public float T; }
        readonly List<PendingMortar> _mortars = new List<PendingMortar>(4);
        static readonly List<IZombieTarget> _laneBuffer = new List<IZombieTarget>(32);

        void Awake() { SetWeapon(WeaponTable.ById(1)); } // стартовый — Ржавый пистолет

        public void SetWeapon(WeaponDef def)
        {
            Weapon = def;
            AmmoInMag = def.Magazine;
            _reloadT = 0f; _fireT = 0f;
            _focusTarget = null; _focusCount = 0;
            _charge = 0f; _heat = 0f; _chargeLane = -1;
            _cloudActive = false;
            _underCharges = 2; _underReloadT = 0f;
            _mortars.Clear();
        }

        /// <summary>«Швейка»: true на каждом 6-м попадании подряд в ту же цель; смена цели сбрасывает счётчик.</summary>
        public bool RegisterFocusHit(IZombieTarget target)
        {
            if (_focusTarget != target) { _focusTarget = target; _focusCount = 0; }
            _focusCount++;
            if (_focusCount >= 6) { _focusCount = 0; return true; }
            return false;
        }

        /// <summary>Текущий множитель заряда «Иглы» (1 + до 0.30). Применяется вызывающим кодом урона «Иглы».</summary>
        public float LaserChargeMultiplier => 1f + _charge;

        public void KillAsShield()
        {
            IsAlive = false;
            gameObject.SetActive(false);
        }

        void Update()
        {
            if (!IsAlive || Weapon == null) return;
            float dt = Time.deltaTime;

            UpdateMortars(dt);
            UpdateCloud(dt);
            UpdateUnderbarrel(dt);

            AimTarget aim = AimProvider != null ? AimProvider() : AimTarget.ForLane(LaneProvider != null ? LaneProvider() : CurrentLane);
            if (aim.Kind == AimKind.Lane) CurrentLane = aim.Lane;

            if (Weapon.Mechanic == WeaponMechanic.Beam && _chargeLane != CurrentLane)
            {
                _charge = 0f; // смена линии сбрасывает заряд «Иглы»
                _chargeLane = CurrentLane;
            }

            if (_reloadT > 0f)
            {
                _reloadT -= dt;
                if (_reloadT <= 0f)
                {
                    AmmoInMag = Weapon.Magazine;
                    _heat = 0f;
                    CombatEvents.RaiseReloadFinished(this, Weapon);
                }
                return;
            }

            if (!CanFire) return;

            _fireT -= dt;
            float interval = Mathf.Max(CombatConfig.MinFireInterval, 1f / (Weapon.FireRate * AttackSpeedMultiplier));
            if (_fireT > 0f) return;
            _fireT = interval;

            if (AmmoInMag <= 0) { StartReload(); return; }

            Fire(aim);
        }

        void StartReload()
        {
            if (_reloadT > 0f) return;
            _reloadT = Weapon.ReloadSeconds / AttackSpeedMultiplier;
            CombatEvents.RaiseReloadStarted(this, Weapon);
        }

        void ConsumeAmmo(int n = 1)
        {
            AmmoInMag -= n;
            if (AmmoInMag <= 0 && Weapon.Mechanic != WeaponMechanic.Beam) StartReload();
        }

        void Fire(AimTarget aim)
        {
            // v3: событийного пути урона по колонне БОЛЬШЕ НЕТ. Единственный вход
            // урона по колонне наград — IDamageable.ApplyDamage физическим
            // снарядом живого стека Weapons (WeaponController/WeaponProjectile);
            // двойного счёта быть не должно. Legacy-Shooter при прицеле Column
            // просто ведёт обычный огонь по текущей линии, урон колонне не наносит.

            var alive = CombatServices.Zombies != null ? CombatServices.Zombies.Alive : null;
            if (alive == null) return;

            int lane = CurrentLane;
            Vector3 muzzle = Muzzle != null ? Muzzle.position : transform.position + Vector3.up * 1.3f;

            // Механики — канонические (Weapons.WeaponMechanic, интеграция A-2).
            switch (Weapon.Mechanic)
            {
                case WeaponMechanic.Mortar:
                    FireMortar(alive);
                    ConsumeAmmo();
                    break;

                case WeaponMechanic.Net:
                    FireNet(alive, lane);
                    ConsumeAmmo();
                    break;

                case WeaponMechanic.Thermobaric:
                    FireThermobaric(alive, lane);
                    ConsumeAmmo();
                    break;

                case WeaponMechanic.Stream:
                    FireStream(alive, lane);
                    ConsumeAmmo();
                    break;

                case WeaponMechanic.Beam:
                    _heat += 1f / Weapon.FireRate;
                    // ASSUMPTION: темп роста заряда +2% за выстрел до капа +30% —
                    // в базе знаний зафиксирован только кап; сверить с balance-spec §«Игла».
                    _charge = Mathf.Min(0.30f, _charge + 0.02f);
                    SpawnProjectile(lane, muzzle, pierce: true);
                    CombatEvents.RaiseShot(this, Weapon);
                    if (_heat >= 6f)
                    {
                        _charge = 0f;   // перегрев сбрасывает заряд
                        StartReload();  // остывание 2.0 с = ReloadSeconds «Иглы» (адаптер: CooldownTime)
                    }
                    break;

                default:
                    // Обычные стволы и залповые: число снарядов и пробитие — из
                    // канонических данных (ProjectilesPerShot: револьверы = 2;
                    // Pierce: арбалет и «Полярис»).
                    int shots = Mathf.Max(1, Weapon.Data.ProjectilesPerShot);
                    for (int i = 0; i < shots; i++)
                        SpawnProjectile(lane, muzzle + (shots > 1 ? Vector3.right * (0.15f * i) : Vector3.zero),
                                        pierce: Weapon.Data.Pierce);
                    ConsumeAmmo(shots);
                    CombatEvents.RaiseShot(this, Weapon);
                    break;
            }

            // «Ключ»: подствольник срабатывает САМ в ближней зоне, основной огонь не прерывает.
            if (Weapon.Mechanic == WeaponMechanic.DualContour) TryUnderbarrel(alive, lane);
        }

        void SpawnProjectile(int lane, Vector3 muzzle, bool pierce)
        {
            var pool = CombatServices.Projectiles;
            if (pool == null) return;
            var p = pool.Get();
            if (p == null) return; // пул исчерпан — выстрел потерян (кап 90)
            p.Launch(this, Weapon, lane, muzzle, CombatConfig.BulletSpeed, pierce);
        }

        // --- «Факел» / «Ржавчина»: тик бьёт всех в линии в пределах дальности струи ---
        void FireStream(IReadOnlyList<IZombieTarget> alive, int lane)
        {
            Targeting.CollectInLane(alive, lane, _laneBuffer);
            // Струи различаются каноническим профилем: «Факел» — Flame (огонь),
            // «Ржавчина» — Acid (яд). Дальность струи — RangeFactor данных.
            bool poison = Weapon.Falloff == FalloffProfile.Acid;
            bool any = false;
            for (int i = 0; i < _laneBuffer.Count; i++)
            {
                var z = _laneBuffer[i];
                float dist = Mathf.Abs(transform.position.z - z.Position.z);
                if (DamageFalloff.RangeFactor(Weapon.Data, dist) <= 0f) continue;
                WeaponMechanics.DealHit(this, Weapon, z, 1f,
                    poison ? DamageKind.Poison : DamageKind.Fire);
                var fx = z.Transform.GetComponent<StatusEffects>();
                if (fx != null)
                {
                    if (poison) fx.ApplyPoison();
                    else fx.ApplyBurn();
                }
                any = true;
            }
            if (any) CombatEvents.RaiseShot(this, Weapon);
        }

        // --- «Ступа»: самая плотная группа вне линии прицела, телеграф 0.8 с, взрыв 50 AoE ---
        void FireMortar(IReadOnlyList<IZombieTarget> alive)
        {
            var center = Targeting.DensestGroupCenter(alive, 2.2f, out _);
            if (center == null) return;
            _mortars.Add(new PendingMortar { Center = center.Position, T = 0.8f });
            CombatEvents.RaiseShot(this, Weapon);
        }

        void UpdateMortars(float dt)
        {
            for (int i = _mortars.Count - 1; i >= 0; i--)
            {
                var m = _mortars[i];
                m.T -= dt;
                if (m.T > 0f) { _mortars[i] = m; continue; }
                // ASSUMPTION: соседние линии 40% реализованы радиусом: полный урон в R2.2,
                // к краю R3.4 спад до 40% (в базе: «50 AoE, соседние линии 40%» без геометрии).
                WeaponMechanics.Explode(this, m.Center, Weapon.Damage, 2.2f, 3.4f, 0.4f, DamageKind.Explosion);
                _mortars.RemoveAt(i);
            }
        }

        // --- «Тенёта»: сеть на переднего зомби линии (дальность 16) ---
        void FireNet(IReadOnlyList<IZombieTarget> alive, int lane)
        {
            var front = Targeting.FrontInLane(alive, lane);
            Vector3 center;
            if (front != null && Mathf.Abs(transform.position.z - front.Position.z) <= Weapon.MaxRange)
                center = front.Position;
            else
                center = new Vector3(CombatConfig.LanesX[lane], 0f, transform.position.z - Weapon.MaxRange);
            WeaponMechanics.DeployNet(this, center);
            CombatEvents.RaiseShot(this, Weapon);
        }

        // --- «Пекло»: 1-й выстрел — облако R2.4 на 3.0 с без урона; 2-й — подрыв 55 всем внутри ---
        void FireThermobaric(IReadOnlyList<IZombieTarget> alive, int lane)
        {
            if (_cloudActive)
            {
                WeaponMechanics.Explode(this, _cloudPos, Weapon.Damage, 2.4f, 2.4f, 1f, DamageKind.Explosion);
                _cloudActive = false;
                CombatEvents.RaiseShot(this, Weapon);
                return;
            }
            var front = Targeting.FrontInLane(alive, lane);
            _cloudPos = front != null ? front.Position
                : new Vector3(CombatConfig.LanesX[lane], 0f, transform.position.z - 12f);
            _cloudActive = true;
            _cloudT = 3.0f;
            CombatEvents.RaiseShot(this, Weapon);
        }

        void UpdateCloud(float dt)
        {
            if (!_cloudActive) return;
            _cloudT -= dt;
            if (_cloudT <= 0f) _cloudActive = false; // облако рассеялось без подрыва
        }

        // --- «Ключ»: автоподствольник 6×4 в ближней зоне ---
        void TryUnderbarrel(IReadOnlyList<IZombieTarget> alive, int lane)
        {
            if (_underCharges <= 0) return;
            var front = Targeting.FrontInLane(alive, lane);
            if (front == null) return;
            if (Mathf.Abs(transform.position.z - front.Position.z) > CombatConfig.NearZoneMax) return;

            _underCharges--;
            // 6 дробин × 4 урона по переднему (как средняя зона «Грома», но фикс. числа «Ключа»).
            for (int i = 0; i < 6; i++)
            {
                if (front == null || !front.IsAlive) break;
                float dmg = 4f * DamageMultiplier;
                if (Random.value < CombatConfig.CritChance) dmg *= CombatConfig.CritMultiplier;
                bool died = front.ApplyDamage(dmg, DamageKind.Pellet);
                CombatEvents.RaiseHit(this, front, dmg, false, died);
            }
        }

        void UpdateUnderbarrel(float dt)
        {
            if (Weapon == null || Weapon.Mechanic != WeaponMechanic.DualContour) return;
            if (_underCharges >= 2) return;
            _underReloadT += dt;
            if (_underReloadT >= 3.5f) // пассивная перезарядка одного заряда
            {
                _underReloadT = 0f;
                _underCharges++;
            }
        }
    }
}
