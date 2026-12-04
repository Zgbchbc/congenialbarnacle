using System;
using System.Collections.Generic;
using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Config;
using LastFrontier.Entities;

namespace LastFrontier.Core
{
    /// <summary>
    /// Директор забега: таймер забега, спавн зомби волнами по линиям,
    /// состав толпы по этапам (difficulty-spec §2).
    /// Зомби берутся из пула через фабрику IZombieAgent — реализация агентов
    /// и префабов: модуль Entities (ZombieAgent/EntitySpawner), здесь только
    /// логика спавна.
    /// ГИГАНТ здесь НЕ спавнится: единственный путь спавна Гиганта —
    /// Bosses.GiantDirector → Bosses.GiantZombie (бросок машины, телеграф,
    /// запрет при активном боссе). Дублирующий таймер Гиганта удалён
    /// интегратором, чтобы две реализации не плодили двух Гигантов.
    /// </summary>
    public sealed class RunDirector
    {
        private readonly GameConfig _config;
        private readonly LaneSystem _lanes;
        private readonly Func<ZombieKind, IZombieAgent> _zombieFactory;
        private readonly System.Random _rng;
        private readonly List<IZombieAgent> _alive = new List<IZombieAgent>();

        private float _spawnTimer;
        private float _currentInterval = 2.1f; // интервал до следующего спавна (этап × jitter)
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
        }

        public void SetBossActive(bool active)
        {
            _bossActive = active;
        }

        public void StartRun()
        {
            RunTime = 0f;
            _spawnTimer = 0f;
            _currentInterval = RollInterval(0f);
            _alive.Clear();
        }

        public void Tick(float deltaTime)
        {
            RunTime += deltaTime;

            _spawnTimer += deltaTime;
            if (_spawnTimer >= _currentInterval)
            {
                _spawnTimer = 0f;
                SpawnZombie(PickKind(RunTime));
                // «Доп. шанс» этапа: второй зомби за тот же тик спавна (§2).
                if (_rng.NextDouble() < ExtraSpawnChance(RunTime))
                    SpawnZombie(PickKind(RunTime));
                _currentInterval = RollInterval(RunTime);
            }
            // Гигант: спавн — только Bosses.GiantDirector (см. шапку класса).
        }

        private float RollInterval(float runSeconds)
        {
            // Средний интервал этапа × jitter 0.75–1.25 (§2); во время боя с
            // боссом темп толпы ×0.55, т.е. интервал делится на 0.55 (§3.1).
            float jitter = 0.75f + (float)_rng.NextDouble() * 0.5f;
            float interval = SpawnInterval(runSeconds) * jitter;
            return _bossActive ? interval / 0.55f : interval;
        }

        // ---------- Этапы забега (difficulty-spec §2) ----------

        private struct StageDef
        {
            public float EndSeconds;    // конец этапа (последний — +∞)
            public float Interval;      // средний интервал спавна, с
            public float ExtraChance;   // шанс второго зомби за тик
            public int[] Weights;       // Normal, Fatty, Jumper, Crawler, Sleeper, Thrower, Honker
        }

        private static readonly StageDef[] Stages =
        {
            //          конец   инт.   доп.   состав %
            new StageDef { EndSeconds = 60f,        Interval = 2.1f,  ExtraChance = 0f,    Weights = new[] { 85, 15, 0,  0, 0, 0, 0 } }, // S1 Разминка
            new StageDef { EndSeconds = 120f,       Interval = 1.8f,  ExtraChance = 0f,    Weights = new[] { 62, 20, 10, 8, 0, 0, 0 } }, // S2 Первые особые
            new StageDef { EndSeconds = 180f,       Interval = 1.55f, ExtraChance = 0.15f, Weights = new[] { 48, 20, 10, 8, 7, 4, 3 } }, // S3 Полный состав
            new StageDef { EndSeconds = 270f,       Interval = 1.25f, ExtraChance = 0.25f, Weights = new[] { 42, 21, 11, 8, 8, 5, 5 } }, // S4 Давление
            new StageDef { EndSeconds = 360f,       Interval = 1.2f,  ExtraChance = 0.35f, Weights = new[] { 38, 22, 11, 8, 8, 6, 6 } }, // S5 Середина
            new StageDef { EndSeconds = 480f,       Interval = 1.05f, ExtraChance = 0.35f, Weights = new[] { 36, 23, 11, 8, 8, 7, 6 } }, // S6 Темп
            new StageDef { EndSeconds = 600f,       Interval = 0.95f, ExtraChance = 0.35f, Weights = new[] { 35, 24, 11, 8, 8, 7, 6 } }, // S7 Поздняя игра
            new StageDef { EndSeconds = float.PositiveInfinity, Interval = 0.9f, ExtraChance = 0.35f, Weights = new[] { 34, 24, 12, 8, 8, 7, 6 } }, // S8 Эндгейм (пол 0.9 с)
        };

        private static StageDef StageFor(float runSeconds)
        {
            for (int i = 0; i < Stages.Length; i++)
                if (runSeconds < Stages[i].EndSeconds) return Stages[i];
            return Stages[Stages.Length - 1];
        }

        /// <summary>Средний интервал спавна этапа, с (difficulty-spec §2): 2.1 на S1 → пол 0.9 на S8.
        /// Раньше было 1.6 → 0.75 по всему забегу — на ~25–35% плотнее спеки (отчёт игрока §1.3).</summary>
        public static float SpawnInterval(float runSeconds) => StageFor(runSeconds).Interval;

        /// <summary>Шанс второго зомби за тик спавна по этапу (§2).</summary>
        public static float ExtraSpawnChance(float runSeconds) => StageFor(runSeconds).ExtraChance;

        private static readonly ZombieKind[] KindByWeightIndex =
        {
            ZombieKind.Normal, ZombieKind.Fatty, ZombieKind.Jumper, ZombieKind.Crawler,
            ZombieKind.Sleeper, ZombieKind.Thrower, ZombieKind.Honker
        };

        /// <summary>Тип зомби по весовой таблице текущего этапа (§2): состав эволюционирует S1→S8,
        /// а не замирает на S3, как раньше (отчёт игрока §2.5).</summary>
        public ZombieKind PickKind(float runSeconds)
        {
            int[] w = StageFor(runSeconds).Weights;
            int total = 0;
            for (int i = 0; i < w.Length; i++) total += w[i];
            int roll = _rng.Next(total);
            for (int i = 0; i < w.Length; i++)
            {
                if (roll < w[i]) return KindByWeightIndex[i];
                roll -= w[i];
            }
            return ZombieKind.Normal;
        }

        private void SpawnZombie(ZombieKind kind)
        {
            IZombieAgent agent = _zombieFactory(kind);
            if (agent == null) return; // пул пуст — пропускаем, не аллоцируем

            int lane = _rng.Next(0, _lanes.Count);
            // HP: множитель типа — ТОЛЬКО из ZDEF (Combat.ZombieStats, difficulty-spec §0).
            // Раньше здесь жила своя урезанная таблица (только Толстяк ×2 и Гигант ×30),
            // из-за чего Прыгун/Сонник/Метатель/Ползун/Гудок спавнились с HP обычного
            // (Ползун +82% к спеке) — аудит баланса §2.2, блокер закрыт делегированием.
            float hp = DifficultyCurve.ZombieBaseHp(_config, RunTime) * ZombieStats.HpMultiplier(kind);
            // Скорость: сюда идёт БАЗА кривой; множитель типа и глобальный ×0.82
            // применяет сам агент (ZombieAgent.KindSpeed), здесь не дублируем.
            // Гигант — исключение: скорость АБСОЛЮТНАЯ 0.50 м/с с машиной
            // (спека специалиста по зомби), кривая толпы на него не действует.
            float speed = kind == ZombieKind.Giant
                ? 0.50f
                : DifficultyCurve.ZombieBaseSpeed(_config, RunTime);
            // Увечье v3: взаимоисключающий ролл из seeded _rng (воспроизводимость
            // спавна), передача агенту ДО Activate через опциональный контракт —
            // канонический IZombieAgent.Activate не меняется (план §4.2, вариант A).
            Mutilation mutilation = MutilationRoller.Roll(_rng, kind);
            IMutilationReceiver receiver = agent as IMutilationReceiver;
            if (receiver != null) receiver.SetMutilation(mutilation);
            agent.Activate(kind, lane, hp, speed);
            _alive.Add(agent);
        }

        /// <summary>Вызывается из события смерти агента: убрать из живого списка.</summary>
        public void NotifyZombieDied(IZombieAgent agent)
        {
            _alive.Remove(agent);
        }
    }
}
