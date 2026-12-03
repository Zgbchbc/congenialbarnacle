using System;
using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Pooling;
using LastFrontier.Weapons;
using CoreKind = LastFrontier.Core.ZombieKind;

namespace LastFrontier.Entities
{
    /// <summary>
    /// Живой зомби поля. Реализация ТРЁХ контрактов одной сущностью:
    ///  - Entities.IZombieAgent — для ядра (RunDirector/GameManager):
    ///    активация из пула, HP, смерть;
    ///  - Combat.IZombieTarget — для боевого модуля (Targeting, inLane-фикс,
    ///    статусы StatusEffects, ZDEF-числа ZombieStats);
    ///  - Weapons.IWeaponTarget — для канонического стека оружия:
    ///    ReceiveHit(HitContext) от снарядов/луча/потоков/взрывов.
    ///
    /// Поведение (knowledge-base §3, difficulty-spec §0):
    ///  - идёт по своей линии от спавна (z=-17) к рубежу героя (z=+6.2);
    ///  - у рубежа ПЛАВНО перестраивается к герою (боковое ускорение и
    ///    поворот ≤1.9 рад/с ограничены — магнитный снап запрещён) и атакует:
    ///    anticipation → strike (урон РОВНО в момент ZombieStats.StrikeMoment)
    ///    → recovery; удар разрешает IHeroParty (сначала гибнет клон-щит);
    ///  - в погоне логическая линия = ближайшая к телу каждый кадр (фикс
    ///    «неуязвимого толстяка»: тело перекрывает линию — цель валидна);
    ///  - смерть: падение НАЗАД + лёжка ровно 1.0 с, потом возврат в пул;
    ///    направление падения и прогресс — для анимационного слоя
    ///    (DeathFallProgress, событие Died).
    ///
    /// Особые типы: Прыгун — цикл присед (уязвим) → прыжок (IsAirborne);
    /// Сонник — рывок ≥2.4 м/с у рубежа; Метатель — останавливается на
    /// дистанции 9 и бросает (цикл 1.05 с, release 0.53 с); Гудок — крик
    /// ускоряет соседей ×1.5 на 4 с; Гигант — числа ZDEF (удар 16, цикл 1.1 с),
    /// бросок машины живёт в Bosses.GiantZombie (см. README модуля).
    /// Безрукие при спавне: 20% без одной руки, 10% без обеих (HP ×0.5,
    /// урон ×0.7/×0.4; у Ползуна «без двух»→«без одной», у Метателя при
    /// «без двух» урон ×0.7 — фикс специалиста по зомби).
    ///
    /// Префаб: нужен Collider (снаряды Weapons бьют Physics-рейкастами и
    /// ищут IWeaponTarget через GetComponentInParent) и StatusEffects.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [RequireComponent(typeof(StatusEffects))]
    public sealed class ZombieAgent : MonoBehaviour,
        IZombieAgent, IZombieTarget, IWeaponTarget, IPoolable
    {
        private enum State { Inactive, Advancing, Chasing, Holding, Dying }

        [Header("Назначает EntitySpawner при спавне")]
        public IHeroParty Party;
        public Core.LaneSystem Lanes;

        /// <summary>Ключ пула в PoolManager; ставит EntitySpawner до Activate.</summary>
        public string PoolKey { get; set; }

        /// <summary>Смерть наступила (начало падения назад). Аргумент — этот агент.</summary>
        public event Action<ZombieAgent> Died;
        /// <summary>Труп отлежал 1.0 с и готов к возврату в пул. Аргумент — этот агент.</summary>
        public event Action<ZombieAgent> Despawned;

        // ---- IZombieAgent / IDamageable (Entities) ----
        public CoreKind Kind { get; private set; }
        public float WorldX { get { return transform.position.x; } }

        // ---- Общее состояние ----
        public float CurrentHp { get; private set; }
        public float MaxHp { get; private set; }
        public bool IsAlive { get; private set; }
        public Vector3 Position { get { return transform.position; } }
        public Transform Transform { get { return transform; } }

        private int _spawnLane;
        private State _state = State.Inactive;
        private float _baseSpeed;
        private float _individualFactor = 1f;
        private int _missingArms;
        private StatusEffects _fx;

        // Статусы из HitContext (канонический стек): StatusEffects покрывает
        // горение/яд/крио/цепь/сеть боя, здесь — обобщённые таймеры Weapons.
        private float _slowT, _slowPct;
        private float _freezeT, _immobilizeT, _staggerT;
        private float _burnT, _burnDps, _poisonT, _poisonDps;
        private float _buffT; // ускорение от Гудка
        private float _pullT, _pullDuration, _pullMax;
        private Vector3 _pullFrom, _pullTo;

        // Погоня/атака.
        private float _lateralVel;
        private float _attackT = -1f;
        private bool _struck;

        // Особые типы.
        private float _jumperCycleT;
        private bool _sleeperLunged;
        private float _sleeperLungeT;
        private float _throwCycleT = -1f;
        private bool _throwReleased;
        private float _honkCooldownT;
        private float _honkBuffAt = -1f;

        // Смерть.
        private float _deathT;

        /// <summary>0..1 прогресс падения назад для анимационного слоя; -1 — не умирает.</summary>
        public float DeathFallProgress { get; private set; }
        /// <summary>Число отсутствующих рук особи (0/1/2) — для модели/анимации.</summary>
        public int MissingArms { get { return _missingArms; } }

        public int Lane
        {
            get
            {
                // Фикс inLane: в погоне линия — ближайшая к ТЕЛУ, каждый кадр.
                if (_state == State.Chasing && Lanes != null)
                    return Lanes.NearestLane(transform.position.x);
                return _spawnLane;
            }
        }

        public float BodyRadius { get { return ZombieStats.BodyRadius(Kind); } }
        public bool IsAdvancing { get { return IsAlive && _state == State.Advancing; } }
        public bool IsChasing { get { return IsAlive && _state == State.Chasing; } }
        public bool IsBossLike { get { return Kind == CoreKind.Giant; } }
        public bool IsFatty { get { return Kind == CoreKind.Fatty; } }
        public bool IsBoss { get { return false; } } // IWeaponTarget: боссы — отдельный модуль
        public bool IsGiant { get { return Kind == CoreKind.Giant; } }
        public bool IsAirborne
        {
            get
            {
                // Прыгун неуязвим для гарпуна/сети только в фазе прыжка.
                return Kind == CoreKind.Jumper && IsAlive
                    && _jumperCycleT >= 0.4f && _jumperCycleT < 0.95f;
            }
        }

        private void Awake()
        {
            _fx = GetComponent<StatusEffects>();
            _fx.Owner = this;
            DeathFallProgress = -1f;
        }

        // ------------------------------------------------------------------
        // Активация / пул
        // ------------------------------------------------------------------
        public void Activate(CoreKind kind, int lane, float hp, float speed)
        {
            Kind = kind;
            _spawnLane = lane;
            _missingArms = RollMissingArms(kind);
            // HP безруких ×0.5 (difficulty-spec §0); RunDirector применил множитель
            // типа из ZDEF (ZombieStats.HpMultiplier) — здесь тип повторно НЕ трогаем.
            MaxHp = CurrentHp = _missingArms > 0 ? hp * 0.5f : hp;
            _baseSpeed = speed;
            _individualFactor = UnityEngine.Random.Range(0.9f, 1.1f);
            IsAlive = true;
            _state = State.Advancing;
            DeathFallProgress = -1f;
            _deathT = 0f;
            _lateralVel = 0f;
            _attackT = -1f;
            _jumperCycleT = 0f;
            _sleeperLunged = false;
            _sleeperLungeT = 0f;
            _throwCycleT = -1f;
            _honkCooldownT = UnityEngine.Random.Range(2f, 5f);
            _honkBuffAt = -1f;
            ResetStatuses();
            if (_fx != null) _fx.ResetAll();

            Vector3 spawn = Lanes != null
                ? Lanes.SpawnPoint(lane)
                : new Vector3(CombatConfig.LanesX[Mathf.Clamp(lane, 0, 2)], 0f, CombatConfig.SpawnZ);
            transform.position = spawn;
            transform.rotation = Quaternion.identity; // лицо +Z, к герою
            TargetRegistry.Register(this);
        }

        public void Deactivate()
        {
            if (_state == State.Inactive) return;
            _state = State.Inactive;
            IsAlive = false;
            TargetRegistry.Unregister(this);
            Action<ZombieAgent> h = Despawned;
            if (h != null) h(this); // EntitySpawner вернёт объект в пул
        }

        void IPoolable.OnTakenFromPool() { }
        void IPoolable.OnReturnedToPool()
        {
            _state = State.Inactive;
            IsAlive = false;
            TargetRegistry.Unregister(this);
        }

        private static int RollMissingArms(CoreKind kind)
        {
            float roll = UnityEngine.Random.value;
            int missing = roll < 0.20f ? 1 : (roll < 0.30f ? 2 : 0);
            if (kind == CoreKind.Crawler && missing == 2) missing = 1; // у Ползуна «без двух» → «без одной»
            return missing;
        }

        private void ResetStatuses()
        {
            _slowT = _freezeT = _immobilizeT = _staggerT = 0f;
            _slowPct = 0f;
            _burnT = _poisonT = 0f;
            _buffT = 0f;
            _pullT = 0f;
        }

        // ------------------------------------------------------------------
        // Урон: три входа — один путь
        // ------------------------------------------------------------------
        float IDamageable.ApplyDamage(float amount, DamageInfo info)
        {
            return ApplyDamageInternal(amount);
        }

        /// <summary>Точка прицеливания для оружия/камеры (канонический IDamageable).</summary>
        public Transform AimPoint { get { return transform; } }

        /// <summary>Короткая форма урона (боссы/зоны/обломки) — тот же внутренний путь.</summary>
        public void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            ApplyDamageInternal(amount);
        }

        bool IZombieTarget.ApplyDamage(float amount, DamageKind kind)
        {
            ApplyDamageInternal(amount);
            return !IsAlive && _state == State.Dying;
        }

        public void ReceiveHit(in HitContext hit)
        {
            if (!IsAlive) return;

            if (hit.Damage > 0f)
                ApplyDamageInternal(hit.Damage);
            if (!IsAlive) return; // умер от прямого урона — контроль не нужен

            if (hit.BurnDps > 0f && hit.BurnDuration > 0f) { _burnDps = hit.BurnDps; _burnT = hit.BurnDuration; }
            if (hit.PoisonDps > 0f && hit.PoisonDuration > 0f) { _poisonDps = hit.PoisonDps; _poisonT = hit.PoisonDuration; }

            if (hit.SlowDuration > 0f && hit.SlowPercent > _slowPct)
            {
                _slowPct = hit.SlowPercent;
                _slowT = hit.SlowDuration;
            }
            if (hit.SlowDuration > 0f && hit.SlowPercent == _slowPct)
                _slowT = Mathf.Max(_slowT, hit.SlowDuration);

            if (hit.FreezeDuration > 0f)
            {
                // Гигант: заморозка капится 0.35 с (спека специалиста по зомби).
                _freezeT = Mathf.Max(_freezeT, IsGiant ? Mathf.Min(hit.FreezeDuration, 0.35f) : hit.FreezeDuration);
            }
            if (hit.ImmobilizeDuration > 0f)
            {
                if (IsBossLike)
                {
                    // Боссоподобным сеть даёт только замедление 50% (страховка:
                    // NetEffect это уже делает сам, здесь — на случай прямых вызовов).
                    if (0.5f >= _slowPct) { _slowPct = 0.5f; _slowT = Mathf.Max(_slowT, hit.ImmobilizeDuration); }
                }
                else
                {
                    _immobilizeT = Mathf.Max(_immobilizeT, hit.ImmobilizeDuration);
                }
            }
            if (hit.StaggerDuration > 0f)
                _staggerT = Mathf.Max(_staggerT, hit.StaggerDuration);

            if (hit.KnockbackDistance > 0f && !IsBossLike)
                ApplyKnockbackVector(hit.KnockbackDirection, hit.KnockbackDistance);

            if (hit.HasPull && !IsBossLike)
            {
                _pullFrom = transform.position;
                _pullTo = hit.PullTo;
                _pullDuration = Mathf.Max(0.01f, hit.PullDuration);
                _pullT = _pullDuration;
                _pullMax = hit.PullMaxDistance;
            }
        }

        private float ApplyDamageInternal(float amount)
        {
            if (!IsAlive || amount <= 0f) return 0f;
            float absorbed = Mathf.Min(amount, CurrentHp);
            CurrentHp -= amount;
            if (CurrentHp <= 0f)
            {
                CurrentHp = 0f;
                Die();
            }
            return absorbed;
        }

        private void Die()
        {
            IsAlive = false;
            _state = State.Dying;
            _deathT = 0f;
            DeathFallProgress = 0f;
            // Труп не цель: снимаем из реестра сразу (добивание/реанимация —
            // модуль боссов через свои IZombieCorpse, не через реестр оружия).
            TargetRegistry.Unregister(this);
            Action<ZombieAgent> h = Died;
            if (h != null) h(this);
        }

        public void ApplyKnockback(float distance)
        {
            // Combat-контракт: отброс назад, к спавну (−z мира для зомби).
            if (!IsAlive || IsBossLike) return;
            Vector3 pos = transform.position;
            pos.z = Mathf.Max(CombatConfig.SpawnZ, pos.z - distance);
            transform.position = pos;
        }

        private void ApplyKnockbackVector(Vector3 direction, float distance)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) { ApplyKnockback(distance); return; }
            Vector3 pos = transform.position + direction.normalized * distance;
            pos.x = Mathf.Clamp(pos.x, -CombatConfig.FieldHalfWidth, CombatConfig.FieldHalfWidth);
            pos.z = Mathf.Clamp(pos.z, CombatConfig.SpawnZ, CombatConfig.HeroZ);
            transform.position = pos;
        }

        /// <summary>Ускорение от крика Гудка: ×1.5 на 4 с (knowledge-base §3).</summary>
        public void ApplyHonkerBuff()
        {
            if (IsAlive) _buffT = Mathf.Max(_buffT, 4f);
        }

        // ------------------------------------------------------------------
        // Тик
        // ------------------------------------------------------------------
        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_state == State.Dying)
            {
                _deathT += dt;
                DeathFallProgress = Mathf.Clamp01(_deathT / 0.35f); // падение назад ~0.35 с, дальше лёжка
                if (_deathT >= 1.0f) Deactivate(); // лёжка ровно 1.0 с от смерти
                return;
            }
            if (!IsAlive || _state == State.Inactive) return;

            TickStatuses(dt);
            if (!IsAlive) return; // мог умереть от ДоТ в TickStatuses

            bool stopped = IsStopped();
            float speedMul = EffectiveSpeedMultiplier();

            if (_pullT > 0f)
            {
                TickPull(dt);
                return; // стяжка сети в этом кадре важнее ходьбы
            }

            switch (Kind)
            {
                case CoreKind.Thrower:
                    TickThrower(dt, stopped, speedMul);
                    break;
                default:
                    TickAdvanceOrChase(dt, stopped, speedMul);
                    break;
            }

            if (Kind == CoreKind.Honker) TickHonker(dt);
        }

        private bool IsStopped()
        {
            if (_freezeT > 0f || _immobilizeT > 0f || _staggerT > 0f) return true;
            return _fx != null && _fx.IsStopped;
        }

        private float EffectiveSpeedMultiplier()
        {
            float m = _fx != null ? _fx.SpeedMultiplier : 1f;
            if (_slowT > 0f) m *= 1f - Mathf.Clamp01(_slowPct);
            if (_buffT > 0f) m *= 1.5f;
            if (IsStopped()) m = 0f;
            return m;
        }

        private void TickStatuses(float dt)
        {
            if (_burnT > 0f) { _burnT -= dt; ApplyDamageInternal(_burnDps * dt); if (!IsAlive) return; }
            if (_poisonT > 0f) { _poisonT -= dt; ApplyDamageInternal(_poisonDps * dt); if (!IsAlive) return; }
            if (_slowT > 0f) { _slowT -= dt; if (_slowT <= 0f) _slowPct = 0f; }
            if (_freezeT > 0f) _freezeT -= dt;
            if (_immobilizeT > 0f) _immobilizeT -= dt;
            if (_staggerT > 0f) _staggerT -= dt;
            if (_buffT > 0f) _buffT -= dt;
        }

        private void TickPull(float dt)
        {
            _pullT -= dt;
            float k = 1f - Mathf.Clamp01(_pullT / _pullDuration);
            Vector3 target = Vector3.Lerp(_pullFrom, _pullTo, k);
            if (_pullMax > 0f)
            {
                Vector3 delta = target - _pullFrom;
                delta.y = 0f;
                if (delta.magnitude > _pullMax)
                    target = _pullFrom + delta.normalized * _pullMax;
            }
            target.y = transform.position.y;
            transform.position = target;
        }

        private float KindSpeed(float speedMul)
        {
            if (Kind == CoreKind.Giant)
            {
                // Гигант: скорость АБСОЛЮТНАЯ — RunDirector передал 0.50 м/с
                // «с машиной» (спека специалиста по зомби, как в Bosses.GiantZombie).
                // Ни кривая толпы, ни ×0.82, ни индивидуальный разброс на него
                // не действуют; действуют только статусные модификаторы speedMul.
                return _baseSpeed * speedMul;
            }
            // Толпа: база кривой × тип (ZDEF) × ГЛОБАЛЬНЫЙ 0.82 (difficulty-spec §0:
            // фактическая скорость особи = база × тип × 0.82 × rand(0.9–1.1)) × разброс.
            // Коэффициент 0.82 раньше жил только в неиспользуемом Combat-пути —
            // толпа была на ~22% быстрее расчётной модели (аудит баланса §2.3).
            return _baseSpeed * ZombieStats.SpeedMultiplier(Kind)
                   * CombatConfig.ZombieSpeedGlobalFactor
                   * _individualFactor * speedMul;
        }

        private void TickAdvanceOrChase(float dt, bool stopped, float speedMul)
        {
            Vector3 pos = transform.position;
            float heroZ = Lanes != null ? HeroLineZ() : CombatConfig.HeroZ;
            Transform hero = Party != null ? Party.HeroTransform : null;
            float heroX = hero != null ? hero.position.x : pos.x;

            if (_state == State.Advancing)
            {
                float speed = KindSpeed(speedMul);
                if (Kind == CoreKind.Jumper) speed = JumperSpeed(speed, dt, stopped);
                if (Kind == CoreKind.Sleeper) speed = SleeperSpeed(speed, pos.z, heroZ);
                if (!stopped)
                    pos.z += speed * dt;
                transform.position = pos;

                // Переход в погоню: дошёл до линии героя.
                if (pos.z >= heroZ - CombatConfig.AttackRange - BodyRadius)
                {
                    _state = State.Chasing;
                    _attackT = -1f;
                }
                return;
            }

            // ---- Погоня: плавное перестроение к герою + цикл атаки ----
            float dx = heroX - pos.x;
            float maxLatSpeed = Kind == CoreKind.Fatty
                ? CombatConfig.FattyChaseLateralSpeed
                : KindSpeed(1f);
            float desired = stopped ? 0f : Mathf.Clamp(dx, -maxLatSpeed, maxLatSpeed);
            float maxDelta = CombatConfig.ChaseMaxLateralAccel * dt;
            _lateralVel = Mathf.Clamp(desired, _lateralVel - maxDelta, _lateralVel + maxDelta);
            pos.x += _lateralVel * speedMul * dt;
            pos.x = Mathf.Clamp(pos.x, -CombatConfig.FieldHalfWidth, CombatConfig.FieldHalfWidth);

            if (Mathf.Abs(dx) > 0.05f)
            {
                float targetYaw = Mathf.Clamp(dx * 0.5f, -0.6f, 0.6f);
                float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y,
                    targetYaw * Mathf.Rad2Deg,
                    CombatConfig.ChaseMaxTurnRate * Mathf.Rad2Deg * dt);
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            float dz = heroZ - pos.z;
            if (dz > CombatConfig.AttackRange && !stopped)
            {
                float fwd = KindSpeed(speedMul);
                pos.z += Mathf.Min(fwd * dt, dz - CombatConfig.AttackRange);
            }
            transform.position = pos;

            float distToHero = Mathf.Sqrt(dx * dx + dz * dz);
            if (distToHero <= CombatConfig.AttackRange + 0.35f && !stopped)
            {
                if (_attackT < 0f) { _attackT = 0f; _struck = false; }
                _attackT += dt;
                if (!_struck && _attackT >= ZombieStats.StrikeMoment(Kind))
                {
                    _struck = true;
                    float dmg = ZombieStats.StrikeDamage(Kind) * StrikeDamageScale();
                    if (Party != null) Party.ResolveZombieStrike(this, dmg);
                }
                if (_attackT >= ZombieStats.AttackCycleDuration(Kind))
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

        private float HeroLineZ()
        {
            // HeroZ конфига линий: LaneSystem.HeroPoint(0).z.
            return Lanes.HeroPoint(0).z;
        }

        private float StrikeDamageScale()
        {
            if (_missingArms <= 0) return 1f;
            // Фикс специалиста: у Метателя при «без двух» урон ×0.7, не ×0.4.
            if (Kind == CoreKind.Thrower && _missingArms == 2) return 0.7f;
            return ZombieStats.ArmlessDamageMultiplier(_missingArms);
        }

        private float JumperSpeed(float speed, float dt, bool stopped)
        {
            if (stopped) return 0f;
            _jumperCycleT += dt;
            float t = _jumperCycleT % 1.75f;
            _jumperCycleT = t;
            if (t < 0.4f) return speed * 0.3f;   // присед-телеграф: уязвим
            if (t < 0.95f) return speed * 2.2f;  // прыжок 0.55 с: IsAirborne
            return speed;                        // шаг между прыжками
        }

        private float SleeperSpeed(float speed, float posZ, float heroZ)
        {
            // Рывок: однократно, когда до рубежа ≤5; скорость рывка ≥2.4 м/с,
            // длительность рывка 0.9 с (ASSUMPTION: спека фиксирует только скорость).
            if (!_sleeperLunged && heroZ - posZ <= 5f)
            {
                _sleeperLunged = true;
                _sleeperLungeT = 0.9f;
            }
            if (_sleeperLungeT > 0f)
            {
                _sleeperLungeT -= Time.deltaTime;
                return Mathf.Max(speed, 2.4f);
            }
            return speed;
        }

        private void TickThrower(float dt, bool stopped, float speedMul)
        {
            Vector3 pos = transform.position;
            float heroZ = Lanes != null ? HeroLineZ() : CombatConfig.HeroZ;
            const float throwRange = 9f;

            if (_state == State.Advancing && pos.z < heroZ - throwRange)
            {
                if (!stopped) pos.z += KindSpeed(speedMul) * dt;
                transform.position = pos;
                if (pos.z >= heroZ - throwRange) _state = State.Holding;
                return;
            }
            _state = State.Holding;

            // Цикл броска 1.05 с, release на 0.53 с (knowledge-base §3).
            if (stopped) return;
            if (_throwCycleT < 0f) { _throwCycleT = 0f; _throwReleased = false; }
            _throwCycleT += dt;
            if (!_throwReleased && _throwCycleT >= 0.53f)
            {
                _throwReleased = true;
                float dmg = ZombieStats.StrikeDamage(Kind) * StrikeDamageScale();
                if (Party != null) Party.ResolveZombieStrike(this, dmg);
            }
            if (_throwCycleT >= 1.05f) { _throwCycleT = 0f; _throwReleased = false; }
        }

        private void TickHonker(float dt)
        {
            // Крик: цикл 1.3 с; ускорение соседей срабатывает в начале фазы
            // крика (0.35 с от старта). Кулдаун между криками — ASSUMPTION 6 с.
            if (_honkBuffAt >= 0f)
            {
                _honkBuffAt -= dt;
                if (_honkBuffAt < 0f)
                {
                    for (int i = 0; i < TargetRegistry.All.Count; i++)
                    {
                        ZombieAgent other = TargetRegistry.All[i] as ZombieAgent;
                        if (other == null || other == this || !other.IsAlive) continue;
                        Vector3 d = other.Position - Position;
                        d.y = 0f;
                        if (d.sqrMagnitude <= 16f) other.ApplyHonkerBuff(); // R4
                    }
                }
                return;
            }
            _honkCooldownT -= dt;
            if (_honkCooldownT <= 0f)
            {
                _honkCooldownT = 6f;
                _honkBuffAt = 0.35f;
            }
        }
    }
}
