using System;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Облако термобарики «Пекло» (new-weapons-2-spec §2.20): первый выстрел
    /// распыляет аэрозоль — облако R2,4 живёт 3,0 с и урона НЕ наносит;
    /// второй выстрел владельца подрывает его: 55 урона всем внутри без
    /// падения по радиусу. Облако одно на стрелка — состояние хранится
    /// в WeaponInstance владельца. Компонент пулится WeaponController.
    /// </summary>
    public sealed class PekloCloud : MonoBehaviour
    {
        private float _lifetime;
        private float _timer;
        private WeaponData _data;

        public bool IsAlive { get; private set; }
        public Vector3 Center => transform.position;
        public float RemainingTime => IsAlive ? Mathf.Max(0f, _timer) : 0f;

        /// <summary>Облако рассеялось без подрыва (истёк срок жизни).</summary>
        public event Action<PekloCloud> OnExpired;

        public void Activate(Vector3 center, WeaponData data)
        {
            _data = data;
            transform.position = center;
            _lifetime = data.CloudLifetime;
            _timer = _lifetime;
            IsAlive = true;
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!IsAlive) return;
            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                IsAlive = false;
                OnExpired?.Invoke(this);
                gameObject.SetActive(false);
            }
        }

        /// <summary>Подрыв владельцем: объёмный взрыв без падения по радиусу.</summary>
        public void Detonate(in WeaponFireContext ctx)
        {
            if (!IsAlive) return;
            IsAlive = false;
            ExplosionUtility.ExplodeFlat(transform.position, _data.Damage, _data.CloudRadius,
                WeaponId.Peklo, ctx);
            gameObject.SetActive(false);
        }

        public void ForceClear()
        {
            IsAlive = false;
            gameObject.SetActive(false);
        }
    }
}
