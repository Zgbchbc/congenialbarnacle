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

        // Визуальный слой: ребёнок «Visual» с мешем раскрытой сети
        // (WeaponData.NetMesh, рецепт models-projectiles §4.1: круг Ø3,6
        // на высоте 0,5, раскрытие шкалой за 0,15 с). Механика стяжки и
        // обездвиживания от визуала не зависит.
        private Transform _visual;
        private MeshFilter _netFilter;
        private MeshRenderer _netRenderer;
        private float _deployT;
        private float _netScale = 1f;
        private const float DeployAnimTime = 0.15f;
        private const float NetMeshRadius = 1.8f; // радиус шаблона сети (Ø3,6)

        private static readonly List<IWeaponTarget> Buffer = new List<IWeaponTarget>(16);

        private void Awake() => EnsureVisual();

        private void EnsureVisual()
        {
            if (_visual != null) return;
            Transform child = transform.Find("Visual");
            if (child == null)
            {
                var go = new GameObject("Visual");
                go.transform.SetParent(transform, false);
                child = go.transform;
            }
            _visual = child;
            _netFilter = child.GetComponent<MeshFilter>();
            if (_netFilter == null) _netFilter = child.gameObject.AddComponent<MeshFilter>();
            _netRenderer = child.GetComponent<MeshRenderer>();
            if (_netRenderer == null) _netRenderer = child.gameObject.AddComponent<MeshRenderer>();
            _netRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _netRenderer.receiveShadows = false;
            // Круг сети — горизонтально на высоте 0,5 над группой (рецепт §4.1).
            _visual.localPosition = new Vector3(0f, 0.5f, 0f);
        }

        public void Deploy(Vector3 center, WeaponData data, in WeaponFireContext ctx)
        {
            transform.position = center;
            IsActive = true;
            gameObject.SetActive(true);
            _timer = data.NetImmobilizeDuration;

            // Визуал сети по данным ствола: свой меш/материал, масштаб —
            // под фактический радиус сети забега; раскрытие — шкалой 0,3→1.
            EnsureVisual();
            if (data.NetMesh != null)
            {
                _netFilter.sharedMesh = data.NetMesh;
                if (data.NetMaterial != null)
                    _netRenderer.sharedMaterial = data.NetMaterial;
            }
            _netScale = data.NetRadius > 0f ? data.NetRadius / NetMeshRadius : 1f;
            _deployT = 0f;
            _visual.localScale = Vector3.one * (_netScale * 0.3f);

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
            // Раскрытие сети шкалой за 0,15 с (только визуал).
            if (_visual != null && _deployT < DeployAnimTime)
            {
                _deployT += Time.deltaTime;
                float phase = Mathf.Clamp01(_deployT / DeployAnimTime);
                float s = 0.3f + 0.7f * (phase * phase * (3f - 2f * phase)); // smoothstep
                _visual.localScale = Vector3.one * (_netScale * s);
            }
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
