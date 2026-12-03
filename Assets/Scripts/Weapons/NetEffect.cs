using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Сеть «Тенёт» (new-weapons-2-spec §2.19): раскрывается на первом зомби
    /// линии или на 15 юнитах; все обычные зомби в радиусе 1,8 стягиваются
    /// к центру за 0,3 с и обездвиживаются на 1,8 с. Толстяк: обездвиживание
    /// 0,9 с, стяжка только 0,6. Босс/Гигант: не стягиваются и не держатся —
    /// только замедление 50% на 1,8 с. Прыгун в прыжке сетью не накрывается.
    /// Эффекты применяются мгновенно через HitContext (плавную стяжку
    /// анимирует сторона цели), компонент живёт как визуал до конца
    /// обездвиживания и возвращается в пул WeaponController.
    /// </summary>
    public sealed class NetEffect : MonoBehaviour
    {
        private float _timer;
        public bool IsActive { get; private set; }

        /// <summary>Владелец пула (ставит WeaponController при создании).</summary>
        public WeaponController Owner;

        private static readonly List<IWeaponTarget> Buffer = new List<IWeaponTarget>(16);

        public void Deploy(Vector3 center, WeaponData data, in WeaponFireContext ctx)
        {
            transform.position = center;
            IsActive = true;
            gameObject.SetActive(true);
            _timer = data.NetImmobilizeDuration;

            TargetRegistry.QueryRadius(center, data.NetRadius, Buffer);
            for (int i = 0; i < Buffer.Count; i++)
            {
                IWeaponTarget t = Buffer[i];
                if (t.IsAirborne) continue; // прыгун в прыжке выше сети

                if (t.IsBoss || t.IsGiant)
                {
                    // Сеть рвётся, но мешает: только замедление.
                    t.ReceiveHit(new HitContext
                    {
                        SourceWeapon = WeaponId.Teneta,
                        Damage = 0f,
                        SlowPercent = data.NetBossSlowPercent,
                        SlowDuration = data.NetImmobilizeDuration
                    });
                    continue;
                }

                HitContext hit = new HitContext
                {
                    SourceWeapon = WeaponId.Teneta,
                    Damage = 0f,
                    HasPull = true,
                    PullTo = center,
                    PullDuration = data.NetPullDuration,
                    PullMaxDistance = t.IsFatty ? data.NetFattyPullDistance : -1f,
                    ImmobilizeDuration = t.IsFatty
                        ? data.NetFattyImmobilizeDuration
                        : data.NetImmobilizeDuration
                };
                t.ReceiveHit(in hit);
            }
        }

        private void Update()
        {
            if (!IsActive) return;
            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                IsActive = false;
                gameObject.SetActive(false);
                if (Owner != null)
                    Owner.ReleaseNet(this);
            }
        }

        public void ForceClear()
        {
            IsActive = false;
            gameObject.SetActive(false);
        }
    }
}
