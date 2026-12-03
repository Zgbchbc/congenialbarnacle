using System;
using UnityEngine;
using LastFrontier.Config;
using LastFrontier.Entities;
using LastFrontier.Pooling;
using LastFrontier.Save;

namespace LastFrontier.Core
{
    /// <summary>
    /// Корень игры: состояния, запуск/конец забега, тик цикла БТС и директора
    /// забега, пауза при сворачивании, запись мета-результатов в сейв.
    /// Модули боя (герой/оружие/зомби/боссы/арены) подключаются через
    /// интерфейсы Entities и события этого класса — реализаций здесь нет.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Конфиги и сценовые ссылки")]
        [SerializeField] private GameConfig _config;
        [SerializeField] private PoolManager _poolManager;

        [Header("Префабы пулов (TODO: назначить в сцене Boot)")]
        [SerializeField] private GameObject _projectilePrefab;
        [SerializeField] private GameObject _particlePrefab;

        public GameState State { get; private set; }
        public LaneSystem Lanes { get; private set; }
        public BtsCycle Bts { get; private set; }
        public RunDirector Director { get; private set; }
        public SaveData Save { get; private set; }

        public bool BossActive { get; private set; }
        public int HelperCount { get; private set; } // ставит SquadCoordinator (модуль Entities)

        // ---- События для модулей ----
        public event Action OnRunStarted;
        public event Action<float> OnRunEnded;      // итог: секунды забега
        public event Action<BossKind> OnBossDue;    // БТС: время босса
        public event Action<BossKind> OnBossSummoned;
        public event Action OnBossDefeated;
        public event Action<bool> OnPauseChanged;

        private bool _wasPlayingBeforeHide;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            State = GameState.Boot;
            Save = SaveSystem.Load();

            if (_config == null)
            {
                Debug.LogError("[GameManager] GameConfig не назначен — ядро не стартует.");
                return;
            }

            Lanes = new LaneSystem(_config);
            Bts = new BtsCycle(_config, Environment.TickCount);
            Bts.OnBossDue += HandleBossDue;

            // Фабрику зомби ставит модуль Entities (EntitySpawner) через
            // SetZombieFactory при старте сцены; до этого фабрика возвращает
            // null и RunDirector просто пропускает спавн.
            Director = new RunDirector(_config, Lanes, ZombieFactoryStub, Environment.TickCount + 1);

            RegisterPools();
            State = GameState.MainMenu;
        }

        private void RegisterPools()
        {
            if (_poolManager == null) return;
            if (_projectilePrefab != null)
                _poolManager.Register("projectile", _projectilePrefab, 32, _config.ProjectilePoolCap);
            if (_particlePrefab != null)
                _poolManager.Register("particle", _particlePrefab, 48, _config.ParticlePoolCap);
            // Пулы зомби по типам и помощников регистрирует EntitySpawner
            // (модуль Entities); пулы обломков/фрагментов — модуль разрушений.
        }

        private static IZombieAgent ZombieFactoryStub(ZombieKind kind)
        {
            // Временная фабрика до подключения EntitySpawner (модуль Entities).
            return null;
        }

        /// <summary>
        /// Подключение фабрики зомби модуля Entities: пересоздаёт RunDirector
        /// с настоящей фабрикой из пулов. Вызывает EntitySpawner.Start;
        /// звать до первого StartRun.
        /// </summary>
        public void SetZombieFactory(Func<ZombieKind, IZombieAgent> factory)
        {
            if (factory == null) return;
            Director = new RunDirector(_config, Lanes, factory, Environment.TickCount + 1);
        }

        /// <summary>Число помощников для формулы HP боссов; ставит SquadCoordinator.</summary>
        public void SetHelperCount(int count)
        {
            HelperCount = Mathf.Max(0, count);
        }

        // ---- Забег ----

        public void StartRun()
        {
            if (State != GameState.MainMenu && State != GameState.RunOver) return;
            BossActive = false;
            Bts.Reset();
            Director.StartRun();
            State = GameState.Playing;
            Action h = OnRunStarted;
            if (h != null) h();
        }

        public void EndRun()
        {
            if (State != GameState.Playing && State != GameState.Paused) return;
            float seconds = Director.RunTime;
            State = GameState.RunOver;

            Save.TotalRuns++;
            if (seconds > Save.BestRunSeconds) Save.BestRunSeconds = seconds;
            SaveSystem.Store(Save);

            Action<float> h = OnRunEnded;
            if (h != null) h(seconds);
        }

        public void SetPaused(bool paused)
        {
            if (State == GameState.Playing && paused)
            {
                State = GameState.Paused;
                Time.timeScale = 0f;
            }
            else if (State == GameState.Paused && !paused)
            {
                State = GameState.Playing;
                Time.timeScale = 1f;
            }
            else
            {
                return;
            }
            Action<bool> h = OnPauseChanged;
            if (h != null) h(paused);
        }

        // ---- Боссы ----

        private void HandleBossDue()
        {
            // Ротация боссов колодой без повторов подряд — модуль боссов (TODO).
            // ЗАГЛУШКА: циклический порядок по индексу цикла БТС.
            BossKind[] all = (BossKind[])Enum.GetValues(typeof(BossKind));
            BossKind kind = all[Bts.CycleIndex % all.Length];
            Action<BossKind> h = OnBossDue;
            if (h != null) h(kind);
            SummonBoss(kind);
        }

        /// <summary>
        /// Единая точка вызова босса: и БТС, и кнопки, и панель боссов (👹)
        /// обязаны идти сюда. Материализация — через BossMaterializeDelay
        /// (подъём арены), выполняет модуль арен/боссов по OnBossSummoned.
        /// </summary>
        public void SummonBoss(BossKind kind)
        {
            if (State != GameState.Playing || BossActive) return;
            BossActive = true;
            Bts.MarkBossSpawned();
            Director.SetBossActive(true);
            Action<BossKind> h = OnBossSummoned;
            if (h != null) h(kind);
        }

        public void NotifyBossDefeated()
        {
            if (!BossActive) return;
            BossActive = false;
            Director.SetBossActive(false);
            Save.TotalBossKills++;
            SaveSystem.Store(Save);
            Action h = OnBossDefeated;
            if (h != null) h();
        }

        // ---- Тик ----

        private void Update()
        {
            if (State != GameState.Playing) return;
            float dt = Time.deltaTime;
            Bts.Tick(dt);
            Director.Tick(dt);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                _wasPlayingBeforeHide = State == GameState.Playing;
                if (_wasPlayingBeforeHide) SetPaused(true);
            }
        }

        private void OnDestroy()
        {
            if (Bts != null) Bts.OnBossDue -= HandleBossDue;
            if (Instance == this) Instance = null;
        }
    }
}
