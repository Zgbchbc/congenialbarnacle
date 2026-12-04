using System;
using System.Collections.Generic;
using LastFrontier.Gameplay;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.UI
{
    /// <summary>
    /// Единый источник силуэтов оружия (v3-ui-tech §3.4): WeaponId → Sprite.
    /// Потребители: CheatPanel (миграция с сериализованного массива), WeaponController
    /// (WeaponViewState.Icon), ColumnRewardSign (знак награды колонны).
    /// Ассет .asset создаётся в редакторе (Create ▸ Last Frontier ▸ Weapon Icon Set) —
    /// код потребителей обязан жить при null-ассете (фолбэки на местах).
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponIconSet", menuName = "Last Frontier/Weapon Icon Set", order = 2)]
    public sealed class WeaponIconSet : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public WeaponId Id;
            public Sprite Icon;
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();

        [Header("Бонусы колонн (RewardKind): знак берёт иконку отсюда, " +
                "фолбэк — процедурные спрайты ColumnRewardSign в тех же метафорах")]
        [SerializeField] private Sprite helperIcon;      // Helpers — человечек
        [SerializeField] private Sprite healIcon;        // BuffHeal — сердце
        [SerializeField] private Sprite attackSpeedIcon; // BuffAttackSpeed — молния
        [SerializeField] private Sprite damageIcon;      // BuffDamage — звёздный всполох

        private Dictionary<WeaponId, Sprite> _cache;

        /// <summary>Силуэт ствола или null, если в наборе его нет (потребитель ставит свой фолбэк).</summary>
        public Sprite Get(WeaponId id)
        {
            if (id == WeaponId.None) return null;
            if (_cache == null)
            {
                _cache = new Dictionary<WeaponId, Sprite>();
                if (entries != null)
                    foreach (var e in entries)
                        if (e.Id != WeaponId.None && e.Icon != null)
                            _cache[e.Id] = e.Icon;
            }
            Sprite s;
            return _cache.TryGetValue(id, out s) ? s : null;
        }

        /// <summary>Иконка бонуса колонны или null (потребитель ставит процедурный фолбэк).</summary>
        public Sprite GetBonus(RewardKind kind)
        {
            switch (kind)
            {
                case RewardKind.Helpers: return helperIcon;
                case RewardKind.BuffHeal: return healIcon;
                case RewardKind.BuffAttackSpeed: return attackSpeedIcon;
                case RewardKind.BuffDamage: return damageIcon;
                default: return null;
            }
        }

        private void OnValidate()
        {
            _cache = null; // набор мог поменяться в редакторе — перестроить кэш лениво
        }
    }
}
