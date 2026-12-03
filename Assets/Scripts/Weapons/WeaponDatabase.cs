using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Каталог всех стволов игры. Заполняется редактором из WeaponStatsTable
    /// (меню Last Frontier ▸ Build Weapon Assets). Используется ротацией
    /// (WeaponDeck), коллекцией (WeaponCollection) и панелью выдачи 🎁:
    /// список стволов панели строится отсюда, новые стволы попадают в неё
    /// автоматически (new-weapons-2-spec §1).
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponDatabase", menuName = "Last Frontier/Weapon Database", order = 0)]
    public sealed class WeaponDatabase : ScriptableObject
    {
        public List<WeaponData> Weapons = new List<WeaponData>();

        public int Count => Weapons.Count;

        public WeaponData GetById(WeaponId id)
        {
            for (int i = 0; i < Weapons.Count; i++)
                if (Weapons[i] != null && Weapons[i].Id == id)
                    return Weapons[i];
            return null;
        }

        public void GetByTier(WeaponTier tier, List<WeaponData> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < Weapons.Count; i++)
                if (Weapons[i] != null && Weapons[i].Tier == tier)
                    buffer.Add(Weapons[i]);
        }

        /// <summary>Ствол, которого не хватает до полной коллекции (для pity-правила).</summary>
        public WeaponData GetMissing(ICollection<WeaponId> collected)
        {
            for (int i = 0; i < Weapons.Count; i++)
                if (Weapons[i] != null && !collected.Contains(Weapons[i].Id))
                    return Weapons[i];
            return null;
        }
    }
}
