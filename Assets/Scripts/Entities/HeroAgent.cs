using System;
using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Weapons;

namespace LastFrontier.Entities
{
    /// <summary>
    /// Герой (Егор Савин): HP, позиция на линии прицела, стрельба каноническим
    /// стеком Weapons (WeaponController на этом же объекте или ребёнке).
    /// Игрок только целится и двигает героя пальцем (AimController) — огонь
    /// автоматический: WeaponController.AutoFire включается, пока палец на
    /// экране и забег идёт (CanShoot ставит SquadCoordinator по состоянию
    /// GameManager).
    ///
    /// Герой стоит лицом −Z (rotation.y = π), движется между линиями плавно
    /// (7 м/с), при смене линии сообщает WeaponController.NotifyAimChanged
    /// (сброс заряда «Иглы»). Урон герою — только через SquadCoordinator
    /// (клон-щит) или прямые источники боссов: ApplyDamage.
    /// </summary>
    [RequireComponent(typeof(WeaponController))]
    public sealed class HeroAgent : MonoBehaviour
    {
        [Header("Ссылки")]
        public AimController Aim;
        public Core.LaneSystem Lanes;

        [Header("Параметры")]
        public float MaxHp = CombatConfig.HeroMaxHpDefault;
        public float LaneMoveSpeed = 7f;
        [Tooltip("Скорость разворота к объекту прицела (колонна/ворота), град/с")]
        public float TurnSpeed = 540f;

        public float CurrentHp { get; private set; }
        public bool IsAlive { get { return CurrentHp > 0f; } }
        public WeaponController Weapon { get; private set; }
        public int CurrentLane { get; private set; }

        /// <summary>Разрешение на огонь (палец на экране + забег идёт). Ставит SquadCoordinator.</summary>
        public bool CanShoot;

        public event Action Died;
        public event Action<float> Damaged;

        private void Awake()
        {
            Weapon = GetComponent<WeaponController>();
            // Колонну/ворота поражает только герой (IHeroOnlyTarget, дизайн v2).
            if (Weapon != null) Weapon.IsHeroOwned = true;
            CurrentHp = MaxHp;
            CurrentLane = 1;
        }

        /// <summary>Сброс на старте забега: позиция — центральная линия, HP полное.</summary>
        public void ResetForRun()
        {
            CurrentHp = MaxHp;
            CurrentLane = 1;
            Vector3 p = Lanes != null ? Lanes.HeroPoint(CurrentLane)
                : new Vector3(CombatConfig.LanesX[1], 0f, CombatConfig.HeroZ);
            transform.position = p;
            transform.rotation = Quaternion.Euler(0f, 180f, 0f); // лицо −Z, к зомби
            gameObject.SetActive(true);
        }

        /// <summary>Лечение в пределах максимума (+100 HP максимум НЕ растит — knowledge-base §7).</summary>
        public void Heal(float amount)
        {
            if (!IsAlive) return;
            CurrentHp = Mathf.Min(MaxHp, CurrentHp + amount);
        }

        /// <summary>Прямой урон герою (минуя клон-щит: машина Гиганта, зоны боссов).</summary>
        public float ApplyDamage(float amount)
        {
            if (!IsAlive || amount <= 0f) return 0f;
            float absorbed = Mathf.Min(amount, CurrentHp);
            CurrentHp -= amount;
            Action<float> d = Damaged;
            if (d != null) d(absorbed);
            if (CurrentHp <= 0f)
            {
                CurrentHp = 0f;
                Action h = Died;
                if (h != null) h();
            }
            return absorbed;
        }

        private AimKind _lastAimKind = AimKind.Lane;

        private void Update()
        {
            if (!IsAlive) { Weapon.AutoFire = false; return; }

            int lane = CurrentLane;
            bool touching = false;
            AimKind aimKind = AimKind.Lane;
            if (Aim != null)
            {
                touching = Aim.IsTouching;
                aimKind = Aim.Current.Kind;
                if (aimKind == AimKind.Lane)
                    lane = Aim.Current.Lane;
            }

            if (lane != CurrentLane)
            {
                CurrentLane = lane;
                Weapon.NotifyAimChanged();
            }
            else if (aimKind != _lastAimKind)
            {
                // Смена цели прицела линия ↔ колонна/ворота — тоже смена прицела
                // для заряда «Иглы» (WeaponController.NotifyAimChanged).
                Weapon.NotifyAimChanged();
            }
            _lastAimKind = aimKind;

            float targetX = Lanes != null ? Lanes.GetX(CurrentLane) : CombatConfig.LanesX[CurrentLane];
            Vector3 pos = transform.position;
            pos.x = Mathf.MoveTowards(pos.x, targetX, LaneMoveSpeed * Time.deltaTime);
            transform.position = pos;

            // Разворот к цели прицела. Weapons стреляет по Muzzle.forward, а
            // колонна (−3,8; z 3) и ворота (+3,8; z 3) стоят ПО БОКАМ от линий:
            // без разворота снаряды физически летят мимо них вдоль −Z, и урон
            // по ним не регистрируется вовсе. Линии — лицо −Z, как раньше;
            // колонна/ворота — герой поворачивается к объекту AimController
            // (его экранные зоны и есть прицел игрока). Помощники не
            // поворачиваются: по колонне/воротам работает только герой.
            float desiredYaw = 180f;
            if (Aim != null && aimKind != AimKind.Lane)
            {
                Transform target = aimKind == AimKind.Column ? Aim.ColumnTarget : Aim.GatesTarget;
                if (target != null)
                {
                    Vector3 to = target.position - transform.position;
                    to.y = 0f;
                    if (to.sqrMagnitude > 0.04f)
                        desiredYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                }
            }
            // v3 (§2.2): угол огня героя от −Z клампится ±65° — игрок
            // физически не может целиться шире, прицел по колонне/воротам —
            // та же точка прицела, а не отдельная механика.
            float aimDelta = Mathf.DeltaAngle(180f, desiredYaw);
            desiredYaw = 180f + Mathf.Clamp(aimDelta,
                -CombatConfig.HeroAimMaxAngleDeg, CombatConfig.HeroAimMaxAngleDeg);

            float yaw = Mathf.MoveTowardsAngle(transform.rotation.eulerAngles.y,
                desiredYaw, TurnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Weapon.AutoFire = CanShoot && touching;
        }
    }
}
