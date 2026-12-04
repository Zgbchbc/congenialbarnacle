using LastFrontier.Weapons;

namespace LastFrontier.Gameplay
{
    /// <summary>Тип награды колонны ряда v3 (концепция §3, баланс колонн §2–§3).</summary>
    public enum RewardKind
    {
        Weapon,          // ствол из колоды WeaponDeck (силуэт = выдача)
        Helpers,         // +HelperCount помощников в отряд
        BuffHeal,        // +HealAmount HP герою
        BuffAttackSpeed, // +25% темпа (цикл усилений балансировщика)
        BuffDamage       // +25% урона (цикл усилений балансировщика)
    }

    /// <summary>
    /// Одно предложение очереди наград. HP колонны под это предложение считает
    /// RewardQueue.HpFor ПОСЛЕ тяги ствола (модификатор зависит от яруса ствола).
    /// </summary>
    public struct RewardOffer
    {
        public RewardKind Kind;
        public WeaponData Weapon;   // только для Kind == Weapon
        public int HelperCount;     // только для Kind == Helpers (1..4 по эталону балансировщика)
        public float HealAmount;    // только для Kind == BuffHeal (+100 HP — канон ворот/панели)

        public static RewardOffer ForWeapon(WeaponData weapon)
        {
            return new RewardOffer { Kind = RewardKind.Weapon, Weapon = weapon };
        }

        public static RewardOffer ForHelpers(int count)
        {
            return new RewardOffer { Kind = RewardKind.Helpers, HelperCount = count };
        }

        public static RewardOffer ForBuff(RewardKind buffKind, float healAmount)
        {
            return new RewardOffer { Kind = buffKind, HealAmount = healAmount };
        }
    }
}
