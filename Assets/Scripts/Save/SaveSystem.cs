using System.IO;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Save
{
    /// <summary>
    /// Сохранение в Application.persistentDataPath (Android: внутреннее
    /// хранилище приложения). Один файл JSON, запись атомарно через .tmp.
    /// </summary>
    public static class SaveSystem
    {
        private const string FileName = "lastfrontier_save.json";

        private static string FilePath
        {
            get { return Path.Combine(Application.persistentDataPath, FileName); }
        }

        public static SaveData Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    string json = File.ReadAllText(FilePath);
                    SaveData data = JsonUtility.FromJson<SaveData>(json);
                    if (data != null) return data;
                }
            }
            catch (IOException e)
            {
                Debug.LogWarning("[SaveSystem] чтение сейва не удалось: " + e.Message);
            }
            return SaveData.CreateDefault();
        }

        public static void Store(SaveData data)
        {
            if (data == null) return;
            // v3 §6: BestCollectionCount обновляется в единой точке записи меты —
            // Store зовут конец забега (GameManager.EndRun) и учёт боссов, поэтому
            // максимум коллекции забега фиксируется без новых вызовов по коду.
            var collection = Object.FindObjectOfType<WeaponCollection>();
            if (collection != null && collection.Count > data.BestCollectionCount)
                data.BestCollectionCount = collection.Count;
            try
            {
                string json = JsonUtility.ToJson(data, true);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (IOException e)
            {
                Debug.LogWarning("[SaveSystem] запись сейва не удалась: " + e.Message);
            }
        }

        public static void Delete()
        {
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch (IOException e)
            {
                Debug.LogWarning("[SaveSystem] удаление сейва не удалось: " + e.Message);
            }
        }
    }
}
