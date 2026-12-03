using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Статус-эффекты на одном зомби: горение, яд, крио-стаки/заморозка,
    /// замедления (цепь «Искры», сеть, облако), обездвиживание сетью.
    /// Компонент вешает модуль Enemies на свой префаб; боевая система только
    /// пишет сюда эффекты и читает суммарный множитель скорости.
    ///
    /// Числа — knowledge-base §2: горение 6 урона/с × 3 с; яд 6/с × 3 с
    /// (ПЛОСКИЙ — игнорирует прибавку HP толстяков); «Мороз» −8% × 5 стаков
    /// = −40%, 5-е попадание — заморозка 0.7 с, стаки сгорают за 2 с без
    /// попаданий; «Искра» — замедление 30% на 1.5 с; сеть — 1.8 с
    /// (Толстяк 0.9 с), боссы от сети — только замедление 50%.
    /// </summary>
    public sealed class StatusEffects : MonoBehaviour
    {
        public IZombieTarget Owner { get; set; }

        float _burnT, _poisonT;
        float _chainSlowT, _netSlowT;
        float _immobilizeT, _freezeT;
        int _cryoStacks;
        float _cryoDecayT;

        public bool IsFrozen => _freezeT > 0f;
        public bool IsImmobilized => _immobilizeT > 0f;
        public int CryoStacks => _cryoStacks;

        /// <summary>Суммарный множитель скорости передвижения (1 = норма). Заморозка/обездвиживание дают 0 через IsStopped.</summary>
        public float SpeedMultiplier
        {
            get
            {
                float m = 1f;
                m *= 1f - 0.08f * _cryoStacks;         // крио-стаки: до −40%
                if (_chainSlowT > 0f) m *= 0.7f;        // «Искра»: −30%
                if (_netSlowT > 0f) m *= 0.5f;          // сеть по боссу/Гиганту: −50%
                return Mathf.Clamp01(m);
            }
        }

        /// <summary>Полная остановка: заморозка или сеть (не по боссу).</summary>
        public bool IsStopped => IsFrozen || IsImmobilized;

        public void ApplyBurn() { _burnT = 3f; }
        public void ApplyPoison() { _poisonT = 3f; }
        public void ApplyChainSlow() { _chainSlowT = 1.5f; }

        /// <summary>Попадание «Мороза»: стак замедления; 5-й стак — заморозка 0.7 с и сброс стаков.</summary>
        public void ApplyCryoHit()
        {
            _cryoDecayT = 2f;
            _cryoStacks++;
            if (_cryoStacks >= 5)
            {
                _cryoStacks = 0;
                _freezeT = 0.7f;
            }
        }

        /// <summary>Сеть «Тенёт»: обычных — обездвиживание, Толстяка — вдвое короче, боссов/Гиганта — только замедление 50% на то же время.</summary>
        public void ApplyNet(bool bossLike, bool fatty)
        {
            if (bossLike) { _netSlowT = 1.8f; return; }
            _immobilizeT = fatty ? 0.9f : 1.8f;
        }

        void Update()
        {
            if (Owner == null || !Owner.IsAlive) return;
            float dt = Time.deltaTime;

            if (_burnT > 0f)
            {
                _burnT -= dt;
                Owner.ApplyDamage(6f * dt, DamageKind.Fire);
            }
            if (_poisonT > 0f)
            {
                _poisonT -= dt;
                // Яд плоский: 6/с напрямую, без множителей HP типа (knowledge-base §2, ствол 17).
                Owner.ApplyDamage(6f * dt, DamageKind.Poison);
            }

            if (_chainSlowT > 0f) _chainSlowT -= dt;
            if (_netSlowT > 0f) _netSlowT -= dt;
            if (_immobilizeT > 0f) _immobilizeT -= dt;
            if (_freezeT > 0f) _freezeT -= dt;

            if (_cryoStacks > 0)
            {
                _cryoDecayT -= dt;
                if (_cryoDecayT <= 0f) _cryoStacks = 0;
            }
        }

        /// <summary>Сброс при возврате зомби в пул спавнера.</summary>
        public void ResetAll()
        {
            _burnT = _poisonT = _chainSlowT = _netSlowT = _immobilizeT = _freezeT = 0f;
            _cryoStacks = 0; _cryoDecayT = 0f;
        }
    }
}
