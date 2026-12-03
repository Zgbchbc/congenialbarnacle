using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Отряд: HP героя, помощники-клоны, бонусы урона/темпа.
    ///
    /// Клон-щит (knowledge-base §4): помощник поглощает удар зомби — гибнет
    /// вместо урона герою. Помощники используют оружие и темп героя, у каждого
    /// свой магазин и таймеры перезарядки (их Shooter-ы независимы).
    /// Бонусы (knowledge-base §7): +25% темпа за шаг, кап ×2; +25% урона, кап ×3;
    /// бонус темпа масштабирует и перезарядку в той же пропорции (balance-spec §0.1).
    /// </summary>
    public sealed class Squad : MonoBehaviour
    {
        [SerializeField] float _maxHp = CombatConfig.HeroMaxHpDefault;

        public float MaxHp => _maxHp;
        public float Hp { get; private set; }
        public bool HeroAlive => Hp > 0f;

        readonly List<Shooter> _helpers = new List<Shooter>(CombatConfig.MaxHelpers);
        public IReadOnlyList<Shooter> Helpers => _helpers;
        public int HelperCount => _helpers.Count;

        int _attackSpeedSteps, _damageSteps;
        public float AttackSpeedMultiplier => Mathf.Min(CombatConfig.AttackSpeedBonusCap, 1f + CombatConfig.BonusStep * _attackSpeedSteps);
        public float DamageMultiplier => Mathf.Min(CombatConfig.DamageBonusCap, 1f + CombatConfig.BonusStep * _damageSteps);

        void Awake() { Hp = _maxHp; }

        // --- Бонусы ворот/панели -------------------------------------------
        public void AddAttackSpeedBonus() { _attackSpeedSteps++; }
        public void AddDamageBonus() { _damageSteps++; }
        public void ResetBonuses() { _attackSpeedSteps = 0; _damageSteps = 0; }

        /// <summary>Лечение в пределах максимума (бонус +100 HP максимум НЕ растит).</summary>
        public void Heal(float amount) { Hp = Mathf.Min(_maxHp, Hp + amount); }

        /// <summary>
        /// Добавить помощника из префаба. Сверх капа 6 — конверсия в лечение
        /// +5 HP за очко (difficulty-spec). Возвращает созданного Shooter или null при конверсии.
        /// </summary>
        public Shooter AddHelper(Shooter helperPrefab, Transform spawnParent, Vector3 position)
        {
            if (_helpers.Count >= CombatConfig.MaxHelpers)
            {
                Heal(CombatConfig.HelperOverflowHeal);
                return null;
            }
            var h = Instantiate(helperPrefab, position, Quaternion.Euler(0f, 180f, 0f), spawnParent); // лицо −Z, к зомби
            _helpers.Add(h);
            return h;
        }

        /// <summary>
        /// Удар зомби у рубежа: сначала клон-щит. Гибнет ближайший к герою
        /// живой помощник; если помощников нет — урон герою.
        /// Вызывается из ZombieChaseController в момент strike.
        /// </summary>
        public void ResolveZombieStrike(IZombieTarget attacker, float damage)
        {
            if (!HeroAlive) return;

            Shooter victim = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < _helpers.Count; i++)
            {
                var h = _helpers[i];
                if (h == null || !h.IsAlive) continue;
                float d = (h.transform.position - attacker.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; victim = h; }
            }

            if (victim != null)
            {
                victim.KillAsShield();
                _helpers.Remove(victim);
                CombatEvents.RaiseHeroDamaged(damage, true);
                CombatEvents.RaiseHelperDied();
                return;
            }

            Hp -= damage;
            CombatEvents.RaiseHeroDamaged(damage, false);
            if (Hp <= 0f)
            {
                Hp = 0f;
                CombatEvents.RaiseHeroDied();
            }
        }
    }
}
