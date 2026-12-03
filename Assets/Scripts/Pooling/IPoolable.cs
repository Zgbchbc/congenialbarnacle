namespace LastFrontier.Pooling
{
    /// <summary>Объект, живущий в пуле: снаряды, частицы, зомби, обломки.</summary>
    public interface IPoolable
    {
        void OnTakenFromPool();
        void OnReturnedToPool();
    }
}
