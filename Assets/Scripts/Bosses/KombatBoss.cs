// 🚒 ПОЖАРНЫЙ — «Комбат». HP ×150, рост 1.95, скорость 0.55×.
// Слабость: weak_balloon — баллон за спиной (×1.5 урона; ~15 попаданий срывают баллон:
// стан 2 с и потеря дымовой завесы до конца боя).
// Атаки: рубка топором у рубежа (телеграф 0.8 с); канистра по линии (телеграф 0.7 с,
// канистру можно расстрелять — вспыхивает по соседним клеткам и бьёт зомби); струя из
// рукава веером по трём линиям (0.9 с на линию, телеграф мокрым пятном 0.7 с);
// фаза 2: дымовая завеса 4 с (смена линии вслепую, в дыме не атакует) + канистры чаще.
using System.Collections;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public class KombatBoss : BossBase
    {
        /// <summary>HP-множитель по difficulty-spec §3.3: Комбат ×20 (аудит баланса §3.2).</summary>
        protected override float SpecHpMultiplier => 20f;

        [Header("Комбат")]
        public float AxeTelegraphSeconds = 0.8f;
        public float CanisterTelegraphSeconds = 0.7f;
        public float CanisterCooldownPhase1 = 14f;
        public float CanisterCooldownPhase2 = 9f;
        public float HoseTelegraphSeconds = 0.7f;
        public float HosePerLaneSeconds = 0.9f;
        public float SmokeVeilSeconds = 4f;
        [Tooltip("Префаб катящейся канистры (ставит CanisterProjectile).")]
        public GameObject CanisterPrefab;
        [Tooltip("weak_balloon на спине босса.")]
        public WeakPoint Balloon;

        public event System.Action<int> HoseLaneTelegraph; // мокрое пятно на линии
        public event System.Action<int> HoseLaneActive;    // струя сейчас на линии

        float _canisterTimer;
        float _hoseTimer;
        bool _attacking;
        bool _balloonLost;
        bool _veilUsedThisPhase;

        protected override void OnSpawned()
        {
            _canisterTimer = 5f;
            _hoseTimer = 8f;
            _attacking = false;
            _balloonLost = false;
            _veilUsedThisPhase = false;
            if (Balloon != null) Balloon.Destroyed += OnBalloonDestroyed;
        }

        protected override void OnPhase2() => _veilUsedThisPhase = false;

        void OnBalloonDestroyed(WeakPoint wp)
        {
            // Баллон сорван: стан 2 с, завесы больше не будет.
            _balloonLost = true;
            ApplyStun(2f);
        }

        protected override void TickBoss()
        {
            bool atLine = AdvanceToHeroLine(1.7f);
            if (_attacking) return;

            if (atLine)
            {
                StartCoroutine(AxeRoutine());
                return;
            }

            _canisterTimer -= Time.deltaTime;
            if (_canisterTimer <= 0f)
            {
                StartCoroutine(CanisterRoutine());
                _canisterTimer = InPhase2 ? CanisterCooldownPhase2 : CanisterCooldownPhase1;
                return;
            }

            if (InPhase2)
            {
                _hoseTimer -= Time.deltaTime;
                if (_hoseTimer <= 0f)
                {
                    // Иногда вместо струи — дымовая завеса (передышка игрока, не атака).
                    if (!_balloonLost && !_veilUsedThisPhase && Random.value < 0.4f)
                    {
                        StartCoroutine(SmokeVeilRoutine());
                        _veilUsedThisPhase = true;
                    }
                    else StartCoroutine(HoseRoutine());
                    _hoseTimer = 11f;
                }
            }
        }

        IEnumerator AxeRoutine()
        {
            _attacking = true;
            Telegraph("AxeChop");
            yield return new WaitForSeconds(AxeTelegraphSeconds);
            if (!IsAlive) yield break;
            if (World.Player != null && World.Player.IsAlive && World.Player.CurrentLane == Lane)
                World.Player.TakeHit(2, gameObject); // рубка = 2 хита обычного зомби
            yield return new WaitForSeconds(0.6f); // возврат; в это окно баллон открыт разворотом
            _attacking = false;
        }

        IEnumerator CanisterRoutine()
        {
            _attacking = true;
            Telegraph("CanisterKick");
            int lane = World.Player != null ? World.Player.CurrentLane : Lane;
            yield return new WaitForSeconds(CanisterTelegraphSeconds);
            if (!IsAlive) yield break;
            if (CanisterPrefab != null)
            {
                var go = Instantiate(CanisterPrefab,
                    new Vector3(World.LaneX(lane), 0.35f, transform.position.z + 0.8f), Quaternion.identity);
                var proj = go.GetComponent<CanisterProjectile>();
                if (proj != null) proj.Launch(World, lane, gameObject);
            }
            _attacking = false;
        }

        IEnumerator HoseRoutine()
        {
            _attacking = true;
            Telegraph("HoseFan");
            bool leftToRight = Random.value < 0.5f;
            int first = leftToRight ? 0 : World.LaneCount - 1;
            int dir = leftToRight ? 1 : -1;

            HoseLaneTelegraph?.Invoke(first);
            yield return new WaitForSeconds(HoseTelegraphSeconds);
            for (int i = 0; i < World.LaneCount; i++)
            {
                if (!IsAlive) yield break;
                int lane = first + dir * i;
                HoseLaneActive?.Invoke(lane);
                if (World.Player != null && World.Player.IsAlive && World.Player.CurrentLane == lane)
                {
                    World.Player.TakeHit(1, gameObject);
                    World.Player.ApplySprayBlind(0.8f); // брызги сбивают прицел
                }
                if (i + 1 < World.LaneCount) HoseLaneTelegraph?.Invoke(first + dir * (i + 1));
                yield return new WaitForSeconds(HosePerLaneSeconds);
            }
            _attacking = false;
        }

        IEnumerator SmokeVeilRoutine()
        {
            _attacking = true;
            Telegraph("SmokeVeil");
            // Босс скрыт дымом: визуал вешает внешний слой по телеграфу; здесь — только логика.
            yield return new WaitForSeconds(0.5f);
            if (!IsAlive) yield break;
            int newLane = Random.Range(0, World.LaneCount);
            Lane = newLane;
            Vector3 p = transform.position;
            p.x = World.LaneX(newLane); // смена линии «вслепую» — внутри дыма, без телеграфа линии
            transform.position = p;
            yield return new WaitForSeconds(SmokeVeilSeconds - 0.5f);
            _attacking = false;
        }
    }

    /// <summary>
    /// Катящаяся канистра Комбата: игровой объект с HP. Расстрелянная вспыхивает и бьёт
    /// зомби по соседним клеткам; докатившаяся до рубежа — вспышка по своей линии.
    /// </summary>
    [DisallowMultipleComponent]
    public class CanisterProjectile : MonoBehaviour, IDamageable
    {
        public float Hp = 35f;               // ~3–4 попадания стартовых стволов
        public float RollSpeed = 3.2f;
        public float ExplosionRadius = 1.8f;
        public float ZombieExplosionDamage = 60f;

        IBossWorld _world;
        int _lane;
        GameObject _owner;
        bool _alive = true;

        public bool IsAlive => _alive;
        public Transform AimPoint => transform;

        // --- Канонический IDamageable (Entities/Contracts.cs, интеграция A-1) ---
        public float CurrentHp => Hp;
        public float MaxHp => _maxHp;
        float _maxHp;

        /// <summary>Мост канонического контракта к TakeDamage канистры.</summary>
        public float ApplyDamage(float amount, DamageInfo info)
        {
            if (!_alive || amount <= 0f) return 0f;
            float before = Hp;
            TakeDamage(amount, info.Kind, info.Source);
            return Mathf.Max(0f, before - Hp);
        }

        public void Launch(IBossWorld world, int lane, GameObject owner)
        {
            _world = world; _lane = lane; _owner = owner; _alive = true;
            _maxHp = Hp;
            BossEvents.RaiseCanisterLaunched(transform.position); // звук катящейся канистры — AudioDirector
        }

        public void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            if (!_alive) return;
            Hp -= amount;
            if (Hp <= 0f) Explode(byPlayer: true);
        }

        void Update()
        {
            if (!_alive || _world == null) return;
            Vector3 p = transform.position;
            p.z += RollSpeed * Time.deltaTime;
            transform.position = p;
            transform.Rotate(Vector3.right, RollSpeed * 57.3f * Time.deltaTime, Space.World);
            if (p.z >= _world.HeroLineZ - 0.4f) Explode(byPlayer: false);
        }

        void Explode(bool byPlayer)
        {
            if (!_alive) return;
            _alive = false;
            BossEvents.RaiseCanisterExploded(transform.position); // звук boom_canister — AudioDirector
            // Вспышка бьёт зомби вокруг — канистра косвенно помогает игроку (спека).
            foreach (var z in _world.ZombiesInRadius(transform.position, ExplosionRadius))
                if (!z.IsBoss) z.TakeDamage(ZombieExplosionDamage, DamageKind.Fire, gameObject);
            // Герой страдает, только если канистра доехала до рубежа на его линии.
            if (!byPlayer && _world.Player != null && _world.Player.IsAlive &&
                _world.Player.CurrentLane == _lane)
                _world.Player.TakeHit(1, _owner);
            Destroy(gameObject);
        }
    }
}
