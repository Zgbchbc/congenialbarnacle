// ⚡ ЭЛЕКТРИК — «Фазан». HP ×100, рост 1.95, скорость 0.8× (самый быстрый и хрупкий из новых).
// Слабость: weak_transformer_L/R арены (HP ×10 каждый): разрушение = КЗ — стан босса 3 с
// и урон всем зомби рядом с трансформатором.
// Атаки: дуговая завеса между линиями (телеграф 0.9 с; 5 с, дуга раз в 1.2 с — переход через
// завесу в момент вспышки = 1 хит; фаза 2 — 7 с); лужа под напряжением (телеграф 0.8 с;
// 3 с, хит раз в 1 с по стоящему, бьёт и зомби); КЗ-залп по своей линии (телеграф 0.7 с);
// фаза 2: подпитка зомби (+40% скорости, щит на 1 хит, через 6 с падает замертво).
using System.Collections;
using System.Collections.Generic;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public class FazanBoss : BossBase
    {
        /// <summary>HP-множитель по difficulty-spec §3.3: Фазан ×15 (аудит баланса §3.2).</summary>
        protected override float SpecHpMultiplier => 15f;

        [Header("Фазан")]
        public float CurtainTelegraphSeconds = 0.9f;
        public float CurtainDurationPhase1 = 5f;
        public float CurtainDurationPhase2 = 7f;
        public float CurtainArcPeriod = 1.2f;
        public float CurtainCooldown = 9f;
        public float PuddleTelegraphSeconds = 0.8f;
        public float PuddleDuration = 3f;
        public float PuddleCooldown = 8f;
        public float ShortCircuitTelegraphSeconds = 0.7f;
        public float ShortCircuitCooldown = 6f;
        public float BuffSpeedMultiplier = 1.4f;
        public float BuffLifetime = 6f;
        public float BuffCooldown = 10f;
        [Tooltip("weak_transformer_L и weak_transformer_R арены подстанции.")]
        public WeakPoint[] Transformers;
        [Tooltip("Трансформатор: радиус КЗ по зомби при разрушении.")]
        public float TransformerBlastRadius = 3.5f;
        public float TransformerBlastDamage = 80f;
        public float TransformerStunSeconds = 3f;
        [Tooltip("Лужи арены по линиям (фиксированные зоны, индекс = линия).")]
        public ElectrifiedPuddle[] Puddles;

        public event System.Action<int> CurtainTelegraph;  // граница линий подсвечена
        public event System.Action<int> CurtainArcFlash;   // вспышка дуги на границе — момент опасности

        float _curtainTimer;
        float _puddleTimer;
        float _scTimer;
        float _buffTimer;
        bool _attacking;
        int _activeCurtainBoundary = -1; // граница между линиями: 0 = между 0 и 1, 1 = между 1 и 2
        float _curtainUntil;
        float _nextArcAt;

        protected override void OnSpawned()
        {
            _curtainTimer = 3f; _puddleTimer = 5f; _scTimer = 7f; _buffTimer = 6f;
            _attacking = false;
            _activeCurtainBoundary = -1;
            if (Transformers != null)
                foreach (var t in Transformers)
                    if (t != null) t.Destroyed += OnTransformerDestroyed;
            if (Puddles != null)
                foreach (var p in Puddles)
                    if (p != null) p.Initialize(World, gameObject);
        }

        void OnTransformerDestroyed(WeakPoint transformer)
        {
            // КЗ по площади: стан босса и урон толпе рядом с трансформатором.
            foreach (var z in World.ZombiesInRadius(transformer.transform.position, TransformerBlastRadius))
                if (!z.IsBoss) z.TakeDamage(TransformerBlastDamage, DamageKind.Electric, transformer.gameObject);
            ApplyStun(TransformerStunSeconds);
        }

        protected override void TickBoss()
        {
            AdvanceToHeroLine(2.4f);
            TickCurtain();
            if (_attacking) return;

            _curtainTimer -= Time.deltaTime;
            if (_curtainTimer <= 0f && _activeCurtainBoundary < 0)
            {
                StartCoroutine(CurtainRoutine());
                _curtainTimer = CurtainCooldown;
                return;
            }

            _puddleTimer -= Time.deltaTime;
            if (_puddleTimer <= 0f)
            {
                StartCoroutine(PuddleRoutine());
                _puddleTimer = PuddleCooldown;
                return;
            }

            if (InPhase2)
            {
                _scTimer -= Time.deltaTime;
                if (_scTimer <= 0f)
                {
                    StartCoroutine(ShortCircuitRoutine());
                    _scTimer = ShortCircuitCooldown;
                    return;
                }
                _buffTimer -= Time.deltaTime;
                if (_buffTimer <= 0f)
                {
                    StartCoroutine(BuffRoutine());
                    _buffTimer = BuffCooldown;
                }
            }
        }

        // Завеса живёт своим таймером параллельно атакам босса.
        void TickCurtain()
        {
            if (_activeCurtainBoundary < 0) return;
            if (Time.time >= _curtainUntil) { _activeCurtainBoundary = -1; return; }
            if (Time.time >= _nextArcAt)
            {
                _nextArcAt = Time.time + CurtainArcPeriod;
                CurtainArcFlash?.Invoke(_activeCurtainBoundary);
                // Переход героя через завесу в момент вспышки = хит: герой «на границе»,
                // если его линия — одна из двух у завесы и он прямо сейчас меняет линию.
                // Точную фазу смены линии знает контроллер героя; здесь — проверка позиции:
                // герой в полосе ±0.35 от границы в момент дуги получает хит.
                if (World.Player != null && World.Player.IsAlive)
                {
                    float boundaryX = (World.LaneX(_activeCurtainBoundary) + World.LaneX(_activeCurtainBoundary + 1)) * 0.5f;
                    if (Mathf.Abs(World.Player.Position.x - boundaryX) <= 0.35f)
                        World.Player.TakeHit(1, gameObject);
                }
            }
        }

        IEnumerator CurtainRoutine()
        {
            _attacking = true;
            Telegraph("ArcCurtain");
            int boundary = Random.Range(0, World.LaneCount - 1);
            CurtainTelegraph?.Invoke(boundary);
            yield return new WaitForSeconds(CurtainTelegraphSeconds);
            if (!IsAlive) yield break;
            _activeCurtainBoundary = boundary;
            _curtainUntil = Time.time + (InPhase2 ? CurtainDurationPhase2 : CurtainDurationPhase1);
            _nextArcAt = Time.time + CurtainArcPeriod;
            _attacking = false;
        }

        IEnumerator PuddleRoutine()
        {
            _attacking = true;
            Telegraph("LivePuddle");
            int lane = World.Player != null ? World.Player.CurrentLane : Lane;
            yield return new WaitForSeconds(PuddleTelegraphSeconds);
            if (!IsAlive) yield break;
            if (Puddles != null && lane < Puddles.Length && Puddles[lane] != null)
                Puddles[lane].Energize(PuddleDuration);
            _attacking = false;
        }

        IEnumerator ShortCircuitRoutine()
        {
            _attacking = true;
            Telegraph("ShortCircuit");
            int lane = Lane; // разряд идёт по текущей линии босса
            yield return new WaitForSeconds(ShortCircuitTelegraphSeconds);
            if (!IsAlive) yield break;
            if (World.Player != null && World.Player.IsAlive && World.Player.CurrentLane == lane)
                World.Player.TakeHit(1, gameObject);
            _attacking = false;
        }

        IEnumerator BuffRoutine()
        {
            _attacking = true;
            Telegraph("BuffZombie");
            yield return new WaitForSeconds(0.5f); // выпад кабелем — телеграф фазы 2
            if (!IsAlive) yield break;
            IZombieUnit best = null;
            float bestDist = float.MaxValue;
            foreach (var z in World.AllZombies)
            {
                if (z.IsBoss || z.IsGiant || !z.IsAlive) continue;
                float d = Vector3.Distance(z.Position, transform.position);
                if (d < bestDist) { bestDist = d; best = z; }
            }
            if (best != null)
            {
                best.AddSpeedModifier("fazan_buff", BuffSpeedMultiplier, BuffLifetime);
                best.AddHitShield(1, BuffLifetime);
                StartCoroutine(KillBuffedAfter(best, BuffLifetime));
            }
            _attacking = false;
        }

        IEnumerator KillBuffedAfter(IZombieUnit z, float delay)
        {
            // Перегрузка сердца: усиленный зомби падает замертво сам.
            yield return new WaitForSeconds(delay);
            if (z != null && z.IsAlive) z.Kill(gameObject);
        }
    }

    /// <summary>Лужа арены Фазана: фиксированная зона линии; под напряжением бьёт всех стоящих раз в 1 с.</summary>
    [DisallowMultipleComponent]
    public class ElectrifiedPuddle : MonoBehaviour
    {
        public int Lane;
        IBossWorld _world;
        GameObject _owner;
        float _until;
        float _nextTickAt;

        public bool IsLive => Time.time < _until;

        public void Initialize(IBossWorld world, GameObject owner)
        {
            _world = world; _owner = owner; _until = 0f;
        }

        public void Energize(float duration)
        {
            _until = Time.time + duration;
            _nextTickAt = Time.time + 1f;
        }

        void Update()
        {
            if (_world == null || !IsLive) return;
            if (Time.time < _nextTickAt) return;
            _nextTickAt = Time.time + 1f;
            float radius = 1.1f;
            if (_world.Player != null && _world.Player.IsAlive && _world.Player.CurrentLane == Lane)
                _world.Player.TakeHit(1, _owner);
            foreach (var z in _world.ZombiesInRadius(transform.position, radius))
                if (!z.IsBoss) z.TakeDamage(25f, DamageKind.Electric, _owner);
        }
    }
}
