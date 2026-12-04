using System;
using LastFrontier.Weapons;

namespace LastFrontier.Gameplay
{
    /// <summary>
    /// Очередь наград ряда колонн v3. ЕДИНЫЙ источник чисел — спека
    /// балансировщика колонн (v3-column-balance.md):
    ///  • HP = min(1000, База(n) × Модификатор), n — порядковый номер колонны;
    ///    База: 90 при n=1, ×1.12 за шаг до n=15, дальше ×1.07 (§1.1);
    ///  • модификаторы (§1.2): усиление ×0.70, люди+1 ×0.85, оружие A ×1.00,
    ///    люди+2 ×1.10, оружие B ×1.30, люди+3/+4 ×1.25, оружие C ×1.70;
    ///  • ритм: эталон первых 30 колонн (§2), дальше повторяющийся блок из 8 (§3.5);
    ///  • усиления — цикл +25% темп → +25% урон → +100 HP, капы темпа/урона
    ///    по 4 выдачи, у лечения капа нет (§3.6);
    ///  • резиновая лента: колонна ломалась &gt;25 с фокуса → следующая АКТИВНАЯ
    ///    колонна −20% HP (скидка потребляется при активации слота 0, а не при
    ///    заполнении дальнего слота), одна скидка, не стакается (§3.7).
    ///
    /// Оружие тянется из WeaponDeck.DrawOffer: pity 20/21 и EXHAUSTED живут
    /// внутри колоды/коллекции; при null (21/21) оружейные слоты заменяются
    /// людьми, а при полном отряде — усилениями (§3.3–3.4 спеки).
    /// Размер отряда очередь НЕ знает напрямую: провайдер Func&lt;int&gt;
    /// (шов к SquadCoordinator без жёсткой ссылки).
    /// </summary>
    public sealed class RewardQueue
    {
        /// <summary>Лечение усиления +100 HP (канон ворот/панели, баланс колонн §3.6).</summary>
        public const float HealAmountValue = 100f;
        /// <summary>Кап прочности колонны (баланс колонн §1.1).</summary>
        public const float HpCap = 1000f;
        /// <summary>Порог резиновой ленты, с фокуса по колонне (§3.7).</summary>
        public const float RubberBandFocusSeconds = 25f;
        /// <summary>Скидка резиновой ленты (§3.7).</summary>
        public const float RubberBandFactor = 0.8f;

        private enum SlotKind { Weapon, Helpers, Buff }

        private struct SlotDef
        {
            public SlotKind Kind;
            public int Helpers; // для SlotKind.Helpers
            public SlotDef(SlotKind kind, int helpers) { Kind = kind; Helpers = helpers; }
        }

        // Эталон первых 30 колонн (баланс колонн §2): тип слота и размер группы.
        // Ярус оружия в эталоне — результат тяги колоды, а не предписание:
        // HP считается по фактическому ярусу вытянутого ствола (§3.1 спеки).
        private static readonly SlotDef[] ReferencePattern =
        {
            new SlotDef(SlotKind.Weapon, 0),  // 1
            new SlotDef(SlotKind.Helpers, 1), // 2
            new SlotDef(SlotKind.Weapon, 0),  // 3
            new SlotDef(SlotKind.Weapon, 0),  // 4
            new SlotDef(SlotKind.Buff, 0),    // 5
            new SlotDef(SlotKind.Weapon, 0),  // 6
            new SlotDef(SlotKind.Helpers, 1), // 7
            new SlotDef(SlotKind.Weapon, 0),  // 8
            new SlotDef(SlotKind.Weapon, 0),  // 9
            new SlotDef(SlotKind.Helpers, 3), // 10
            new SlotDef(SlotKind.Weapon, 0),  // 11
            new SlotDef(SlotKind.Weapon, 0),  // 12
            new SlotDef(SlotKind.Buff, 0),    // 13
            new SlotDef(SlotKind.Weapon, 0),  // 14
            new SlotDef(SlotKind.Helpers, 2), // 15
            new SlotDef(SlotKind.Weapon, 0),  // 16
            new SlotDef(SlotKind.Weapon, 0),  // 17
            new SlotDef(SlotKind.Weapon, 0),  // 18
            new SlotDef(SlotKind.Helpers, 3), // 19
            new SlotDef(SlotKind.Weapon, 0),  // 20
            new SlotDef(SlotKind.Weapon, 0),  // 21
            new SlotDef(SlotKind.Weapon, 0),  // 22
            new SlotDef(SlotKind.Helpers, 3), // 23
            new SlotDef(SlotKind.Buff, 0),    // 24
            new SlotDef(SlotKind.Weapon, 0),  // 25
            new SlotDef(SlotKind.Helpers, 4), // 26
            new SlotDef(SlotKind.Weapon, 0),  // 27
            new SlotDef(SlotKind.Weapon, 0),  // 28
            new SlotDef(SlotKind.Helpers, 3), // 29
            new SlotDef(SlotKind.Weapon, 0),  // 30
        };

        // Блок после эталона (§3.5): Оружие, Люди+2, Оружие, Усиление,
        // Оружие, Люди+3, Усиление, Оружие.
        private static readonly SlotDef[] LateBlock =
        {
            new SlotDef(SlotKind.Weapon, 0),
            new SlotDef(SlotKind.Helpers, 2),
            new SlotDef(SlotKind.Weapon, 0),
            new SlotDef(SlotKind.Buff, 0),
            new SlotDef(SlotKind.Weapon, 0),
            new SlotDef(SlotKind.Helpers, 3),
            new SlotDef(SlotKind.Buff, 0),
            new SlotDef(SlotKind.Weapon, 0),
        };

        private readonly WeaponDeck _deck;
        private readonly Func<WeaponId> _currentWeaponProvider;
        private readonly Func<int> _squadSizeProvider;
        private readonly int _squadCap;

        private int _buffCursor;       // позиция в цикле усилений
        private int _attackSpeedIssued;
        private int _damageIssued;
        private bool _rubberBandArmed; // следующая колонна −20% HP (одна скидка)

        /// <summary>Сколько предложений уже выдано (вход роста HP: n = IssuedCount).</summary>
        public int IssuedCount { get; private set; }

        /// <param name="deck">Колода ротации оружия (pity/EXHAUSTED — внутри).</param>
        /// <param name="currentWeaponProvider">Текущий ствол героя для DrawOffer.</param>
        /// <param name="squadSizeProvider">Текущий размер отряда (помощников); null = отряд не полон никогда.</param>
        /// <param name="squadCap">Кап отряда (концепция v3 — 20).</param>
        public RewardQueue(WeaponDeck deck, Func<WeaponId> currentWeaponProvider,
                           Func<int> squadSizeProvider, int squadCap = 20)
        {
            _deck = deck;
            _currentWeaponProvider = currentWeaponProvider;
            _squadSizeProvider = squadSizeProvider;
            _squadCap = squadCap;
        }

        private bool SquadFull
        {
            get { return _squadSizeProvider != null && _squadSizeProvider() >= _squadCap; }
        }

        /// <summary>Следующая награда очереди. НИКОГДА не блокируется:
        /// при EXHAUSTED колоды выдаёт только людей/усиления.</summary>
        public RewardOffer Next()
        {
            int n = IssuedCount + 1; // порядковый номер этой колонны
            SlotDef slot = n <= ReferencePattern.Length
                ? ReferencePattern[n - 1]
                : LateBlock[(n - ReferencePattern.Length - 1) % LateBlock.Length];

            RewardOffer offer;
            switch (slot.Kind)
            {
                case SlotKind.Helpers:
                    offer = SquadFull ? NextBuff() : RewardOffer.ForHelpers(slot.Helpers);
                    break;
                case SlotKind.Buff:
                    offer = NextBuff();
                    break;
                default: // Weapon
                    WeaponData weapon = _deck != null
                        ? _deck.DrawOffer(_currentWeaponProvider != null
                            ? _currentWeaponProvider() : WeaponId.None)
                        : null;
                    if (weapon != null)
                        offer = RewardOffer.ForWeapon(weapon);
                    else // EXHAUSTED 21/21: оружейный слот заменяется (§3.3 спеки)
                        offer = SquadFull ? NextBuff() : RewardOffer.ForHelpers(2);
                    break;
            }

            IssuedCount++;
            return offer;
        }

        /// <summary>Усиление по циклу темп → урон → +100 HP (§3.6); тип на капе
        /// (+100% = 4 выдачи темпа/урона) пропускается, лечение капа не имеет.</summary>
        private RewardOffer NextBuff()
        {
            for (int step = 0; step < 3; step++)
            {
                int idx = (_buffCursor + step) % 3;
                if (idx == 0 && _attackSpeedIssued >= 4) continue;
                if (idx == 1 && _damageIssued >= 4) continue;
                _buffCursor = idx + 1;
                if (idx == 0) { _attackSpeedIssued++; return RewardOffer.ForBuff(RewardKind.BuffAttackSpeed, 0f); }
                if (idx == 1) { _damageIssued++; return RewardOffer.ForBuff(RewardKind.BuffDamage, 0f); }
                return RewardOffer.ForBuff(RewardKind.BuffHeal, HealAmountValue);
            }
            // Оба множителя на капе — остаётся только лечение.
            _buffCursor = 0;
            return RewardOffer.ForBuff(RewardKind.BuffHeal, HealAmountValue);
        }

        /// <summary>
        /// Прочность колонны под предложение. issuedIndex — 0-based порядковый
        /// индекс колонны (n = issuedIndex + 1), тот же, что был у Next().
        /// Считается ПОСЛЕ тяги ствола: модификатор оружия — по WeaponData.Tier.
        /// </summary>
        public float HpFor(RewardOffer offer, int issuedIndex)
        {
            // Резиновая лента здесь НЕ применяется: скидка потребляется при
            // АКТИВАЦИИ слота 0 (RewardColumnRow.ApplyRubberBandToActive).
            // Раньше флаг съедался здесь — а HpFor вызывается при заполнении
            // ДАЛЬНЕГО слота ряда, и помощь игроку «всплывала» только через
            // 6 колонн, когда контекст фокуса уже мёртв (аудит v3 §3.1).
            float hp = BaseFor(issuedIndex + 1) * ModifierFor(offer);
            return UnityEngine.Mathf.Min(HpCap, hp);
        }

        /// <summary>Вооружена ли скидка резиновой ленты для следующей активной колонны.</summary>
        public bool RubberBandArmed
        {
            get { return _rubberBandArmed; }
        }

        /// <summary>
        /// Потребить скидку резиновой ленты (§3.7): ряд вызывает в момент, когда
        /// колонна СТАНОВИТСЯ активной (слот 0), а не при заполнении дальнего
        /// слота. Одна скидка, не стакается: повторный вызов без нового
        /// NotifyColumnDestroyed вернёт false. Фактор — RubberBandFactor.
        /// </summary>
        public bool TryConsumeRubberBand()
        {
            if (!_rubberBandArmed) return false;
            _rubberBandArmed = false;
            return true;
        }

        /// <summary>База(n): 90 × 1.12^(n−1) до n=15, дальше ×1.07 за шаг (§1.1).</summary>
        public static float BaseFor(int n)
        {
            if (n <= 1) return 90f;
            double b = 90.0;
            int fastSteps = System.Math.Min(n - 1, 14); // шаги 1→15 по ×1.12
            b *= System.Math.Pow(1.12, fastSteps);
            int slowSteps = (n - 1) - fastSteps;
            if (slowSteps > 0) b *= System.Math.Pow(1.07, slowSteps);
            return (float)b;
        }

        /// <summary>Модификатор по типу награды (§1.2).</summary>
        public static float ModifierFor(RewardOffer offer)
        {
            switch (offer.Kind)
            {
                case RewardKind.Weapon:
                    if (offer.Weapon == null) return 1.00f;
                    switch (offer.Weapon.Tier)
                    {
                        case WeaponTier.B: return 1.30f;
                        case WeaponTier.C: return 1.70f;
                        default: return 1.00f; // A
                    }
                case RewardKind.Helpers:
                    if (offer.HelperCount <= 1) return 0.85f;
                    if (offer.HelperCount == 2) return 1.10f;
                    return 1.25f; // +3 и +4 — одна оптовая цена
                default: // все усиления
                    return 0.70f;
            }
        }

        /// <summary>
        /// Шов резиновой ленты (§3.7): ряд сообщает время фокуса по разрушенной
        /// колонне; &gt;25 с — следующая АКТИВНАЯ колонна получает −20% HP
        /// (скидку потребляет ряд при активации слота 0 — TryConsumeRubberBand).
        /// </summary>
        public void NotifyColumnDestroyed(float focusSeconds)
        {
            if (focusSeconds > RubberBandFocusSeconds)
                _rubberBandArmed = true;
        }
    }
}
