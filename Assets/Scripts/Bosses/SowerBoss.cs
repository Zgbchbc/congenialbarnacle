// 🌱 СЕЯТЕЛЬ. HP ×110, рост 2.10. Слабости-меша нет.
// Механика: цикл посева 3.2 с — босс засевает линию облаком спор (DoT-зона на земле):
// стоя в облаке, герой и зомби получают периодический урон; из спор на своей линии со
// временем «прорастают» шипы, расширяя зону. Фаза 2: посев сразу на две линии.
using System.Collections;
using System.Collections.Generic;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public class SowerBoss : BossBase
    {
        /// <summary>HP-множитель по difficulty-spec §3.3: Сеятель ×16 (аудит баланса §3.2).</summary>
        protected override float SpecHpMultiplier => 16f;

        [Header("Сеятель")]
        [Tooltip("Цикл посева, с.")]
        public float SowCycleSeconds = 3.2f;
        [Tooltip("Телеграф посева (мешочек спор pouch поднят), с.")]
        public float SowTelegraphSeconds = 0.7f;
        [Tooltip("Жизнь облака спор, с.")]
        public float CloudLifetime = 6f;
        [Tooltip("Радиус облака.")]
        public float CloudRadius = 1.6f;
        [Tooltip("Урон в секунду по стоящим в облаке (в единицах баланса).")]
        public float CloudDps = 6f;
        [Tooltip("Визуал облака спор (префаб с простым таймером жизни).")]
        public GameObject SporeCloudPrefab;

        class Cloud { public Vector3 Pos; public float Until; public GameObject View; }
        readonly List<Cloud> _clouds = new List<Cloud>();
        float _cooldown;
        bool _attacking;

        protected override void OnSpawned()
        {
            _cooldown = 1.2f;
            _attacking = false;
            _clouds.Clear();
        }

        protected override void TickBoss()
        {
            TickClouds();
            if (_attacking) return;
            AdvanceToHeroLine(2.6f);
            _cooldown -= Time.deltaTime;
            if (_cooldown <= 0f) StartCoroutine(SowRoutine());
        }

        IEnumerator SowRoutine()
        {
            _attacking = true;
            Telegraph("SowSpores");
            yield return new WaitForSeconds(SowTelegraphSeconds);
            if (!IsAlive) yield break;

            SeedLane(World.Player != null ? World.Player.CurrentLane : Lane);
            if (InPhase2)
            {
                int other = (Lane + (Random.value < 0.5f ? 1 : World.LaneCount - 1)) % World.LaneCount;
                SeedLane(other);
            }
            _cooldown = SowCycleSeconds;
            _attacking = false;
        }

        void SeedLane(int lane)
        {
            var c = new Cloud
            {
                Pos = new Vector3(World.LaneX(lane), 0f, World.HeroLineZ - 1.2f),
                Until = Time.time + CloudLifetime,
            };
            if (SporeCloudPrefab != null)
            {
                c.View = Instantiate(SporeCloudPrefab, c.Pos, Quaternion.identity);
                Destroy(c.View, CloudLifetime);
            }
            _clouds.Add(c);
        }

        void TickClouds()
        {
            for (int i = _clouds.Count - 1; i >= 0; i--)
            {
                var c = _clouds[i];
                if (Time.time >= c.Until) { _clouds.RemoveAt(i); continue; }
                // DoT по герою, если стоит в облаке.
                if (World.Player != null && World.Player.IsAlive)
                {
                    Vector3 pp = World.Player.Position; pp.y = 0f;
                    Vector3 cp = c.Pos; cp.y = 0f;
                    if (Vector3.Distance(pp, cp) <= CloudRadius)
                        World.Player.TakeFlatDamage(CloudDps * Time.deltaTime, gameObject);
                }
                // Споры вредят и толпе — игрок может заманивать зомби в облако.
                foreach (var z in World.ZombiesInRadius(c.Pos, CloudRadius))
                    if (!z.IsBoss) z.TakeDamage(CloudDps * Time.deltaTime, DamageKind.Poison, gameObject);
            }
        }

        protected override void OnDied()
        {
            foreach (var c in _clouds) if (c.View != null) Destroy(c.View);
            _clouds.Clear();
        }
    }
}
