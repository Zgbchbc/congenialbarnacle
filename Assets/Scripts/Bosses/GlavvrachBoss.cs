// 💉 ХИРУРГ — «Главврач». HP ×110, рост 1.88, скорость 0.85× (самый подвижный из новых).
// Слабость: weak_ampoule_bag — сумка с ампулами (HP ×6): разрушение лишает реанимации
// и бросков шприцов до конца боя.
// Атаки: реанимация трупов (в его бою трупы лежат 10 с; телеграф 1.2 с, фаза 2 — 0.9 с;
// поднятый: 50% HP, +15% скорости, живёт 8 с / фаза 2 — 6 с; труп добивается за ×2 HP);
// шприцы по линиям (телеграф 0.5 с каждый; 1 хит + дебафф прицела 1.5 с);
// рывок со скальпелем (телеграф 0.9 с; 2 хита; после — 1.5 с «отдышки», окно фокуса);
// фаза 2: стерильное поле — едкое облако на линии 6 с, урон всем стоящим раз в 1 с.
using System.Collections;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public class GlavvrachBoss : BossBase
    {
        /// <summary>HP-множитель по difficulty-spec §3.3: Главврач ×18 (аудит баланса §3.2).</summary>
        protected override float SpecHpMultiplier => 18f;

        [Header("Главврач")]
        [Tooltip("Сколько трупы лежат в его бою (обычно ~2 с) — часть механики арены боя.")]
        public float CorpseLingerSeconds = 10f;
        public float ReviveTelegraphPhase1 = 1.2f;
        public float ReviveTelegraphPhase2 = 0.9f;
        public float RevivedHpFraction = 0.5f;
        public float RevivedSpeedMultiplier = 1.15f;
        public float RevivedLifePhase1 = 8f;
        public float RevivedLifePhase2 = 6f;
        public float ReviveRange = 6f;
        public float ReviveCooldown = 5f;
        public float SyringeTelegraphSeconds = 0.5f;
        public int SyringeCount = 3;
        public float SyringeDebuffSeconds = 1.5f;
        public float SyringeCooldown = 8f;
        public float DashTelegraphSeconds = 0.9f;
        public float DashSpeed = 14f;
        public float DashRecoverySeconds = 1.5f;
        public float DashCooldown = 9f;
        public float CloudTelegraphSeconds = 0.7f;
        public float CloudDuration = 6f;
        public float CloudDamagePerSecond = 20f;
        public float CloudCooldown = 12f;
        [Tooltip("weak_ampoule_bag на поясе босса.")]
        public WeakPoint AmpouleBag;
        [Tooltip("Визуал облака стерильного поля.")]
        public GameObject SterileCloudPrefab;

        public event System.Action<int> SyringeTelegraph; // линия бликует перед броском
        public event System.Action<int> CloudTelegraph;   // круг на линии

        float _reviveTimer;
        float _syringeTimer;
        float _dashTimer;
        float _cloudTimer;
        bool _attacking;
        bool _bagLost;

        protected override void OnSpawned()
        {
            _reviveTimer = 3f; _syringeTimer = 5f; _dashTimer = 7f; _cloudTimer = 9f;
            _attacking = false;
            _bagLost = false;
            if (AmpouleBag != null) AmpouleBag.Destroyed += _ => { _bagLost = true; };
            // Спавнер/менеджер трупов читает это значение, пока жив Главврач (см. CorpseLingerSeconds).
        }

        protected override void TickBoss()
        {
            if (_attacking) return;

            // Реанимация приоритетна, если рядом есть труп и сумка цела.
            _reviveTimer -= Time.deltaTime;
            if (!_bagLost && _reviveTimer <= 0f)
            {
                var corpse = World.NearestCorpse(transform.position, ReviveRange);
                if (corpse != null && !corpse.IsRevived)
                {
                    StartCoroutine(ReviveRoutine(corpse));
                    _reviveTimer = ReviveCooldown;
                    return;
                }
                _reviveTimer = 1f; // перепроверить через секунду
            }

            AdvanceToHeroLine(2.2f);

            _dashTimer -= Time.deltaTime;
            if (_dashTimer <= 0f)
            {
                StartCoroutine(DashRoutine());
                _dashTimer = DashCooldown;
                return;
            }

            if (!_bagLost)
            {
                _syringeTimer -= Time.deltaTime;
                if (_syringeTimer <= 0f)
                {
                    StartCoroutine(SyringeRoutine());
                    _syringeTimer = SyringeCooldown;
                    return;
                }
            }

            if (InPhase2)
            {
                _cloudTimer -= Time.deltaTime;
                if (_cloudTimer <= 0f)
                {
                    StartCoroutine(CloudRoutine());
                    _cloudTimer = CloudCooldown;
                }
            }
        }

        IEnumerator ReviveRoutine(IZombieCorpse corpse)
        {
            _attacking = true;
            Telegraph("Reanimate");
            // Идёт к трупу и приседает: самое долгое уязвимое окно среди боссов (спека).
            float telegraph = InPhase2 ? ReviveTelegraphPhase2 : ReviveTelegraphPhase1;
            float t = 0f;
            while (t < telegraph)
            {
                if (!IsAlive) yield break;
                Vector3 p = transform.position;
                Vector3 target = corpse.Position; target.y = p.y;
                transform.position = Vector3.MoveTowards(p, target, CurrentSpeed * 1.6f * Time.deltaTime);
                t += Time.deltaTime;
                yield return null;
            }
            if (!IsAlive || corpse.IsRevived) { _attacking = false; yield break; }
            float life = InPhase2 ? RevivedLifePhase2 : RevivedLifePhase1;
            corpse.Revive(RevivedHpFraction, RevivedSpeedMultiplier, life);
            _attacking = false;
        }

        IEnumerator SyringeRoutine()
        {
            _attacking = true;
            var lanes = new System.Collections.Generic.List<int> { 0, 1, 2 };
            // Первый шприц — всегда по линии героя, остальные — по остальным линиям.
            int heroLane = World.Player != null ? World.Player.CurrentLane : 1;
            lanes.Remove(heroLane);
            lanes.Insert(0, heroLane);
            int count = Mathf.Min(SyringeCount, lanes.Count);
            for (int i = 0; i < count; i++)
            {
                Telegraph("SyringeThrow");
                SyringeTelegraph?.Invoke(lanes[i]);
                yield return new WaitForSeconds(SyringeTelegraphSeconds);
                if (!IsAlive) yield break;
                if (World.Player != null && World.Player.IsAlive && World.Player.CurrentLane == lanes[i])
                {
                    World.Player.TakeHit(1, gameObject);
                    World.Player.ApplyAimDebuff(SyringeDebuffSeconds);
                }
            }
            _attacking = false;
        }

        IEnumerator DashRoutine()
        {
            _attacking = true;
            Telegraph("ScalpelDash");
            int lane = World.Player != null ? World.Player.CurrentLane : Lane;
            MoveTowardLane(lane, 3.5f); // фиксация взгляда на линии героя во время телеграфа
            yield return new WaitForSeconds(DashTelegraphSeconds);
            if (!IsAlive) yield break;

            Lane = lane;
            // Рывок по прямой к рубежу.
            while (transform.position.z < World.HeroLineZ - 1.1f)
            {
                if (!IsAlive) yield break;
                Vector3 p = transform.position;
                p.x = Mathf.MoveTowards(p.x, World.LaneX(lane), 3.5f * Time.deltaTime);
                p.z += DashSpeed * Time.deltaTime;
                transform.position = p;
                yield return null;
            }
            if (World.Player != null && World.Player.IsAlive && World.Player.CurrentLane == lane)
                World.Player.TakeHit(2, gameObject); // рывок = 2 хита

            // «Отдышка» у рубежа — окно фокуса игрока.
            yield return new WaitForSeconds(DashRecoverySeconds);
            _attacking = false;
        }

        IEnumerator CloudRoutine()
        {
            _attacking = true;
            Telegraph("SterileField");
            int lane = World.Player != null ? World.Player.CurrentLane : Lane;
            CloudTelegraph?.Invoke(lane);
            yield return new WaitForSeconds(CloudTelegraphSeconds);
            if (!IsAlive) yield break;
            var zone = new GameObject("SterileFieldZone");
            zone.transform.position = new Vector3(World.LaneX(lane), 0f, World.HeroLineZ - 1.4f);
            var field = zone.AddComponent<SterileField>();
            field.Initialize(World, CloudDuration, CloudDamagePerSecond, 1.5f, gameObject);
            if (SterileCloudPrefab != null)
            {
                var view = Instantiate(SterileCloudPrefab, zone.transform.position, Quaternion.identity);
                view.transform.SetParent(zone.transform);
            }
            _attacking = false;
        }
    }

    /// <summary>Едкое облако «стерильного поля»: урон ВСЕМ стоящим внутри раз в 1 с — и герою, и зомби.</summary>
    [DisallowMultipleComponent]
    public class SterileField : MonoBehaviour
    {
        IBossWorld _world;
        GameObject _owner;
        float _until;
        float _dps;
        float _radius;
        float _nextTickAt;

        public void Initialize(IBossWorld world, float duration, float dps, float radius, GameObject owner)
        {
            _world = world; _owner = owner; _dps = dps; _radius = radius;
            _until = Time.time + duration;
            _nextTickAt = Time.time + 1f;
        }

        void Update()
        {
            if (_world == null) return;
            if (Time.time >= _until) { Destroy(gameObject); return; }
            if (Time.time < _nextTickAt) return;
            _nextTickAt = Time.time + 1f;
            if (_world.Player != null && _world.Player.IsAlive)
            {
                Vector3 pp = _world.Player.Position; pp.y = 0f;
                Vector3 cp = transform.position; cp.y = 0f;
                if (Vector3.Distance(pp, cp) <= _radius) _world.Player.TakeHit(1, _owner);
            }
            foreach (var z in _world.ZombiesInRadius(transform.position, _radius))
                if (!z.IsBoss) z.TakeDamage(_dps, DamageKind.Poison, _owner);
        }
    }
}
