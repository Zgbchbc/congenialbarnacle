using LastFrontier.Core;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Погоня у рубежа и атаки по герою (knowledge-base §3): зомби, дошедший
    /// до линии героя, ПЛАВНО перестраивается к нему боком — боковая скорость
    /// с ограничением ускорения, поворот ≤1.9 рад/с, БЕЗ магнитного снапа —
    /// и остаётся поражаемым (см. предикат inLane в Targeting: логическая
    /// линия в погоне = ближайшая к телу, пересчёт каждый кадр — это делает
    /// адаптер IZombieTarget модуля Enemies).
    ///
    /// Цикл атаки: anticipation → strike (урон РОВНО в момент контакта) →
    /// hold → recovery. Удар разрешает Squad: сначала гибнет клон-щит.
    ///
    /// ASSUMPTION: компонент ставится модулем Enemies на префаб зомби рядом
    /// с его IZombieTarget и StatusEffects; продвижение по полю до рубежа
    /// ведёт Enemies, этот контроллер включается при IsChasing.
    /// </summary>
    [RequireComponent(typeof(StatusEffects))]
    public sealed class ZombieChaseController : MonoBehaviour
    {
        public IZombieTarget Target { get; set; }
        public Squad Squad { get; set; }
        public Transform Hero { get; set; }
        /// <summary>Множитель урона безрукого (0.7/0.4) — выставляет Enemies при спавне по ZombieStats.ArmlessDamageMultiplier.</summary>
        public float DamageScale = 1f;

        float _lateralVel;
        float _attackT = -1f;   // <0 — не в цикле атаки
        bool _struck;

        StatusEffects _fx;
        void Awake() { _fx = GetComponent<StatusEffects>(); }

        void Update()
        {
            if (Target == null || !Target.IsAlive || Squad == null || Hero == null) return;
            if (!Target.IsChasing) { _attackT = -1f; return; }

            float dt = Time.deltaTime;
            Vector3 pos = transform.position;
            Vector3 heroPos = Hero.position;

            bool stopped = _fx != null && _fx.IsStopped;
            float speedMul = _fx != null ? _fx.SpeedMultiplier : 1f;

            // --- Боковое перестроение к герою -------------------------------
            float dx = heroPos.x - pos.x;
            float maxLatSpeed = Target.Kind == ZombieKind.Fatty
                ? CombatConfig.FattyChaseLateralSpeed
                : CombatConfig.ZombieBaseSpeed(0f) * ZombieStats.SpeedMultiplier(Target.Kind);
            float desired = stopped ? 0f : Mathf.Clamp(dx, -maxLatSpeed, maxLatSpeed);
            float maxDelta = CombatConfig.ChaseMaxLateralAccel * dt;
            _lateralVel = Mathf.Clamp(desired, _lateralVel - maxDelta, _lateralVel + maxDelta);
            pos.x += _lateralVel * speedMul * dt;
            pos.x = Mathf.Clamp(pos.x, -CombatConfig.FieldHalfWidth, CombatConfig.FieldHalfWidth);

            // --- Поворот к герою с капом 1.9 рад/с ---------------------------
            if (Mathf.Abs(dx) > 0.05f)
            {
                float targetYaw = Mathf.Clamp(dx * 0.5f, -0.6f, 0.6f); // зомби идёт лицом +Z, доворачивается корпусом
                float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, targetYaw * Mathf.Rad2Deg,
                                                   CombatConfig.ChaseMaxTurnRate * Mathf.Rad2Deg * dt);
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            // --- Продвижение к рубежу до дистанции атаки ----------------------
            float dz = heroPos.z - pos.z;
            if (dz > CombatConfig.AttackRange && !stopped)
            {
                float fwd = CombatConfig.ZombieBaseSpeed(0f) * ZombieStats.SpeedMultiplier(Target.Kind)
                            * CombatConfig.ZombieSpeedGlobalFactor * speedMul;
                pos.z += Mathf.Min(fwd * dt, dz - CombatConfig.AttackRange);
            }
            transform.position = pos;

            // --- Цикл атаки ---------------------------------------------------
            float distToHero = Vector3.Distance(pos, heroPos);
            if (distToHero <= CombatConfig.AttackRange + 0.35f && !stopped)
            {
                if (_attackT < 0f) { _attackT = 0f; _struck = false; }
                _attackT += dt;

                float strikeAt = ZombieStats.StrikeMoment(Target.Kind);
                if (!_struck && _attackT >= strikeAt)
                {
                    _struck = true;
                    float dmg = ZombieStats.StrikeDamage(Target.Kind) * DamageScale;
                    Squad.ResolveZombieStrike(Target, dmg);
                }
                if (_attackT >= ZombieStats.AttackCycleDuration(Target.Kind))
                {
                    _attackT = 0f;
                    _struck = false;
                }
            }
            else
            {
                _attackT = -1f;
            }
        }
    }
}
