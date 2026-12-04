namespace LastFrontier.Core
{
    /// <summary>
    /// Вариант увечья особи зомби (v3, концепция §4.2). Одна особь — максимум
    /// одно увечье: ролл взаимоисключающий (сочетаемость Wright не подтвердил,
    /// Q3 — взаимоисключаемость остаётся консервативным дефолтом).
    /// </summary>
    public enum Mutilation
    {
        None,
        OneArm,   // без одной руки: HP ×0.5, урон ×0.7 (правила ZombieAgent/ZDEF)
        TwoArms,  // без обеих рук: HP ×0.5, урон ×0.4 (у Ползуна понижается до OneArm в агенте)
        OneLeg    // без одной ноги: медленнее (ZombieStats.LeglessSpeedMultiplier),
                  // по ходу пути падает и превращается в Ползуна (ZombieAgent)
    }

    /// <summary>
    /// Роллер увечий на внешнем seeded Random (RunDirector._rng): спавн должен
    /// быть воспроизводим в тестах, поэтому UnityEngine.Random здесь не используется.
    /// Таблица (концепция §4.2): r&lt;0.20 — OneArm, r&lt;0.30 — TwoArms,
    /// r&lt;0.45 — OneLeg, иначе None.
    /// OneLeg НЕ выдаётся Ползуну (уже ползёт) и Гиганту (элита; бросок машины
    /// требует обеих ног — предположение плана, Q3): при исключении переброса
    /// НЕТ, возвращается None — иначе шансы остальных типов поплывут.
    /// </summary>
    public static class MutilationRoller
    {
        public static Mutilation Roll(System.Random rng, ZombieKind kind)
        {
            if (rng == null) return Mutilation.None;
            double r = rng.NextDouble();
            Mutilation m;
            if (r < 0.20) m = Mutilation.OneArm;
            else if (r < 0.30) m = Mutilation.TwoArms;
            else if (r < 0.45) m = Mutilation.OneLeg;
            else m = Mutilation.None;

            if (m == Mutilation.OneLeg && (kind == ZombieKind.Crawler || kind == ZombieKind.Giant))
                return Mutilation.None;
            return m;
        }
    }
}
