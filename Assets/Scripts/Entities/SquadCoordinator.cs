using System;
using System.Collections.Generic;
using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Pooling;
using LastFrontier.Weapons;

namespace LastFrontier.Entities
{
    /// <summary>
    /// Отряд игрока: герой + до 20 помощников (кап v3 — CombatConfig.MaxHelpers).
    /// Реализует IHeroParty для зомби
    /// (клон-щит: удар зомби сначала убивает ближайшего помощника),
    /// раздаёт бонусы ворот (темп ×+25% до ×2, урон ×+25% до ×3 — капы
    /// knowledge-base §7) и текущий ствол всем стрелкам.
    ///
    /// Помощники берутся из пула PoolManager по ключу HelperPoolKey
    /// (регистрирует EntitySpawner). Сверх капа «+помощник» конвертируется
    /// в лечение +5 HP за очко (difficulty-spec). При спавне каждому помощнику
    /// навешивается/инициализируется HelperAimBrain (v3 snapshot-прицел).
    /// </summary>
    public sealed class SquadCoordinator : MonoBehaviour, IHeroParty
    {
        public const string HelperPoolKey = "helper";
        public const int MaxHelpers = CombatConfig.MaxHelpers;

        [Header("Ссылки (ставит EntitySpawner)")]
        public HeroAgent Hero;
        public PoolManager Pools;

        private readonly List<HelperAgent> _helpers = new List<HelperAgent>(MaxHelpers);
        private WeaponData _currentWeapon;
        private int _attackSpeedSteps, _damageSteps;

        public int HelperCount { get { return _helpers.Count; } }
        public IReadOnlyList<HelperAgent> Helpers { get { return _helpers; } }

        public event Action HeroDied;

        // ---- IHeroParty ----
        public Transform HeroTransform { get { return Hero != null ? Hero.transform : null; } }
        public bool HeroAlive { get { return Hero != null && Hero.IsAlive; } }

        public void ResolveZombieStrike(IZombieTarget attacker, float damage)
        {
            if (!HeroAlive) return;

            HelperAgent victim = null;
            float bestSq = float.MaxValue;
            for (int i = 0; i < _helpers.Count; i++)
            {
                HelperAgent h = _helpers[i];
                if (h == null || !h.IsAlive) continue;
                float sq = (h.transform.position - attacker.Position).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; victim = h; }
            }

            if (victim != null)
            {
                victim.KillAsShield();
                CombatEvents.RaiseHeroDamaged(damage, true);
                CombatEvents.RaiseHelperDied();
                return;
            }

            Hero.ApplyDamage(damage);
            CombatEvents.RaiseHeroDamaged(damage, false);
        }

        // ---- Жизненный цикл ----
        public void BindHero(HeroAgent hero)
        {
            Hero = hero;
            if (Hero != null) Hero.Died += HandleHeroDied;
        }

        private void HandleHeroDied()
        {
            CombatEvents.RaiseHeroDied();
            Action h = HeroDied;
            if (h != null) h();
        }

        /// <summary>Старт забега: герой на центральной линии, помощники убраны, бонусы сброшены.</summary>
        public void ResetForRun()
        {
            ClearHelpers();
            _attackSpeedSteps = 0;
            _damageSteps = 0;
            if (Hero != null)
            {
                Hero.ResetForRun();
                _currentWeapon = Hero.Weapon.CurrentWeapon;
            }
            ApplyMultipliers();
            NotifyHelperCount();
        }

        public void ClearHelpers()
        {
            for (int i = 0; i < _helpers.Count; i++)
            {
                if (_helpers[i] != null && Pools != null)
                    Pools.Release(HelperPoolKey, _helpers[i].gameObject);
            }
            _helpers.Clear();
            NotifyHelperCount();
        }

        // ---- Помощники ----
        /// <summary>Добавить n помощников (бонус ворот/панели). Возвращает реально добавленных.</summary>
        public int AddHelpers(int n)
        {
            int added = 0;
            for (int i = 0; i < n; i++)
            {
                if (_helpers.Count >= MaxHelpers)
                {
                    if (Hero != null) Hero.Heal(CombatConfig.HelperOverflowHeal);
                    continue;
                }
                if (Pools == null) break;
                GameObject go = Pools.Get(HelperPoolKey);
                if (go == null) break; // пул исчерпан — без аллокаций
                HelperAgent h = go.GetComponent<HelperAgent>();
                if (h == null) { Pools.Release(HelperPoolKey, go); break; }
                h.Activate(_helpers.Count);
                // v3: ИИ-прицел помощника. Префаб может не нести компонент —
                // навешиваем на месте; персональная ошибка — из индекса слота.
                HelperAimBrain brain = h.GetComponent<HelperAimBrain>();
                if (brain == null) brain = h.gameObject.AddComponent<HelperAimBrain>();
                brain.Initialize(_helpers.Count);
                if (_currentWeapon != null) h.Weapon.Equip(_currentWeapon);
                h.Weapon.AttackSpeedMultiplier = AttackSpeedMultiplier;
                h.Weapon.DamageMultiplier = DamageMultiplier;
                _helpers.Add(h);
                added++;
            }
            NotifyHelperCount();
            return added;
        }

        // ---- Оружие и бонусы ----
        /// <summary>Выдать ствол всему отряду (колонна/панель 🎁 зовут игру, игра — сюда).</summary>
        public void EquipAll(WeaponData data)
        {
            if (data == null) return;
            _currentWeapon = data;
            if (Hero != null) Hero.Weapon.Equip(data);
            for (int i = 0; i < _helpers.Count; i++)
                if (_helpers[i] != null) _helpers[i].Weapon.Equip(data);
        }

        public float AttackSpeedMultiplier
        {
            get { return Mathf.Min(CombatConfig.AttackSpeedBonusCap, 1f + CombatConfig.BonusStep * _attackSpeedSteps); }
        }

        public float DamageMultiplier
        {
            get { return Mathf.Min(CombatConfig.DamageBonusCap, 1f + CombatConfig.BonusStep * _damageSteps); }
        }

        public void AddAttackSpeedBonus() { _attackSpeedSteps++; ApplyMultipliers(); }
        public void AddDamageBonus() { _damageSteps++; ApplyMultipliers(); }
        public void ResetBonuses() { _attackSpeedSteps = 0; _damageSteps = 0; ApplyMultipliers(); }

        private void ApplyMultipliers()
        {
            if (Hero != null)
            {
                Hero.Weapon.AttackSpeedMultiplier = AttackSpeedMultiplier;
                Hero.Weapon.DamageMultiplier = DamageMultiplier;
            }
            for (int i = 0; i < _helpers.Count; i++)
            {
                if (_helpers[i] == null) continue;
                _helpers[i].Weapon.AttackSpeedMultiplier = AttackSpeedMultiplier;
                _helpers[i].Weapon.DamageMultiplier = DamageMultiplier;
            }
        }

        private void NotifyHelperCount()
        {
            if (Core.GameManager.Instance != null)
                Core.GameManager.Instance.SetHelperCount(_helpers.Count);
        }

        // ---- Строй и возврат трупов в пул ----
        // Строй v3: веер 3 ряда 6+7+7 = 20 слотов, шаг x ~0.62, ряды
        // z +0.3/+0.85/+1.4 за героем. Ряды смещены по x друг относительно
        // друга на полшага (0.31), чтобы коридоры огня задних рядов не
        // пересекали позиции своих в передних рядах (план баллистики §2.7).
        // Ряд 3 из-за сдвига на полшага асимметричен (крайний слот x=+2.17) —
        // позиция всё равно клампится шириной поля в Update.
        private static readonly Vector2[] SlotOffsets =
        {
            // Ряд 1 (6): z +0.30
            new Vector2(-1.55f, 0.30f), new Vector2(-0.93f, 0.30f),
            new Vector2(-0.31f, 0.30f), new Vector2(0.31f, 0.30f),
            new Vector2(0.93f, 0.30f), new Vector2(1.55f, 0.30f),
            // Ряд 2 (7): z +0.85, сдвиг полшага против ряда 1
            new Vector2(-1.86f, 0.85f), new Vector2(-1.24f, 0.85f),
            new Vector2(-0.62f, 0.85f), new Vector2(0f, 0.85f),
            new Vector2(0.62f, 0.85f), new Vector2(1.24f, 0.85f),
            new Vector2(1.86f, 0.85f),
            // Ряд 3 (7): z +1.40, сдвиг полшага против ряда 2
            new Vector2(-1.55f, 1.40f), new Vector2(-0.93f, 1.40f),
            new Vector2(-0.31f, 1.40f), new Vector2(0.31f, 1.40f),
            new Vector2(0.93f, 1.40f), new Vector2(1.55f, 1.40f),
            new Vector2(2.17f, 1.40f),
        };

        private void Update()
        {
            if (Hero == null) return;
            Hero.CanShoot = Core.GameManager.Instance != null
                && Core.GameManager.Instance.State == Core.GameState.Playing;

            Vector3 heroPos = Hero.transform.position;
            for (int i = _helpers.Count - 1; i >= 0; i--)
            {
                HelperAgent h = _helpers[i];
                if (h == null) { _helpers.RemoveAt(i); continue; }
                if (!h.IsAlive)
                {
                    // Труп отлежал и выключился (HelperAgent.Update) — в пул.
                    if (!h.gameObject.activeSelf)
                    {
                        if (Pools != null) Pools.Release(HelperPoolKey, h.gameObject);
                        _helpers.RemoveAt(i);
                        NotifyHelperCount();
                    }
                    continue;
                }
                Vector2 off = SlotOffsets[Mathf.Clamp(h.Slot, 0, SlotOffsets.Length - 1)];
                Vector3 target = new Vector3(
                    Mathf.Clamp(heroPos.x + off.x, -CombatConfig.FieldHalfWidth, CombatConfig.FieldHalfWidth),
                    0f, heroPos.z + off.y);
                h.transform.position = Vector3.MoveTowards(
                    h.transform.position, target, 7f * Time.deltaTime);
            }
        }
    }
}
