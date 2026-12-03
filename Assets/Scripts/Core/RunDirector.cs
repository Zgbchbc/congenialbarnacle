using System;
using System.Collections.Generic;
using UnityEngine;
using LastFrontier.Config;
using LastFrontier.Entities;

namespace LastFrontier.Core
{
    /// <summary>
    /// Директор забега: таймер забега, спавн зомби волнами по линиям,
    /// состав толпы по этапам (difficulty-spec §2), Гигант по своим правилам.
    /// Зомби берутся из пула через фабрику IZombieAgent — реализация агентов
    /// и префабов: модуль Entities (ZombieAgent/EntitySpawner), здесь только
    /// логика спавна.
    /// </summary>
    public sealed class RunDirector
    {
        private readonly GameConfig _config;
        private readonly LaneSystem _lanes;
        private readonly Func<ZombieKind, IZombieAgent> _zombieFactory;
        private readonly System.Random _rng;
        private readonly List<IZombieAgent> _alive = new List<IZombieAgent>();

        private float _spawnTimer;
        private float _giantTimer;
        private bool _bossActive;

        public float RunTime { get; private set; }
        public IReadOnlyList<IZombieAgent> Alive { get { return _alive; } }
        public int AliveCount { get { return _alive.Count; } }

        /// <param name="zombieFactory">Берёт агента из пула; null = пул пуст, спавн пропускается.</param>
        public RunDirector(GameConfig config, LaneSystem lanes,
                           Func<ZombieKind, IZombieAgent> zombieFactory, int seed)
        {
            _config = config;
            _lanes = lanes;
            _zombieFactory = zombieFactory;
            _rng = new System.Random(seed);
            _giantTimer = 0f;
        }

        public void SetBossActive(bool active)
        {
            _bossActive = active;
        }

        public void StartRun()
        {
            RunTime = 0f;
            _spawnTimer = 0f;
            _giantTimer = 0f;
            _alive.Clear();
        }

        public void Tick(float deltaTime)
        {
            RunTime += deltaTime;

            // Во время боя с боссом темп толпы x0.55 (difficulty-spec §3).
            float interval = SpawnInterval(RunTime) * (_bossActive ? 1f / 0.55f : 1f);
            _spawnTimer += deltaTime;
            if (_spawnTimer >= interval)
            {
                _spawnTimer = 0f;
                SpawnZombie(PickKind(RunTime));
            }

            TickGiant(deltaTime);
        }

        /// <summary>Интервал спавна, с. TODO: сверить с этапами difficulty-spec §2 при настройке баланса.</summary>
        public static float SpawnInterval(float runSeconds)
        {
            float minutes = runSeconds / 60f;
            float interval = 1.6f - 0.09f * minutes;
            return Mathf.Clamp(interval, 0.75f, 1.6f);
        }

        /// <summary>
        /// Состав «мешка» по этапам забега (доли из difficulty-spec §2):
        /// S1 только обычные/толстяки, особые типы подключаются со 2-й минуты,
        /// полный состав — с 3-й.
        /// </summary>
        public ZombieKind PickKind(float runSeconds)
        {
            float minutes = runSeconds / 60f;
            double roll = _rng.NextDouble();

            if (minutes < 1f)
            {
                return roll < 0.85 ? ZombieKind.Normal : ZombieKind.Fatty;
            }
            if (minutes < 2f)
            {
                if (roll < 0.62) return ZombieKind.Normal;
                if (roll < 0.82) return ZombieKind.Fatty;
                if (roll < 0.92) return ZombieKind.Jumper;
                return ZombieKind.Crawler;
            }
            // Полный состав (S3+): обычные 48, толстяк 20, прыгун 10,
            // ползун 8, сонник 7, метатель 4, гудок 3.
            if (roll < 0.48) return ZombieKind.Normal;
            if (roll < 0.68) return ZombieKind.Fatty;
            if (roll < 0.78) return ZombieKind.Jumper;
            if (roll < 0.86) return ZombieKind.Crawler;
            if (roll < 0.93) return ZombieKind.Sleeper;
            if (roll < 0.97) return ZombieKind.Thrower;
            return ZombieKind.Honker;
        }

        private void SpawnZombie(ZombieKind kind)
        {
            IZombieAgent agent = _zombieFactory(kind);
            if (agent == null) return; // пул пуст — пропускаем, не аллоцируем

            int lane = _rng.Next(0, _lanes.Count);
            float hpMul = HpMultiplier(kind);
            float hp = DifficultyCurve.ZombieBaseHp(_config, RunTime) * hpMul;
            float speed = DifficultyCurve.ZombieBaseSpeed(_config, RunTime) * SpeedMultiplier(kind);
            agent.Activate(kind, lane, hp, speed);
            _alive.Add(agent);
        }

        private void TickGiant(float deltaTime)
        {
            // Гигант: не раньше 90 с, ~1 на 35–50 с, макс. 1 живой,
            // никогда при активном боссе (спека специалиста по зомби).
            if (RunTime < 90f || _bossActive) return;
            if (CountKind(ZombieKind.Giant) > 0) return;
            _giantTimer += deltaTime;
            if (_giantTimer >= 42f) // середина диапазона 35–50 с
            {
                _giantTimer = 0f;
                SpawnZombie(ZombieKind.Giant);
            }
        }

        private int CountKind(ZombieKind kind)
        {
            int n = 0;
            for (int i = 0; i < _alive.Count; i++)
                if (_alive[i].Kind == kind && _alive[i].IsAlive) n++;
            return n;
        }

        /// <summary>Вызывается из события смерти агента: убрать из живого списка.</summary>
        public void NotifyZombieDied(IZombieAgent agent)
        {
            _alive.Remove(agent);
        }

        // Множители типов относительно базы. Источник: knowledge-base §3.
        private static float HpMultiplier(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return 2f;
                case ZombieKind.Giant: return 30f;
                default: return 1f;
            }
        }

        private static float SpeedMultiplier(ZombieKind kind)
        {
            switch (kind)
            {
                // Гигант: 0.50 м/с с машиной при базе 1.14 на старте — здесь
                // относительный коэффициент; абсолют задаст агент при активации.
                case ZombieKind.Giant: return 0.45f;
                default: return 1f;
            }
        }
    }
}
