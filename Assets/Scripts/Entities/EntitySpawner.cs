using System.Collections.Generic;
using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Core;
using LastFrontier.Pooling;

namespace LastFrontier.Entities
{
    /// <summary>
    /// Фабрики спавна из пулов — то, чего не хватало ядру (аудит A-3/B-1):
    ///  - регистрирует пулы зомби по типам и помощников в PoolManager;
    ///  - отдаёт RunDirector фабрику Func&lt;ZombieKind, IZombieAgent&gt;
    ///    через GameManager.SetZombieFactory;
    ///  - создаёт героя, связывает SquadCoordinator (IHeroParty) с агентами;
    ///  - возвращает трупы в пулы по событию Despawned и уведомляет
    ///    RunDirector.NotifyZombieDied;
    ///  - на старте забега сбрасывает отряд, на конце — убирает всех зомби.
    ///
    /// Сцена Boot: один EntitySpawner, назначены префабы (ZombiePrefab —
    /// с ZombieAgent+StatusEffects+Collider; GiantPrefab — опционально,
    /// отдельный префаб Гиганта; HeroPrefab — с HeroAgent+WeaponController;
    /// HelperPrefab — с HelperAgent+WeaponController), PoolManager,
    /// SquadCoordinator и AimController.
    /// </summary>
    public sealed class EntitySpawner : MonoBehaviour
    {
        [Header("Префабы")]
        [SerializeField] private GameObject _zombiePrefab;
        [SerializeField] private GameObject _giantPrefab;
        [SerializeField] private GameObject _heroPrefab;
        [SerializeField] private GameObject _helperPrefab;

        [Header("Сценовые ссылки")]
        [SerializeField] private PoolManager _pools;
        [SerializeField] private SquadCoordinator _squad;
        [SerializeField] private AimController _aim;

        private readonly HashSet<ZombieAgent> _wired = new HashSet<ZombieAgent>();
        private GameManager _gm;
        private bool _started;

        public SquadCoordinator Squad { get { return _squad; } }

        private static string PoolKeyFor(ZombieKind kind)
        {
            return "zombie_" + kind;
        }

        private void Start()
        {
            if (_started) return;
            _started = true;
            _gm = GameManager.Instance;
            if (_gm == null || _pools == null || _squad == null)
            {
                Debug.LogError("[EntitySpawner] нет GameManager/PoolManager/SquadCoordinator — спавн отключён.");
                return;
            }

            RegisterPools();
            SpawnHero();

            _gm.SetZombieFactory(SpawnZombie);
            _gm.OnRunStarted += HandleRunStarted;
            _gm.OnRunEnded += HandleRunEnded;
            _squad.HeroDied += HandleHeroDied;
        }

        private void OnDestroy()
        {
            if (_gm != null)
            {
                _gm.OnRunStarted -= HandleRunStarted;
                _gm.OnRunEnded -= HandleRunEnded;
            }
            if (_squad != null) _squad.HeroDied -= HandleHeroDied;
        }

        private void RegisterPools()
        {
            if (_zombiePrefab != null)
            {
                RegisterZombiePool(ZombieKind.Normal, _zombiePrefab, 12, 40);
                RegisterZombiePool(ZombieKind.Fatty, _zombiePrefab, 6, 16);
                RegisterZombiePool(ZombieKind.Crawler, _zombiePrefab, 4, 12);
                RegisterZombiePool(ZombieKind.Jumper, _zombiePrefab, 4, 12);
                RegisterZombiePool(ZombieKind.Sleeper, _zombiePrefab, 3, 10);
                RegisterZombiePool(ZombieKind.Thrower, _zombiePrefab, 3, 8);
                RegisterZombiePool(ZombieKind.Honker, _zombiePrefab, 3, 8);
            }
            GameObject giantPrefab = _giantPrefab != null ? _giantPrefab : _zombiePrefab;
            if (giantPrefab != null)
                RegisterZombiePool(ZombieKind.Giant, giantPrefab, 1, 1);
            if (_helperPrefab != null)
                // v3: пул помощников предсоздаётся сразу на весь кап отряда (20).
                _pools.Register(SquadCoordinator.HelperPoolKey, _helperPrefab,
                    SquadCoordinator.MaxHelpers, SquadCoordinator.MaxHelpers);
        }

        private void RegisterZombiePool(ZombieKind kind, GameObject prefab, int prewarm, int cap)
        {
            string key = PoolKeyFor(kind);
            if (!_pools.Has(key)) _pools.Register(key, prefab, prewarm, cap);
        }

        private void SpawnHero()
        {
            if (_heroPrefab == null) return;
            GameObject go = Instantiate(_heroPrefab);
            HeroAgent hero = go.GetComponent<HeroAgent>();
            if (hero == null)
            {
                Debug.LogError("[EntitySpawner] на HeroPrefab нет HeroAgent.");
                return;
            }
            hero.Lanes = _gm.Lanes;
            hero.Aim = _aim;
            _squad.Pools = _pools;
            _squad.BindHero(hero);
            hero.ResetForRun();
            go.SetActive(false); // до первого забега герой скрыт (меню)
        }

        /// <summary>Фабрика для RunDirector: агент из пула или null при исчерпании капа.</summary>
        public IZombieAgent SpawnZombie(ZombieKind kind)
        {
            string key = PoolKeyFor(kind);
            GameObject go = _pools.Get(key);
            if (go == null) return null;
            ZombieAgent agent = go.GetComponent<ZombieAgent>();
            if (agent == null)
            {
                Debug.LogError("[EntitySpawner] на префабе зомби нет ZombieAgent: " + key);
                _pools.Release(key, go);
                return null;
            }
            agent.PoolKey = key;
            agent.Party = _squad;
            agent.Lanes = _gm.Lanes;
            if (_wired.Add(agent))
                agent.Despawned += HandleAgentDespawned;
            return agent;
        }

        private void HandleAgentDespawned(ZombieAgent agent)
        {
            if (_gm != null && _gm.Director != null)
                _gm.Director.NotifyZombieDied(agent);
            if (_pools != null && agent.PoolKey != null)
                _pools.Release(agent.PoolKey, agent.gameObject);
        }

        /// <summary>Убрать всех живых и умирающих зомби в пулы (конец забега/рестарт).</summary>
        public void DespawnAllZombies()
        {
            // Копия: Deactivate синхронно меняет коллекции через события.
            List<ZombieAgent> copy = new List<ZombieAgent>(_wired);
            for (int i = 0; i < copy.Count; i++)
            {
                ZombieAgent a = copy[i];
                if (a != null && a.gameObject.activeSelf)
                    a.Deactivate();
            }
        }

        private void HandleRunStarted()
        {
            DespawnAllZombies();
            _squad.ResetForRun();
            if (_squad.Hero != null) _squad.Hero.gameObject.SetActive(true);
        }

        private void HandleRunEnded(float seconds)
        {
            DespawnAllZombies();
            _squad.ClearHelpers();
        }

        private void HandleHeroDied()
        {
            if (_gm != null) _gm.EndRun();
        }
    }
}
