// Слабое место босса или интерактив арены (weak_balloon, weak_ampoule_bag,
// weak_transformer_L/R, weak_carcass_1..4). Отдельный игровой объект с собственным HP
// (в ×HP обычного зомби той же минуты), урон по нему может идти с множителем в тело босса.
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    [DisallowMultipleComponent]
    public class WeakPoint : MonoBehaviour, IDamageable
    {
        [Tooltip("Имя по спеке моделей: weak_balloon / weak_ampoule_bag / weak_transformer_L / weak_carcass_1 ...")]
        public string WeakPointName;

        [Tooltip("Собственное HP в ×HP обычного зомби (трансформатор ×10, туша ×8, сумка ×6). 0 = бессмертное, работает только как множитель урона.")]
        public float OwnHpMultiplier = 0f;

        [Tooltip("Множитель урона, уходящего в босса при попадании сюда (баллон Комбата ×1.5).")]
        public float DamageToBossMultiplier = 1f;

        [Tooltip("Считать попадания вместо HP (баллон срывается после ~15 попаданий). 0 = выключено.")]
        public int HitsToDestroy = 0;

        public BossBase OwnerBoss { get; set; }
        public bool IsAlive => !_destroyed;
        public Transform AimPoint => transform;

        /// <summary>Вызывается при разрушении. Подписчик — босс-владелец (стан, потеря механики и т.д.).</summary>
        public event System.Action<WeakPoint> Destroyed;

        float _ownHp;
        float _ownMaxHp;
        int _hitsTaken;
        bool _destroyed;
        bool _initialized;

        public void Initialize(IBossWorld world, BossBase owner)
        {
            OwnerBoss = owner;
            _ownHp = OwnHpMultiplier > 0f ? OwnHpMultiplier * world.BaseZombieHp : float.PositiveInfinity;
            _ownMaxHp = _ownHp;
            _hitsTaken = 0;
            _destroyed = false;
            _initialized = true;
            gameObject.SetActive(true);
        }

        // --- Канонический IDamageable (Entities/Contracts.cs, интеграция A-1) ---
        public float CurrentHp => _ownHp;
        public float MaxHp => _ownMaxHp;

        /// <summary>Мост канонического контракта к TakeDamage слабого места.</summary>
        public float ApplyDamage(float amount, DamageInfo info)
        {
            if (_destroyed || !_initialized || amount <= 0f) return 0f;
            TakeDamage(amount, info.Kind, info.Source);
            return amount;
        }

        public void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            if (_destroyed || !_initialized) return;

            // Урон в босса идёт с множителем слабого места.
            if (OwnerBoss != null && OwnerBoss.IsAlive && DamageToBossMultiplier > 0f)
                OwnerBoss.TakeDamage(amount * DamageToBossMultiplier, DamageKind.BossWeakPoint, source);

            if (HitsToDestroy > 0)
            {
                _hitsTaken++;
                if (_hitsTaken >= HitsToDestroy) DestroySelf();
                return;
            }

            if (OwnHpMultiplier > 0f)
            {
                _ownHp -= amount;
                if (_ownHp <= 0f) DestroySelf();
            }
        }

        void DestroySelf()
        {
            if (_destroyed) return;
            _destroyed = true;
            BossEvents.RaiseWeakPointDestroyed(this);
            Destroyed?.Invoke(this);
            gameObject.SetActive(false);
        }

        /// <summary>Сброс к новому бою (босс вызван повторно).</summary>
        public void ResetPoint(IBossWorld world, BossBase owner) => Initialize(world, owner);
    }
}
