using UnityEngine;
using LastFrontier.Combat;

namespace LastFrontier.Entities
{
    /// <summary>
    /// Отряд игрока глазами зомби: куда идти в погоне и кому наносить удар.
    /// Реализация — SquadCoordinator (герой + помощники, клон-щит).
    /// Зомби НЕ бьют героя напрямую: удар всегда разрешает отряд —
    /// сначала гибнет ближайший помощник (knowledge-base §4).
    /// </summary>
    public interface IHeroParty
    {
        Transform HeroTransform { get; }
        bool HeroAlive { get; }

        /// <summary>Удар зомби в момент strike: клон-щит или HP героя.</summary>
        void ResolveZombieStrike(IZombieTarget attacker, float damage);
    }
}
