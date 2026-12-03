using System;
using UnityEngine;
using LastFrontier.Config;

namespace LastFrontier.Core
{
    /// <summary>
    /// Цикл БТС: 100 с = 50 с обычной волны + 50 с окна босса.
    /// Босс появляется один раз за цикл, в случайный момент окна;
    /// если окно закрылось без босса (например, вызов кнопкой уже был),
    /// следующий шанс — только в следующем цикле.
    /// Чистая логика без сцены: время подаётся снаружи (Tick), легко тестируется.
    /// </summary>
    public sealed class BtsCycle
    {
        private readonly GameConfig _config;
        private readonly System.Random _rng;

        private float _phaseTime;
        private float _bossAtInWindow; // момент спавна босса внутри окна, с
        private bool _bossSpawnedThisCycle;

        public BtsPhase Phase { get; private set; }
        public int CycleIndex { get; private set; }
        public bool BossSpawnedThisCycle { get { return _bossSpawnedThisCycle; } }

        /// <summary>Срабатывает в момент, когда босс должен материализоваться.</summary>
        public event Action OnBossDue;

        public BtsCycle(GameConfig config, int seed)
        {
            _config = config;
            _rng = new System.Random(seed);
            Phase = BtsPhase.Wave;
            CycleIndex = 0;
            _phaseTime = 0f;
            _bossSpawnedThisCycle = false;
            RollBossMoment();
        }

        private void RollBossMoment()
        {
            // Случайный момент внутри окна босса (не в первые 2 с окна).
            double span = Math.Max(0.0, _config.BossWindowSeconds - 2.0);
            _bossAtInWindow = 2f + (float)(_rng.NextDouble() * span);
        }

        public void Tick(float deltaTime)
        {
            _phaseTime += deltaTime;

            if (Phase == BtsPhase.Wave)
            {
                if (_phaseTime >= _config.WavePhaseSeconds)
                {
                    Phase = BtsPhase.BossWindow;
                    _phaseTime = 0f;
                }
                return;
            }

            // BossWindow
            if (!_bossSpawnedThisCycle && _phaseTime >= _bossAtInWindow)
            {
                _bossSpawnedThisCycle = true;
                Action handler = OnBossDue;
                if (handler != null) handler();
            }

            if (_phaseTime >= _config.BossWindowSeconds)
            {
                Phase = BtsPhase.Wave;
                _phaseTime = 0f;
                CycleIndex++;
                _bossSpawnedThisCycle = false;
                RollBossMoment();
            }
        }

        /// <summary>
        /// Ручной вызов босса кнопкой: помечает цикл как «босс уже был»,
        /// чтобы БТС не привёл второго в том же цикле.
        /// </summary>
        public void MarkBossSpawned()
        {
            _bossSpawnedThisCycle = true;
        }

        public void Reset()
        {
            Phase = BtsPhase.Wave;
            CycleIndex = 0;
            _phaseTime = 0f;
            _bossSpawnedThisCycle = false;
            RollBossMoment();
        }
    }
}
