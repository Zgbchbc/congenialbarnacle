using System;
using System.Collections.Generic;
using LastFrontier.UI;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Коллекция стволов текущего забега и ПРАВИЛО КОНЦА РОТАЦИИ
    /// (balance-spec-agent.md §4 + new-weapons-2-spec §1, требование игрока:
    /// «получил последнее оружие — колонна больше не появляется, атаковать
    /// её нельзя»).
    ///
    /// Логика:
    /// • TOTAL_WEAPONS = 21 — константа, а не зашитая по коду цифра 17.
    /// • Стартовый ржавый пистолет = 1/21 в момент старта забега (ResetRun).
    /// • Засчёт — по ФАКТИЧЕСКОМУ получению: с колонны — когда оружие
    ///   долетело до героя; из панели 🎁 — в момент выдачи. Игра вызывает
    ///   RegisterCollected в эти моменты.
    /// • Pity при 20/21: колонна обязана предложить недостающий ствол
    ///   (см. WeaponDeck — он спрашивает MissingWeapon).
    /// • При 21/21 — EXHAUSTED до конца забега: событие OnExhausted —
    ///   колонна уходит (~0,6 с) и не регенерирует, прицел «колонна»
    ///   отключается, прицел переносится в центр. Панель 🎁 продолжает
    ///   переключать стволы и колонну НЕ воскрешает.
    /// • Новый забег: ResetRun() — коллекция заново, колонна возвращается.
    /// </summary>
    public sealed class WeaponCollection : MonoBehaviour
    {
        public const int TotalWeapons = 21;

        [Tooltip("Каталог стволов для pity-запроса недостающего")]
        public WeaponDatabase Database;

        private readonly HashSet<WeaponId> _collected = new HashSet<WeaponId>();

        public int Count => _collected.Count;
        public bool IsExhausted { get; private set; }
        public IReadOnlyCollection<WeaponId> Collected => _collected;

        /// <summary>Ствол получен впервые в этом забеге.</summary>
        public event Action<WeaponId, int> OnWeaponCollected;
        /// <summary>Коллекция полна (21/21): колонна должна уйти и не вернуться.</summary>
        public event Action OnExhausted;

        private void Awake() => ResetRun();

        /// <summary>Старт нового забега: коллекция = один стартовый пистолет.</summary>
        public void ResetRun()
        {
            _collected.Clear();
            IsExhausted = false;
            _collected.Add(WeaponId.RustyPistol);
        }

        public bool Has(WeaponId id) => _collected.Contains(id);

        /// <summary>
        /// Зарегистрировать фактическое получение ствола героем.
        /// Возвращает true, если ствол новый для коллекции.
        /// </summary>
        public bool RegisterCollected(WeaponId id)
        {
            if (id == WeaponId.None || _collected.Contains(id))
                return false;

            _collected.Add(id);
            OnWeaponCollected?.Invoke(id, _collected.Count);
            GameUiEvents.PublishCollection(_collected.Count, TotalWeapons); // счётчик HUD x/21 (v3-ui-tech §5)

            if (_collected.Count >= TotalWeapons && !IsExhausted)
            {
                IsExhausted = true;
                OnExhausted?.Invoke();
                GameUiEvents.PublishCollection(TotalWeapons, TotalWeapons); // 21/21 EXHAUSTED в HUD
            }
            return true;
        }

        /// <summary>Остался ровно один недостающий ствол (зона pity 20/21).</summary>
        public bool IsPityZone => _collected.Count == TotalWeapons - 1;

        /// <summary>Недостающий ствол для pity-предложения колонны (null — pity не активен).</summary>
        public WeaponData MissingWeapon =>
            IsPityZone && Database != null ? Database.GetMissing(_collected) : null;
    }
}
