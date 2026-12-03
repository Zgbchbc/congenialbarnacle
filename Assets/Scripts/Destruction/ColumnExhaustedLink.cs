using UnityEngine;
using LastFrontier.Weapons;

namespace LastFrontier.Destruction
{
    /// <summary>
    /// Связка EXHAUSTED 21/21 (интегратор): событие WeaponCollection.OnExhausted
    /// раньше не имело НИ ОДНОГО подписчика — коллекция честно выставляла
    /// IsExhausted, но колонна оставалась стоять и регенерировала.
    ///
    /// Поведение компонента (вешается на сцену рядом с колонной, ссылки —
    /// в инспекторе):
    ///  • OnExhausted → Column.ExhaustedLock = true и корутина SinkExhausted():
    ///    целая колонна уходит под землю за ~0,6 с и НЕ возвращается
    ///    (RestoreColumn при взведённом замке — no-op, Collapse — no-op,
    ///    WeaponDeck при IsExhausted предложений не делает, AimController
    ///    отключает зону прицела «колонна»).
    ///  • Новый забег: WeaponCollection.ResetRun() снимает IsExhausted —
    ///    Link замечает это в Update, снимает замок; геймплей после этого
    ///    может звать RestoreColumn как обычно.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ColumnExhaustedLink : MonoBehaviour
    {
        [Tooltip("Коллекция забега (источник события OnExhausted).")]
        public WeaponCollection Collection;
        [Tooltip("Колонна-стенд, которая уходит при 21/21.")]
        public ColumnCollapse Column;

        private bool _subscribed;

        private void OnEnable()
        {
            if (Collection != null && !_subscribed)
            {
                Collection.OnExhausted += HandleExhausted;
                _subscribed = true;
            }
            // Сцена могла включиться уже после 21/21 (пересоздание объектов).
            if (Collection != null && Collection.IsExhausted)
                HandleExhausted();
        }

        private void OnDisable()
        {
            if (Collection != null && _subscribed)
            {
                Collection.OnExhausted -= HandleExhausted;
                _subscribed = false;
            }
        }

        private void HandleExhausted()
        {
            if (Column == null) return;
            Column.ExhaustedLock = true;
            if (isActiveAndEnabled)
                StartCoroutine(Column.SinkExhausted());
        }

        private void Update()
        {
            // Новый забег: коллекция сброшена — снять замок, чтобы геймплей
            // мог восстановить колонну через RestoreColumn.
            if (Column != null && Column.ExhaustedLock
                && Collection != null && !Collection.IsExhausted)
            {
                Column.ExhaustedLock = false;
            }
        }
    }
}
