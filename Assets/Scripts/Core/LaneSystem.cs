using UnityEngine;
using LastFrontier.Config;

namespace LastFrontier.Core
{
    /// <summary>
    /// Три линии поля. Единственный источник правды о позициях линий:
    /// герой, зомби в погоне и прицеливание обязаны спрашивать X здесь,
    /// а не хранить свои копии (в HTML-версии рассинхрон логической линии
    /// и тела был причиной бага «неуязвимый толстяк у рубежа»).
    /// </summary>
    public sealed class LaneSystem
    {
        private readonly GameConfig _config;

        public LaneSystem(GameConfig config)
        {
            _config = config;
        }

        public int Count
        {
            get { return _config.LaneCount; }
        }

        public float GetX(int lane)
        {
            lane = Mathf.Clamp(lane, 0, Count - 1);
            return _config.LaneX[lane];
        }

        public Vector3 SpawnPoint(int lane)
        {
            return new Vector3(GetX(lane), 0f, _config.ZombieSpawnZ);
        }

        public Vector3 HeroPoint(int lane)
        {
            return new Vector3(GetX(lane), 0f, _config.HeroZ);
        }

        /// <summary>Ближайшая линия к мировой X (для зомби в погоне за героем).</summary>
        public int NearestLane(float worldX)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                float d = Mathf.Abs(_config.LaneX[i] - worldX);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>
        /// Перекрывает ли тело радиуса radius ось линии lane при позиции x.
        /// Порог 0.35 — тот же предикат inLane, что закрыл баг толстяка в HTML.
        /// </summary>
        public bool BodyOverlapsLane(float x, float radius, int lane)
        {
            return Mathf.Abs(x - GetX(lane)) <= radius + 0.35f;
        }
    }
}
