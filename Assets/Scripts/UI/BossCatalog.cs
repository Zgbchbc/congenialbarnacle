using System;
using UnityEngine;

namespace LastFrontier.UI
{
    /// <summary>
    /// Каталог боссов для кнопок и панели 👹. Порядок = порядок сложности (ux-spec §3.1):
    /// 🎭 Танцор, 🔨 Молотобоец, 🌱 Сеятель, 🚒 Комбат, 🥩 Раздельщик, ⚡ Фазан, 💉 Главврач.
    /// Данные HP/арен — knowledge-base §5; здесь только то, что нужно интерфейсу.
    /// </summary>
    [CreateAssetMenu(menuName = "LastFrontier/Boss Catalog", fileName = "BossCatalog")]
    public class BossCatalog : ScriptableObject
    {
        [Serializable]
        public class BossEntry
        {
            public string Id;          // стабильный id для IBossSummoner
            public string DisplayName; // имя для панели 👹 (панель — не бой, текст допустим)
            public string IconGlyph;   // эмодзи-иконка кнопки; на устройстве может заменяться спрайтом Icon
            public Sprite Icon;        // необязательный спрайт вместо глифа
        }

        public BossEntry[] Bosses =
        {
            new BossEntry { Id = "dancer",    DisplayName = "Танцор",      IconGlyph = "🎭" },
            new BossEntry { Id = "hammer",    DisplayName = "Молотобоец",  IconGlyph = "🔨" },
            new BossEntry { Id = "sower",     DisplayName = "Сеятель",     IconGlyph = "🌱" },
            new BossEntry { Id = "fireman",   DisplayName = "Комбат",      IconGlyph = "🚒" },
            new BossEntry { Id = "butcher",   DisplayName = "Раздельщик",  IconGlyph = "🥩" },
            new BossEntry { Id = "electric",  DisplayName = "Фазан",       IconGlyph = "⚡" },
            new BossEntry { Id = "surgeon",   DisplayName = "Главврач",    IconGlyph = "💉" },
        };

        public BossEntry Find(string id)
        {
            foreach (var b in Bosses) if (b.Id == id) return b;
            return null;
        }
    }
}
