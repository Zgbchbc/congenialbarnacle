using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Pooling
{
    /// <summary>
    /// Generic-пул GameObject по префабу. Железное правило проекта:
    /// ноль аллокаций в кадре — всё боевое берётся отсюда, преаллокация на старте.
    /// Cap ограничивает рост: при исчерпании Get() вернёт null, вызывающий
    /// обязан это пережить (снаряд просто не вылетает), а не Instantiate.
    /// </summary>
    public sealed class ObjectPool
    {
        private readonly GameObject _prefab;
        private readonly Transform _root;
        private readonly int _cap;
        private readonly Stack<GameObject> _free = new Stack<GameObject>();
        private int _created;

        public int Cap { get { return _cap; } }
        public int Created { get { return _created; } }
        public int FreeCount { get { return _free.Count; } }

        public ObjectPool(GameObject prefab, Transform root, int prewarm, int cap)
        {
            if (prefab == null) throw new ArgumentNullException("prefab");
            _prefab = prefab;
            _root = root;
            _cap = Math.Max(1, cap);
            int n = Math.Min(prewarm, _cap);
            for (int i = 0; i < n; i++)
            {
                _free.Push(CreateInstance());
            }
        }

        private GameObject CreateInstance()
        {
            GameObject go = UnityEngine.Object.Instantiate(_prefab, _root);
            go.SetActive(false);
            _created++;
            return go;
        }

        public GameObject Get()
        {
            GameObject go;
            if (_free.Count > 0)
            {
                go = _free.Pop();
            }
            else if (_created < _cap)
            {
                go = CreateInstance();
            }
            else
            {
                return null; // кап исчерпан — вызывающий пропускает спавн
            }

            go.SetActive(true);
            IPoolable poolable = go.GetComponent<IPoolable>();
            if (poolable != null) poolable.OnTakenFromPool();
            return go;
        }

        public void Release(GameObject go)
        {
            if (go == null) return;
            IPoolable poolable = go.GetComponent<IPoolable>();
            if (poolable != null) poolable.OnReturnedToPool();
            go.SetActive(false);
            if (go.transform.parent != _root) go.transform.SetParent(_root, false);
            _free.Push(go);
        }
    }
}
