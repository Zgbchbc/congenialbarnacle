namespace LastFrontier.Core
{
    /// <summary>Состояния игры верхнего уровня.</summary>
    public enum GameState
    {
        Boot,
        MainMenu,
        Playing,
        Paused,
        RunOver
    }

    /// <summary>
    /// Фаза цикла БТС (50 с волна + 50 с окно босса) — КАНОНИЧЕСКИЙ enum
    /// (аудит A-1: копия из UI удалена). Числовые значения Wave=0 и
    /// BossWindow=1 сохранены; BossWarning и BossActive добавлены в конец
    /// для UI (последние 5 с перед боссом / босс на поле). Фазы вычисляет и
    /// публикует ЕДИНЫЙ владелец цикла — Bosses.BossManager (публикация в
    /// GameUiEvents.BtsChanged); удалённый Core.BtsCycle был вторым циклом.
    /// </summary>
    public enum BtsPhase
    {
        Wave,
        BossWindow,
        BossWarning,
        BossActive
    }

    /// <summary>
    /// Типы зомби. Числовые множители HP/скорости — в данных типов:
    /// RunDirector (HP/скорость спавна) и Combat.ZombieStats (ZDEF).
    /// </summary>
    public enum ZombieKind
    {
        Normal,
        Fatty,
        Crawler,
        Jumper,
        Sleeper,
        Thrower,
        Honker,
        Giant // мини-элит, не босс: HP x30, один бросок машины
    }

    /// <summary>Боссы ротации БТС (все 7 равноправны, без повторов подряд).</summary>
    public enum BossKind
    {
        Dancer,
        Hammer,
        Sower,
        Combat,
        Butcher,
        Electrician,
        Surgeon
    }
}
