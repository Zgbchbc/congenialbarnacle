namespace LastFrontier.Entities
{
    /// <summary>
    /// Опциональный приёмник увечья (v3, вариант A плана геймплея §4.2):
    /// канонический контракт IZombieAgent.Activate НЕ меняется — RunDirector
    /// после фабрики, ДО Activate, делает
    /// `if (agent is IMutilationReceiver) receiver.SetMutilation(roll)`,
    /// а агент применяет эффекты увечья внутри своей Activate.
    /// Файл отдельный: Entities/Contracts.cs правит только интегратор.
    /// </summary>
    public interface IMutilationReceiver
    {
        void SetMutilation(LastFrontier.Core.Mutilation m);
    }
}
