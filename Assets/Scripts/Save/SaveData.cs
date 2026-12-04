using System;
using UnityEngine;

namespace LastFrontier.Save
{
    /// <summary>
    /// Данные сохранения. Только мета и настройки: внутризабеговые вещи
    /// (коллекция стволов забега, усиления) живут в рантайме и в сейв не пишутся.
    /// Сериализация — JsonUtility, без внешних зависимостей.
    /// </summary>
    [Serializable]
    public sealed class SaveData
    {
        public int Version = 1;

        [Header("Мета-прогресс")]
        public float BestRunSeconds;
        public int TotalRuns;
        public int TotalKills;
        public int TotalBossKills;
        public int BestCollectionCount; // v3 §6: лучший результат коллекции за забег (0–21), аддитивно — Version не поднимаем

        [Header("Настройки")]
        public bool Muted;
        public float MusicVolume = 0.8f;
        public float SfxVolume = 1f;

        [Header("Аудио (unity-sound.md §6.1)")]
        public bool AudioMuted;
        public float AudioVolMaster = 0.9f;
        public float AudioVolSfx = 0.9f;
        public float AudioVolCreature = 0.85f;
        public float AudioVolUi = 0.7f;
        public float AudioVolAmb = 0.5f;
        public int AudioQuality; // 0 = Auto (P0/P1 — 44100, остальные 22050), 1 = High (всё 44100)

        public static SaveData CreateDefault()
        {
            return new SaveData();
        }
    }
}
