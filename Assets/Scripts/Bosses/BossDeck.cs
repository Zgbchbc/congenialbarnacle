// Ротация боссов БТС: колода из всех 7 боссов без повторов.
// Колода тасуется (Fisher–Yates) и раздаётся до конца; новая колода не начинается
// с босса, которым закончилась предыдущая (нет повторов подряд даже на стыке).
// Ручной вызов кнопкой в очередь БТС НЕ вмешивается (спека креативного агента).
using System.Collections.Generic;

namespace LastFrontier.Bosses
{
    public class BossDeck
    {
        static readonly BossId[] All =
        {
            BossId.Dancer, BossId.Hammer, BossId.Sower,
            BossId.Kombat, BossId.Razdelshchik, BossId.Fazan, BossId.Glavvrach,
        };

        readonly List<BossId> _bag = new List<BossId>(All.Length);
        readonly System.Random _rng;
        BossId? _lastDrawn;

        /// <summary>Номер текущей колоды в забеге (1 — первая). Растёт при каждом полном проходе колоды.</summary>
        public int DeckCycle { get; private set; } = 1;

        /// <summary>
        /// Рост HP-множителей боссов по колодам (difficulty-spec §3.3):
        /// 1-я колода ×1.00, 2-я ×1.15, 3-я и далее ×1.30.
        /// </summary>
        public float HpGrowthFactor => DeckCycle <= 1 ? 1f : DeckCycle == 2 ? 1.15f : 1.30f;

        public BossDeck(int seed = 0)
        {
            _rng = seed != 0 ? new System.Random(seed) : new System.Random();
            Refill();
        }

        /// <summary>Следующий босс цикла БТС.</summary>
        public BossId DrawNext()
        {
            if (_bag.Count == 0) { Refill(); DeckCycle++; }
            BossId id = _bag[_bag.Count - 1];
            _bag.RemoveAt(_bag.Count - 1);
            _lastDrawn = id;
            return id;
        }

        public BossId? PeekNext() => _bag.Count > 0 ? _bag[_bag.Count - 1] : (BossId?)null;
        public int RemainingInDeck => _bag.Count;

        void Refill()
        {
            _bag.Clear();
            _bag.AddRange(All);
            // Fisher–Yates
            for (int i = _bag.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (_bag[i], _bag[j]) = (_bag[j], _bag[i]);
            }
            // Стык колод: первый к раздаче (конец списка) не должен повторять прошлого босса.
            if (_lastDrawn.HasValue && _bag[_bag.Count - 1] == _lastDrawn.Value)
            {
                int last = _bag.Count - 1;
                (_bag[last], _bag[0]) = (_bag[0], _bag[last]);
            }
        }

        /// <summary>Сброс на новый забег: свежая колода, история повторов очищена, счётчик колод — в 1.</summary>
        public void Reset()
        {
            _lastDrawn = null;
            DeckCycle = 1;
            Refill();
        }
    }
}
