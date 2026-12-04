using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Единый источник направления выстрела (v3, план баллистики §2.1).
    /// Выстрел = снимок (snapshot): WeaponController спрашивает направление
    /// РОВНО ОДИН раз в момент выстрела; дальше снаряд летит строго прямо
    /// по этому вектору — никакого самонаведения, переприцеливания и выбора
    /// целей пулей не существует.
    ///
    /// Реализации: HelperAimBrain (ИИ-прицел помощника). У героя источника
    /// нет — его направление задаёт разворот корпуса к точке прицела игрока
    /// (HeroAgent + Muzzle.forward).
    /// </summary>
    public interface IAimSource
    {
        /// <summary>
        /// Направление выстрела в мировых координатах от точки дула.
        /// false = в этом тике не стрелять (нет валидной цели и нет fallback).
        /// </summary>
        bool TryGetShotDirection(Vector3 muzzlePos, out Vector3 direction);
    }
}
