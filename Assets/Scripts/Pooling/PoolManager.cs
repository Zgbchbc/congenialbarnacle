using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Pooling
{
    /// <summary>
    /// Реестр именованных пулов сцены. Один на сцену боя; GameManager
    /// регистрирует пулы при старте забега, потребители берут по ключу.
    /// </summary>
    public sealed class PoolManager : MonoBehaviour
    {
        private readonly Dictionary<string, ObjectPool> _pools =
            new Dictionary<string, ObjectPool>();

        public void Register(string key, GameObject prefab, int prewarm, int cap)
        {
            if (_pools.ContainsKey(key))
            {
                Debug.LogWarning("[PoolManager] пул уже зарегистрирован: " + key);
                return;
            }
            _pools.Add(key, new ObjectPool(prefab, transform, prewarm, cap));
        }

        public GameObject Get(string key)
        {
            ObjectPool pool;
            if (!_pools.TryGetValue(key, out pool))
            {
                Debug.LogWarning("[PoolManager] нет пула: " + key);
                return null;
            }
            return pool.Get();
        }

        public void Release(string key, GameObject go)
        {
            ObjectPool pool;
            if (_pools.TryGetValue(key, out pool)) pool.Release(go);
            else if (go != null) go.SetActive(false);
        }

        public bool Has(string key)
        {
            return _pools.ContainsKey(key);
        }
    }
}
