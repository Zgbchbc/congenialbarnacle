using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Ротация оружия на колонне: колоды по ярусам A/B/C с весами 65/27/8,
    /// Fisher–Yates без возврата внутри колоды (база знаний §2,
    /// new-weapons-2-spec §1). Состав колод: A = 9, B = 7, C = 5.
    ///
    /// Правила предложения:
    /// • текущий ствол игрока получить нельзя;
    /// • повторов подряд нет (прошлое предложение исключается);
    /// • когда колода яруса пуста — она перетасовывается заново
    ///   (с теми же исключениями);
    /// • PITY: при коллекции 20/21 предложение — всегда недостающий ствол,
    ///   колоды и веса игнорируются (balance-spec §4.3);
    /// • при 21/21 (EXHAUSTED) предложений нет: колонны не существует.
    /// </summary>
    public sealed class WeaponDeck
    {
        public const float WeightA = 0.65f;
        public const float WeightB = 0.27f;
        public const float WeightC = 0.08f;

        private readonly WeaponDatabase _database;
        private readonly WeaponCollection _collection;
        private readonly Dictionary<WeaponTier, List<WeaponData>> _decks =
            new Dictionary<WeaponTier, List<WeaponData>>();
        private readonly List<WeaponData> _tierBuffer = new List<WeaponData>();

        public WeaponId LastOffered { get; private set; } = WeaponId.None;

        public WeaponDeck(WeaponDatabase database, WeaponCollection collection)
        {
            _database = database;
            _collection = collection;
            foreach (WeaponTier tier in new[] { WeaponTier.A, WeaponTier.B, WeaponTier.C })
            {
                _decks[tier] = new List<WeaponData>();
                Reshuffle(tier);
            }
        }

        /// <summary>
        /// Следующее предложение колонны для игрока с текущим стволом current.
        /// null — ротация исчерпана (коллекция 21/21), колонна не появляется.
        /// </summary>
        public WeaponData DrawOffer(WeaponId current)
        {
            if (_collection != null && _collection.IsExhausted)
                return null;

            // Pity при 20/21 важнее случайности колод (balance-spec §4.3).
            WeaponData missing = _collection != null ? _collection.MissingWeapon : null;
            if (missing != null)
            {
                LastOffered = missing.Id;
                return missing;
            }

            for (int attempt = 0; attempt < 3; attempt++)
            {
                WeaponTier tier = PickTier();
                WeaponData offer = DrawFromTier(tier, current);
                if (offer != null)
                {
                    LastOffered = offer.Id;
                    return offer;
                }
            }

            // Запасной путь: любой ствол, кроме текущего и прошлого предложения.
            for (int i = 0; i < _database.Count; i++)
            {
                WeaponData candidate = _database.Weapons[i];
                if (candidate != null && candidate.Id != current && candidate.Id != LastOffered)
                {
                    LastOffered = candidate.Id;
                    return candidate;
                }
            }
            return null;
        }

        private WeaponTier PickTier()
        {
            float roll = Random.value;
            if (roll < WeightA) return WeaponTier.A;
            if (roll < WeightA + WeightB) return WeaponTier.B;
            return WeaponTier.C;
        }

        private WeaponData DrawFromTier(WeaponTier tier, WeaponId current)
        {
            List<WeaponData> deck = _decks[tier];
            while (true)
            {
                if (deck.Count == 0)
                    Reshuffle(tier);
                if (deck.Count == 0)
                    return null;

                int top = deck.Count - 1;
                WeaponData candidate = deck[top];
                deck.RemoveAt(top);

                if (candidate.Id == current || candidate.Id == LastOffered)
                {
                    // Нельзя выдать текущий и нельзя повтор подряд: отложить
                    // карту на дно перетасованной колоды, если есть альтернатива.
                    if (deck.Count == 0 && TierHasAlternative(tier, current))
                    {
                        Reshuffle(tier);
                        continue;
                    }
                    if (deck.Count == 0)
                    {
                        // Альтернатив в ярусе нет — вернуть кандидата обратно
                        // и дать вызывающему попробовать другой ярус.
                        deck.Add(candidate);
                        return null;
                    }
                    deck.Insert(0, candidate);
                    continue;
                }
                return candidate;
            }
        }

        private bool TierHasAlternative(WeaponTier tier, WeaponId current)
        {
            _database.GetByTier(tier, _tierBuffer);
            for (int i = 0; i < _tierBuffer.Count; i++)
                if (_tierBuffer[i].Id != current && _tierBuffer[i].Id != LastOffered)
                    return true;
            return false;
        }

        private void Reshuffle(WeaponTier tier)
        {
            List<WeaponData> deck = _decks[tier];
            deck.Clear();
            _database.GetByTier(tier, deck);
            // Fisher–Yates без возврата.
            for (int i = deck.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }
        }
    }
}
