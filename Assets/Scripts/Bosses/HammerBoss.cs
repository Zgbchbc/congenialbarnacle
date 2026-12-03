// 🔨 МОЛОТОБОЕЦ. HP ×160, рост 2.45 (голова обычного размера, молот честных пропорций).
// Механика: slam-цикл 2.6 с — замах 0.95 с (телеграф), удар молотом по земле (AoE по линии
// босса и краям соседних), молот в земле 0.33 с, затем выдёргивание: окно уязвимости —
// пока молот в земле и на выдёргивании босс получает +50% урона (окно вместо weak_* меша).
using System.Collections;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public class HammerBoss : BossBase
    {
        /// <summary>HP-множитель по difficulty-spec §3.3: Молотобоец ×22 (аудит баланса §3.2).</summary>
        protected override float SpecHpMultiplier => 22f;

        [Header("Молотобоец")]
        [Tooltip("Полный slam-цикл, с.")]
        public float SlamCycleSeconds = 2.6f;
        [Tooltip("Замах = телеграф, с.")]
        public float WindupSeconds = 0.95f;
        [Tooltip("Молот в земле после удара, с.")]
        public float StuckSeconds = 0.33f;
        [Tooltip("Радиус AoE удара вокруг точки молота (линия босса + края соседних).")]
        public float SlamRadius = 1.7f;
        [Tooltip("Бонус урона по боссу, пока молот в земле/выдёргивается.")]
        public float StuckDamageTakenMultiplier = 1.5f;
        [Tooltip("Группа молота (hammer по boss-models-spec), пивот в верхней трети рукояти.")]
        public Transform HammerGroup;

        public event System.Action<Vector3> SlamLanded; // пыль/тряска камеры — внешний слой

        bool _attacking;
        bool _hammerStuck;

        protected override void OnSpawned() { _attacking = false; _hammerStuck = false; }

        public override void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            if (_hammerStuck) amount *= StuckDamageTakenMultiplier;
            base.TakeDamage(amount, kind, source);
        }

        protected override void TickBoss()
        {
            if (_attacking) return;
            if (AdvanceToHeroLine(1.8f))
                StartCoroutine(SlamRoutine());
        }

        IEnumerator SlamRoutine()
        {
            _attacking = true;
            Telegraph("HammerSlam");
            // Замах 0.95 с: молот уходит вверх-назад.
            yield return new WaitForSeconds(WindupSeconds);
            if (!IsAlive) yield break;

            // Удар: AoE по земле у рубежа на линии босса.
            Vector3 slamPoint = new Vector3(World.LaneX(Lane), 0f, World.HeroLineZ - 0.6f);
            SlamLanded?.Invoke(slamPoint);
            if (World.Player != null && World.Player.IsAlive)
            {
                Vector3 pp = World.Player.Position;
                float dx = Mathf.Abs(pp.x - slamPoint.x);
                float dz = Mathf.Abs(pp.z - slamPoint.z);
                if (dx <= SlamRadius && dz <= 1.2f)
                    World.Player.TakeHit(1, gameObject);
            }
            // Толпу у точки удара тоже контузит — честно для всех.
            foreach (var z in World.ZombiesInRadius(slamPoint, SlamRadius))
                if (!z.IsBoss) z.TakeDamage(30f, DamageKind.Crushing, gameObject);

            // Молот в земле + выдёргивание: окно уязвимости.
            _hammerStuck = true;
            float rest = Mathf.Max(0f, SlamCycleSeconds - WindupSeconds);
            yield return new WaitForSeconds(StuckSeconds);
            yield return new WaitForSeconds(Mathf.Max(0f, rest - StuckSeconds));
            _hammerStuck = false;
            _attacking = false;
        }
    }
}
