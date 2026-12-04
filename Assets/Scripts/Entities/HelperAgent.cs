using System;
using UnityEngine;
using LastFrontier.Weapons;

namespace LastFrontier.Entities
{
    /// <summary>
    /// Помощник-клон: стрелок на каноническом стеке Weapons. Использует тот же
    /// ствол и те же бонусы темпа/урона, что герой, но свой WeaponInstance —
    /// магазин, перезарядка, облако «Пекла» и подствольник независимы
    /// (knowledge-base §4). Стоит рядом с героем на своём слоте (смещения
    /// задаёт SquadCoordinator), лицом −Z.
    ///
    /// Клон-щит: любой удар зомби по отряду убивает помощника вместо урона
    /// герою — KillAsShield() из SquadCoordinator.ResolveZombieStrike.
    /// </summary>
    [RequireComponent(typeof(WeaponController))]
    public sealed class HelperAgent : MonoBehaviour, Pooling.IPoolable
    {
        public WeaponController Weapon { get; private set; }
        public bool IsAlive { get; private set; }
        /// <summary>Номер слота в строю (0..5) — позиция рядом с героем.</summary>
        public int Slot { get; private set; }

        public event Action<HelperAgent> Died;

        private float _deathT = -1f;

        private void Awake()
        {
            Weapon = GetComponent<WeaponController>();
        }

        /// <summary>Активация из пула на слоте: позиция выставит SquadCoordinator.</summary>
        public void Activate(int slot)
        {
            Slot = slot;
            IsAlive = true;
            _deathT = -1f;
            transform.rotation = Quaternion.Euler(0f, 180f, 0f); // лицо −Z
            if (Weapon != null) Weapon.AutoFire = true;
        }

        /// <summary>Гибель клоном-щитом: один удар зомби = один помощник.</summary>
        public void KillAsShield()
        {
            if (!IsAlive) return;
            IsAlive = false;
            if (Weapon != null) Weapon.AutoFire = false;
            _deathT = 0f; // короткое падение, затем SquadCoordinator вернёт в пул
            Action<HelperAgent> h = Died;
            if (h != null) h(this);
        }

        /// <summary>0..1 прогресс падения для анимационного слоя; -1 — жив.</summary>
        public float DeathFallProgress { get; private set; } = -1f;

        private void Update()
        {
            if (_deathT < 0f) return;
            _deathT += Time.deltaTime;
            DeathFallProgress = Mathf.Clamp01(_deathT / 0.35f);
            if (_deathT >= 1.35f) // та же проверка §7, что у ZombieAgent: падение 0.35 с + лёжка ровно 1.0 с после падения
            {
                _deathT = -1f;
                gameObject.SetActive(false);
            }
        }

        void Pooling.IPoolable.OnTakenFromPool() { DeathFallProgress = -1f; }
        void Pooling.IPoolable.OnReturnedToPool()
        {
            IsAlive = false;
            _deathT = -1f;
            DeathFallProgress = -1f;
        }
    }
}
