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

        private void Update()
        {
            if (!IsAlive) { Weapon.AutoFire = false; return; }

            int lane = CurrentLane;
            bool touching = false;
            if (Aim != null)
            {
                touching = Aim.IsTouching;
                if (Aim.Current.Kind == AimKind.Lane)
                    lane = Aim.Current.Lane;
            }

            if (lane != CurrentLane)
            {
                CurrentLane = lane;
                Weapon.NotifyAimChanged();
            }

            float targetX = Lanes != null ? Lanes.GetX(CurrentLane) : CombatConfig.LanesX[CurrentLane];
            Vector3 pos = transform.position;
            pos.x = Mathf.MoveTowards(pos.x, targetX, LaneMoveSpeed * Time.deltaTime);
            transform.position = pos;

            Weapon.AutoFire = CanShoot && touching;
        }
    }
}
