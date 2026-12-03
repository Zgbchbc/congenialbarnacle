// Базовый класс босса: HP по шкале ×HP обычного зомби той же минуты, фазы (Ф2 < 50% HP),
// движение по линиям к рубежу, телеграфы, стан, регистрация слабых мест.
// Конкретные атаки — в наследниках; здесь только общий каркас боя.
//
// Числа баланса (difficulty-spec §3.3, аудит баланса §3.2):
//   HP = BaseZombieHp × SpecHpMultiplier × рост-колоды × (1 + 0.8 × число помощников)
//   Множители боссов — ИНДИВИДУАЛЬНЫЕ, коридор 15–22 (Танцор 18, Сеятель 16,
//   Фазан 15, Раздельщик 20, Главврач 18, Комбат 20, Молотобоец 22);
//   креативная шкала ×100–150 из new-bosses-spec в код НЕ переносится.
//   Рост по колодам БТС: 2-я колода ×1.15, 3-я и далее ×1.30 (BossDeck.HpGrowthFactor).
//   Скорость = BaseZombieSpeed × SpeedMultiplier (боссы медленнее толпы).
using System.Collections.Generic;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public abstract class BossBase : MonoBehaviour, IDamageable
    {
        [Header("Идентификация и баланс")]
        public BossId Id;
        [Tooltip("Запасной HP-множитель (×HP обычного зомби той же минуты), если класс босса не задал SpecHpMultiplier.")]
        public float HpMultiplier = 18f;

        /// <summary>
        /// Канонический HP-множитель босса по difficulty-spec §3.3. Каждый босс
        /// переопределяет своим числом коридора 15–22; 0 = взять поле HpMultiplier.
        /// </summary>
        protected virtual float SpecHpMultiplier => 0f;

        /// <summary>Действующий множитель HP: спековый класса, иначе поле.</summary>
        public float EffectiveHpMultiplier => SpecHpMultiplier > 0f ? SpecHpMultiplier : HpMultiplier;
        [Tooltip("Скорость в долях скорости обычного зомби (1.14 м/с).")]
        public float SpeedMultiplier = 0.6f;
        [Tooltip("Рост модели, м (для справки аниматору/масштаба).")]
        public float HeightMeters = 2.0f;

        [Header("Ссылки модели (имена по boss-models-spec)")]
        public Transform BodyRoot;        // пивот корпуса
        public Animator Animator;         // может быть null: позы тогда крутит код наследника

        public IBossWorld World { get; private set; }
        public float MaxHp { get; private set; }
        public float Hp { get; private set; }
        public bool IsAlive => _alive;
        public bool InPhase2 { get; private set; }
        public int Lane { get; protected set; }
        public bool IsStunned => _stunTimer > 0f;
        public Transform AimPoint => BodyRoot != null ? BodyRoot : transform;

        /// <summary>События для анимации/звука/эффектов: наследник и внешние системы.</summary>
        public event System.Action<BossBase> Died;
        public event System.Action<BossBase> Phase2Started;
        public event System.Action<BossBase, string> TelegraphStarted; // (босс, имя атаки)
        public event System.Action<BossBase, float> Damaged;

        protected readonly List<WeakPoint> WeakPoints = new List<WeakPoint>();
        bool _alive;
        float _stunTimer;
        float _speedScale = 1f;   // сети «Тенёт» и прочий контроль: боссам — только замедление
        float _speedScaleTimer;

        // ---------- Жизненный цикл ----------

        /// <summary>Материализация в конце подъёма арены. Вызывает BossManager.
        /// hpScale — рост множителя по колодам БТС (difficulty-spec §3.3).</summary>
        public virtual void Spawn(IBossWorld world, int startLane, float hpScale = 1f)
        {
            World = world;
            Lane = Mathf.Clamp(startLane, 0, world.LaneCount - 1);
            MaxHp = world.BaseZombieHp * EffectiveHpMultiplier * hpScale * (1f + 0.8f * world.HelperCount);
            Hp = MaxHp;
            InPhase2 = false;
            _stunTimer = 0f;
            _speedScale = 1f;
            _speedScaleTimer = 0f;
            _alive = true;

            Vector3 p = transform.position;
            p.x = world.LaneX(Lane);
            p.z = world.SpawnZ + 2f; // босс входит с дальнего края своей арены
            transform.position = p;
            transform.rotation = Quaternion.identity; // лицо +Z, к герою (конвенция базы знаний)

            WeakPoints.Clear();
            GetComponentsInChildren(true, WeakPoints);
            foreach (var wp in WeakPoints) wp.Initialize(world, this);

            gameObject.SetActive(true);
            OnSpawned();
        }

        /// <summary>Аварийное исчезновение без смерти (прерывание, рестарт забега).</summary>
        public virtual void Despawn()
        {
            _alive = false;
            StopAllCoroutines();
            gameObject.SetActive(false);
        }

        protected virtual void OnSpawned() { }
        protected virtual void OnPhase2() { }
        protected virtual void OnDied() { }

        // ---------- Урон и контроль ----------

        // --- Канонический IDamageable (Entities/Contracts.cs, интеграция A-1) ---
        public float CurrentHp => Hp;

        /// <summary>Мост канонического контракта к TakeDamage босса.</summary>
        public float ApplyDamage(float amount, DamageInfo info)
        {
            if (!_alive || amount <= 0f) return 0f;
            float before = Hp;
            TakeDamage(amount, info.Kind, info.Source);
            return Mathf.Max(0f, before - Hp);
        }

        public virtual void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            if (!_alive || amount <= 0f) return;
            Hp -= amount;
            Damaged?.Invoke(this, amount);
            if (Hp <= MaxHp * 0.5f && !InPhase2)
            {
                InPhase2 = true;
                Phase2Started?.Invoke(this);
                OnPhase2();
            }
            if (Hp <= 0f) Die(source);
        }

        protected virtual void Die(GameObject source)
        {
            if (!_alive) return;
            _alive = false;
            StopAllCoroutines();
            OnDied();
            Died?.Invoke(this);
            BossEvents.RaiseBossDefeated(this);
            gameObject.SetActive(false);
        }

        /// <summary>Стан: трансформаторы Фазана (3 с), сорванный баллон Комбата (2 с), туша Раздельщика (2.5 с).</summary>
        public void ApplyStun(float seconds)
        {
            if (!_alive) return;
            _stunTimer = Mathf.Max(_stunTimer, seconds);
            StopAllCoroutines(); // текущая атака прерывается; наследник возобновит цикл из Update-логики состояний
            OnStunned(seconds);
        }

        protected virtual void OnStunned(float seconds) { }

        /// <summary>Замедление без обездвиживания (сеть по боссам — только 50%).</summary>
        public void ApplySlow(float fraction, float duration)
        {
            _speedScale = Mathf.Min(_speedScale, Mathf.Clamp01(1f - fraction));
            _speedScaleTimer = Mathf.Max(_speedScaleTimer, duration);
        }

        // ---------- Движение ----------

        protected float CurrentSpeed =>
            World.BaseZombieSpeed * SpeedMultiplier * _speedScale * (IsStunned ? 0f : 1f);

        /// <summary>Идти к рубежу по своей линии. Возвращает true, когда босс у рубежа (z >= линии атаки).</summary>
        protected bool AdvanceToHeroLine(float stopDistance = 1.6f)
        {
            Vector3 p = transform.position;
            float targetZ = World.HeroLineZ - stopDistance;
            if (p.z >= targetZ) return true;
            p.z = Mathf.Min(targetZ, p.z + CurrentSpeed * Time.deltaTime);
            transform.position = p;
            return false;
        }

        /// <summary>Плавная смена линии (без магнитного снапа: боковая скорость ограничена).</summary>
        protected void MoveTowardLane(int lane, float lateralSpeed = 1.2f)
        {
            Lane = Mathf.Clamp(lane, 0, World.LaneCount - 1);
            Vector3 p = transform.position;
            float targetX = World.LaneX(Lane);
            p.x = Mathf.MoveTowards(p.x, targetX, lateralSpeed * _speedScale * Time.deltaTime);
            transform.position = p;
        }

        /// <summary>Объявить телеграф атаки (подсветка/звук вешает внешняя система по событию).</summary>
        protected void Telegraph(string attackName) => TelegraphStarted?.Invoke(this, attackName);

        protected virtual void Update()
        {
            if (!_alive || World == null) return;
            if (_stunTimer > 0f) { _stunTimer -= Time.deltaTime; return; }
            if (_speedScaleTimer > 0f)
            {
                _speedScaleTimer -= Time.deltaTime;
                if (_speedScaleTimer <= 0f) _speedScale = 1f;
            }
            TickBoss();
        }

        /// <summary>Логика боя наследника. Не вызывается в стане.</summary>
        protected abstract void TickBoss();
    }
}
