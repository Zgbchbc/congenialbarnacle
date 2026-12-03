// 🥩 МЯСНИК — «Раздельщик». HP ×120, рост 1.85, скорость 0.7×.
// Слабость: weak_carcass_1..4 — подвешенные туши монорельса арены: расстрелянная туша
// падает на линию босса (большой урон + стан 2.5 с), если босс под монорельсом.
// Атаки: обрезь-приманка (телеграф 0.7 с; зомби сбиваются к мясу на 3 с, потом +20%
// скорости на 5 с); веер тесаков по трём линиям (телеграф 0.6 с; фаза 2 — 5 тесаков);
// крюк у рубежа (телеграф 0.8 с; тянет героя на линию босса + 1 хит);
// фаза 2: сброс туши-блокера на линию (телеграф 1.0 с; HP ×8, блокирует снаряды, гниёт 20 с).
using System.Collections;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public class RazdelshchikBoss : BossBase
    {
        /// <summary>HP-множитель по difficulty-spec §3.3: Раздельщик ×20 (аудит баланса §3.2).</summary>
        protected override float SpecHpMultiplier => 20f;

        [Header("Раздельщик")]
        public float BaitCooldownPhase1 = 12f;
        public float BaitCooldownPhase2 = 9f;
        public float BaitTelegraphSeconds = 0.7f;
        public float BaitGatherSeconds = 3f;
        public float BaitSpeedBuff = 1.2f;
        public float BaitBuffSeconds = 5f;
        public float BaitRadius = 4.5f;
        public float CleaverTelegraphSeconds = 0.6f;
        public float CleaverCooldown = 7f;
        public float HookTelegraphSeconds = 0.8f;
        public float CarcassTelegraphSeconds = 1.0f;
        public float CarcassBlockerHpMultiplier = 8f;   // ×HP обычного зомби
        public float CarcassRotSeconds = 20f;
        public float FallenCarcassDamage = 150f;        // урон боссу от упавшей туши арены
        public float FallenCarcassStun = 2.5f;
        [Tooltip("weak_carcass_1..4 монорельса арены.")]
        public WeakPoint[] ArenaCarcasses;
        [Tooltip("Префаб туши-блокера (фаза 2).")]
        public GameObject CarcassBlockerPrefab;
        [Tooltip("Визуал летящего тесака.")]
        public GameObject CleaverPrefab;

        public event System.Action<Vector3> BaitLanded; // круг телеграфа/точка мяса — внешний слой

        float _baitTimer;
        float _cleaverTimer;
        bool _attacking;

        protected override void OnSpawned()
        {
            _baitTimer = 4f;
            _cleaverTimer = 6f;
            _attacking = false;
            if (ArenaCarcasses != null)
                foreach (var c in ArenaCarcasses)
                    if (c != null) c.Destroyed += OnArenaCarcassShot;
        }

        void OnArenaCarcassShot(WeakPoint carcass)
        {
            // Туша падает на линию босса: если босс под монорельсом (на любой линии поля) —
            // большой урон и стан. Проверка дистанции — по позиции туши и босса.
            if (!IsAlive) return;
            float dx = Mathf.Abs(carcass.transform.position.x - transform.position.x);
            float dz = Mathf.Abs(carcass.transform.position.z - transform.position.z);
            if (dx <= 1.4f && dz <= 2.2f)
            {
                TakeDamage(FallenCarcassDamage, DamageKind.Crushing, carcass.gameObject);
                ApplyStun(FallenCarcassStun);
            }
        }

        protected override void TickBoss()
        {
            bool atLine = AdvanceToHeroLine(1.7f);
            if (_attacking) return;

            if (atLine && Random.value < 0.5f)
            {
                StartCoroutine(HookRoutine());
                return;
            }

            _baitTimer -= Time.deltaTime;
            if (_baitTimer <= 0f)
            {
                StartCoroutine(BaitRoutine());
                _baitTimer = InPhase2 ? BaitCooldownPhase2 : BaitCooldownPhase1;
                return;
            }

            _cleaverTimer -= Time.deltaTime;
            if (_cleaverTimer <= 0f)
            {
                StartCoroutine(InPhase2 ? CleaverFanRoutine(5) : CleaverFanRoutine(3));
                _cleaverTimer = CleaverCooldown;
                return;
            }

            if (InPhase2 && Random.value < 0.25f)
                StartCoroutine(CarcassDropRoutine());
        }

        IEnumerator BaitRoutine()
        {
            _attacking = true;
            Telegraph("MeatBait");
            int lane = Random.Range(0, World.LaneCount);
            Vector3 point = new Vector3(World.LaneX(lane), 0f,
                Mathf.Lerp(transform.position.z, World.HeroLineZ, 0.45f));
            BaitLanded?.Invoke(point); // круг-подсветка точки падения — телеграф
            yield return new WaitForSeconds(BaitTelegraphSeconds);
            if (!IsAlive) yield break;

            foreach (var z in World.ZombiesInRadius(point, BaitRadius))
                if (!z.IsBoss && !z.IsGiant) z.GatherTo(point, BaitGatherSeconds);
            StartCoroutine(BaitBuffAfter(point));
            _attacking = false;
        }

        IEnumerator BaitBuffAfter(Vector3 point)
        {
            // «Наелись»: после драки за мясо толпа ускоряется — честная цена окна игрока.
            yield return new WaitForSeconds(BaitGatherSeconds);
            foreach (var z in World.ZombiesInRadius(point, BaitRadius))
                if (!z.IsBoss && !z.IsGiant)
                    z.AddSpeedModifier("butcher_bait", BaitSpeedBuff, BaitBuffSeconds);
        }

        IEnumerator CleaverFanRoutine(int count)
        {
            _attacking = true;
            Telegraph("CleaverFan");
            yield return new WaitForSeconds(CleaverTelegraphSeconds);
            if (!IsAlive) yield break;

            // Тесаки по линиям слева направо; в фазе 2 крайние линии получают второй с задержкой.
            for (int lane = 0; lane < World.LaneCount; lane++)
            {
                ThrowCleaver(lane);
                if (count >= 5 && lane != 1)
                    StartCoroutine(DelayedCleaver(lane, 0.2f));
            }
            _attacking = false;
        }

        IEnumerator DelayedCleaver(int lane, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (IsAlive) ThrowCleaver(lane);
        }

        void ThrowCleaver(int lane)
        {
            if (CleaverPrefab != null)
            {
                var go = Instantiate(CleaverPrefab, transform.position + Vector3.up * 1.2f, Quaternion.identity);
                var proj = go.GetComponent<CleaverProjectile>();
                if (proj != null) proj.Launch(World, lane, gameObject);
            }
            else if (World.Player != null && World.Player.CurrentLane == lane)
            {
                World.Player.TakeHit(1, gameObject);
            }
        }

        IEnumerator HookRoutine()
        {
            _attacking = true;
            Telegraph("HookPull");
            yield return new WaitForSeconds(HookTelegraphSeconds);
            if (!IsAlive) yield break;
            if (World.Player != null && World.Player.IsAlive && World.Player.CurrentLane == Lane)
            {
                World.Player.TakeHit(1, gameObject);
                World.Player.ForceMoveToLane(Lane); // единственная атака, двигающая героя
            }
            _attacking = false;
        }

        IEnumerator CarcassDropRoutine()
        {
            _attacking = true;
            Telegraph("CarcassDrop");
            int lane = World.Player != null ? World.Player.CurrentLane : Lane;
            yield return new WaitForSeconds(CarcassTelegraphSeconds);
            if (!IsAlive) yield break;
            if (CarcassBlockerPrefab != null)
            {
                var go = Instantiate(CarcassBlockerPrefab,
                    new Vector3(World.LaneX(lane), 0f, World.HeroLineZ - 2.2f), Quaternion.identity);
                var blocker = go.GetComponent<CarcassBlocker>();
                if (blocker != null)
                    blocker.Initialize(World.BaseZombieHp * CarcassBlockerHpMultiplier, CarcassRotSeconds);
            }
            _attacking = false;
        }
    }

    /// <summary>Летящий тесак Раздельщика: низкий и медленный для снаряда, его видно.</summary>
    [DisallowMultipleComponent]
    public class CleaverProjectile : MonoBehaviour
    {
        public float Speed = 9f;
        IBossWorld _world;
        int _lane;
        GameObject _owner;
        bool _done;

        public void Launch(IBossWorld world, int lane, GameObject owner)
        {
            _world = world; _lane = lane; _owner = owner;
        }

        void Update()
        {
            if (_done || _world == null) return;
            Vector3 p = transform.position;
            p.z += Speed * Time.deltaTime;
            transform.position = p;
            transform.Rotate(Vector3.right, 540f * Time.deltaTime, Space.World);
            if (p.z >= _world.HeroLineZ)
            {
                _done = true;
                if (_world.Player != null && _world.Player.IsAlive && _world.Player.CurrentLane == _lane)
                    _world.Player.TakeHit(1, _owner);
                Destroy(gameObject);
            }
        }
    }

    /// <summary>Упавшая туша-блокер: перекрывает линию для снарядов игрока, имеет HP, гниёт по таймеру.</summary>
    [DisallowMultipleComponent]
    public class CarcassBlocker : MonoBehaviour, IDamageable
    {
        float _hp;
        float _maxHp;
        float _rotAt;
        bool _alive;
        public bool IsAlive => _alive;
        public Transform AimPoint => transform;

        // --- Канонический IDamageable (Entities/Contracts.cs, интеграция A-1) ---
        public float CurrentHp => _hp;
        public float MaxHp => _maxHp;

        /// <summary>Мост канонического контракта к TakeDamage туши.</summary>
        public float ApplyDamage(float amount, DamageInfo info)
        {
            if (!_alive || amount <= 0f) return 0f;
            float before = _hp;
            TakeDamage(amount, info.Kind, info.Source);
            return Mathf.Max(0f, before - _hp);
        }

        public void Initialize(float hp, float rotSeconds)
        {
            _hp = hp;
            _maxHp = hp;
            _rotAt = Time.time + rotSeconds;
            _alive = true;
        }

        public void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            if (!_alive) return;
            _hp -= amount;
            if (_hp <= 0f) { _alive = false; Destroy(gameObject); }
        }

        void Update()
        {
            if (_alive && Time.time >= _rotAt) { _alive = false; Destroy(gameObject); }
        }
    }
}
