// 🎭 ТАНЦОР. HP ×120, рост 2.00. Слабости-меша нет: окно уязвимости — жест указания.
// Механика: танец 120 BPM; жест «указать пальцем» (1.3 с) выбирает линии, затем прожекторы
// с 6 боковых стоек арены бьют конусами по выбранным линиям. Телеграф = сам жест + подсветка
// зон (эмиссивные конусы вешает визуальный слой по событиям TelegraphZone/ZoneStrike).
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public class DancerBoss : BossBase
    {
        /// <summary>HP-множитель по difficulty-spec §3.3: Танцор ×18 (аудит баланса §3.2).</summary>
        protected override float SpecHpMultiplier => 18f;

        [Header("Танцор")]
        [Tooltip("Ритм танца, BPM.")]
        public float DanceBpm = 120f;
        [Tooltip("Длительность жеста указания = телеграф, с.")]
        public float PointGestureSeconds = 1.3f;
        [Tooltip("Сколько линий накрывает один удар прожекторов.")]
        public int ZonesPerStrike = 2;
        [Tooltip("Пауза между ударами, с.")]
        public float StrikeCooldown = 2.2f;
        [Tooltip("Группа руки с отдельным указательным пальцем (armFx по boss-models-spec).")]
        public Transform ArmFx;

        /// <summary>Визуальный слой арены: показать телеграф зоны на линии.</summary>
        public event System.Action<int> TelegraphZone;
        /// <summary>Визуальный слой арены: удар прожектора по линии (момент урона).</summary>
        public event System.Action<int> ZoneStrike;

        readonly List<int> _markedLanes = new List<int>(3);
        float _cooldown;
        bool _attacking;

        protected override void OnSpawned()
        {
            _cooldown = 1.0f;
            _attacking = false;
        }

        protected override void TickBoss()
        {
            // Танец идёт всегда: покачивание в ритм 120 BPM (2 Гц) — чистая косметика позы.
            if (BodyRoot != null)
            {
                float beat = Time.time * (DanceBpm / 60f) * Mathf.PI * 2f;
                BodyRoot.localRotation = Quaternion.Euler(0f, Mathf.Sin(beat) * 6f, Mathf.Sin(beat * 0.5f) * 3f);
            }

            if (_attacking) return;
            if (!AdvanceToHeroLine(3.2f)) return; // держит дистанцию сцены, к рубежу вплотную не подходит

            _cooldown -= Time.deltaTime;
            if (_cooldown <= 0f) StartCoroutine(SpotlightRoutine());
        }

        IEnumerator SpotlightRoutine()
        {
            _attacking = true;
            Telegraph("SpotlightPoint");

            // Жест указания: armFx вытягивается, палец выбирает линии по очереди в ритме танца.
            _markedLanes.Clear();
            var candidates = new List<int> { 0, 1, 2 };
            int playerLane = World.Player != null ? World.Player.CurrentLane : 1;
            _markedLanes.Add(playerLane); // первая зона — всегда линия героя на момент жеста
            candidates.Remove(playerLane);
            while (_markedLanes.Count < Mathf.Min(ZonesPerStrike, World.LaneCount) && candidates.Count > 0)
            {
                int pick = Random.Range(0, candidates.Count);
                _markedLanes.Add(candidates[pick]);
                candidates.RemoveAt(pick);
            }

            float step = PointGestureSeconds / _markedLanes.Count;
            foreach (int lane in _markedLanes)
            {
                if (ArmFx != null)
                {
                    Vector3 dir = new Vector3(World.LaneX(lane), 0f, World.HeroLineZ) - ArmFx.position;
                    ArmFx.rotation = Quaternion.LookRotation(dir);
                }
                TelegraphZone?.Invoke(lane);
                yield return new WaitForSeconds(step);
                if (!IsAlive) yield break;
            }

            // Удар: урон только тем, кто остался в подсвеченных линиях в момент вспышки.
            foreach (int lane in _markedLanes) ZoneStrike?.Invoke(lane);
            if (World.Player != null && World.Player.IsAlive && _markedLanes.Contains(World.Player.CurrentLane))
                World.Player.TakeHit(1, gameObject);

            _cooldown = StrikeCooldown * (InPhase2 ? 0.8f : 1f);
            _attacking = false;
        }
    }
}
