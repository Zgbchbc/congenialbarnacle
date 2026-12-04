using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Стрельба одного стрелка (герой или помощник) в Unity.
    /// Игрок только целится — огонь, перезарядка и подствольник «Ключа»
    /// автоматические (железное правило №3, balance-spec §0.1).
    /// У каждого стрелка свой WeaponInstance: помощники перезаряжаются
    /// и держат облака независимо от героя.
    ///
    /// Как подключить: повесить на героя/помощника, задать Muzzle (и Muzzle2
    /// для «Ключа»), префабы снаряда/облака/сети и стартовый WeaponData.
    /// Прицел — направление Muzzle.forward. Смену линии прицела сообщать
    /// через NotifyAimChanged() (сброс заряда «Иглы»).
    /// Получение ствола игрой: Equip(data) + WeaponCollection.RegisterCollected.
    /// </summary>
    public sealed class WeaponController : MonoBehaviour
    {
        [Header("Ссылки")]
        public Transform Muzzle;
        [Tooltip("Вторая точка выстрела: подствольник «Ключа» / второй револьвер")]
        public Transform Muzzle2;
        public WeaponProjectile ProjectilePrefab;
        public PekloCloud CloudPrefab;
        public NetEffect NetPrefab;
        [Tooltip("Маска попаданий: Enemy + World + ZoneBounds. Слой ZoneBounds обязателен — " +
                 "иначе снаряды не видят стену-разделитель и она не поглощает пули физически " +
                 "(решение Wright 2026-12-03 22:17, WeaponProjectile.Sweep). Префабы стрелков " +
                 "при назначении обязаны держать тот же набор.")]
        public LayerMask TargetMask = DefaultTargetMask();

        [Header("Состояние")]
        public WeaponData StartWeapon;
        [Tooltip("Бонус скорости атаки от ворот/панели: масштабирует темп и перезарядку")]
        public float AttackSpeedMultiplier = 1f;
        [Tooltip("Бонус урона от ворот/панели (кап ×3 — на стороне игры)")]
        public float DamageMultiplier = 1f;
        [Tooltip("Авто-огонь: ствол стреляет сам, пока есть состояние боя")]
        public bool AutoFire = true;
        [Tooltip("Ствол принадлежит герою (ставит HeroAgent). Колонну/ворота по дизайну v2 поражает только герой — см. IHeroOnlyTarget")]
        public bool IsHeroOwned;
        [Tooltip("Джиттер интервалов стрельбы ПОМОЩНИКОВ ±8% (animation-spec §11 п.4): " +
                 "моменты выстрелов отряда не слипаются в синхронный хор. Средний темп и DPS " +
                 "не меняются (множитель с матожиданием 1 из хэша особи). У героя всегда 0 эффекта. 0 = выкл.")]
        public float HelperIntervalJitter = 0.08f;

        public WeaponInstance Instance { get; private set; }
        public WeaponData CurrentWeapon => Instance != null ? Instance.Data : null;
        public Vector3 MuzzlePosition => Muzzle != null ? Muzzle.position : transform.position;

        public event Action<WeaponData> OnEquipped;
        public event Action OnShotFired;
        public event Action OnReloadStarted;
        /// <summary>Автозалп подствольника «Ключа» состоялся (визуальный слой:
        /// выброс гильзы 12 кал. через CasingEjector).</summary>
        public event Action OnSubBarrelFired;
        /// <summary>Тик потока («Факел»/«Ржавчина»): origin, направление, ЧЕСТНАЯ дальность
        /// струи (MaxRange: 14 / 11). Визуальный слой рисует струю ровно до этой границы
        /// с затуханием — игрок видит, где оружие перестаёт доставать (отчёт игрока §3.2).
        /// Урон и так обрезан честно: QueryRadius(MaxRange) + RangeFactor → 0 на границе.</summary>
        public event Action<Vector3, Vector3, float> OnStreamTick;
        /// <summary>Визуал луча «Иглы»: от дула до конца линии (1 переиспользуемый меш — на стороне визуала).</summary>
        public event Action<Vector3, Vector3> OnBeamFired;
        /// <summary>Телеграф «Ступы»: точка и радиус полного урона за TelegraphTime до удара.</summary>
        public event Action<Vector3, float, float> OnMortarTelegraph;

        private float _fireTimer;
        private float _streamTickTimer;

        // Счётчик снарядов для трассеров (WeaponData.TracerEveryN):
        // каждый N-й снаряд стрелка получает след. Сбрасывается при смене ствола.
        private int _tracerCounter;

        // Джиттер интервалов помощников: seed особи (как у ShooterPoseDriver —
        // PoseMath.Hash01 от instance id) и порядковый номер выстрела.
        private int _jitterSeed;
        private int _shotIndex;

        // v3: источник прицела стрелка (HelperAimBrain у помощников; у героя
        // нет — его направление задаёт разворот корпуса, Muzzle.forward).
        // Кешируется в Awake, лениво доподхватывается в FireOnce: мозг
        // помощнику навешивает SquadCoordinator уже после Awake.
        private IAimSource _aimSource;

        // Пулы: снаряды, облака «Пекла», сети (по одному переиспользуемому на стрелка хватает, пул — с запасом).
        private readonly Queue<WeaponProjectile> _projectilePool = new Queue<WeaponProjectile>();
        private readonly Queue<PekloCloud> _cloudPool = new Queue<PekloCloud>();
        private readonly Queue<NetEffect> _netPool = new Queue<NetEffect>();

        // Ожидающие удары «Ступы» (мина уже в воздухе, телеграф идёт).
        private struct PendingMortar
        {
            public Vector3 Point;
            public float Timer;
            public WeaponData Data; // данные «Ступы» на момент выстрела (ствол могли сменить)
        }
        private readonly List<PendingMortar> _pendingMortars = new List<PendingMortar>();
        private readonly List<IWeaponTarget> _queryBuffer = new List<IWeaponTarget>(32);

        private WeaponFireContext FireContext => new WeaponFireContext
        {
            DamageMultiplier = DamageMultiplier,
            Shooter = this
        };

        /// <summary>Маска попаданий по умолчанию: Enemy + World + ZoneBounds —
        /// ровно цели геймплея и физический поглотитель зоны; лишние слои
        /// (Default/UI/стрелки) снаряды не бьют. Слои заведены в TagManager
        /// сборщиком сцены (8/9/10); если в проекте их нет (GetMask == 0) —
        /// фолбэк ~0: лучше прежнее поведение, чем глухие снаряды.</summary>
        private static LayerMask DefaultTargetMask()
        {
            int mask = LayerMask.GetMask("Enemy", "World", "ZoneBounds");
            return mask != 0 ? (LayerMask)mask : ~0;
        }

        private void Awake()
        {
            _aimSource = GetComponent<IAimSource>();
            _jitterSeed = GetInstanceID();
            Instance = new WeaponInstance();
            if (StartWeapon != null)
                Equip(StartWeapon);
        }

        /// <summary>Интервал до следующего выстрела с джиттером помощника:
        /// nominal × (1 + (2·hash − 1) · ±8%), hash — детерминированный из
        /// seed особи и номера выстрела (PoseMath.Hash01, как индивидуальность
        /// поз в ShooterPoseDriver). Среднее множителя = 1: средний темп,
        /// расход магазина и DPS ствола не меняются — сдвигаются только
        /// моменты выстрелов. Герой (IsHeroOwned) стреляет строго по номиналу.</summary>
        private float NextShotInterval(float nominal)
        {
            if (IsHeroOwned || HelperIntervalJitter <= 0f)
                return nominal;
            float h = LastFrontier.Animation.PoseMath.Hash01(_jitterSeed + 53 + _shotIndex * 131);
            _shotIndex++;
            return nominal * (1f + (h * 2f - 1f) * HelperIntervalJitter);
        }

        /// <summary>Выдать ствол стрелку. Коллекцию забега ведёт игра через WeaponCollection.</summary>
        public void Equip(WeaponData data)
        {
            if (data == null) return;
            // Живое облако прежнего «Пекла» не должно пережить смену ствола.
            if (Instance.ActiveCloud != null)
            {
                PekloCloud cloud = Instance.ActiveCloud;
                Instance.ActiveCloud = null;
                cloud.ForceClear();
                ReleaseCloud(cloud);
            }
            Instance.Equip(data);
            _fireTimer = 0f;
            _streamTickTimer = 0f;
            _tracerCounter = 0;
            OnEquipped?.Invoke(data);
        }

        /// <summary>Смена линии прицела: заряд «Иглы» сгорает (balance-spec §2.16).</summary>
        public void NotifyAimChanged() => Instance.NotifyAimChanged();

        private void Update()
        {
            if (Instance.Data == null) return;
            float dt = Time.deltaTime;
            Instance.Tick(dt, AttackSpeedMultiplier);
            TickMortars(dt);

            if (!AutoFire)
                return;

            bool wasReloading = Instance.IsReloading;

            switch (Instance.Data.Mechanic)
            {
                case WeaponMechanic.Stream:
                    TickStream(dt);
                    break;
                case WeaponMechanic.Beam:
                    TickBeam(dt);
                    break;
                default:
                    TickProjectileWeapon(dt);
                    break;
            }

            if (!wasReloading && Instance.IsReloading)
                OnReloadStarted?.Invoke();
        }

        // ------------------------------------------------------------------
        // Обычные стволы: темп, магазин, автоматическая перезарядка
        // ------------------------------------------------------------------
        private void TickProjectileWeapon(float dt)
        {
            if (!Instance.CanFire) return;
            _fireTimer -= dt;
            float interval = 1f / (Instance.Data.FireRate * Mathf.Max(0.01f, AttackSpeedMultiplier));
            if (_fireTimer > 0f) return;
            _fireTimer = Mathf.Max(_fireTimer + NextShotInterval(interval), 0f);

            FireOnce();
        }

        private void FireOnce()
        {
            WeaponData data = Instance.Data;

            if (data.Mechanic == WeaponMechanic.Mortar)
            {
                FireMortar();
                Instance.ConsumeAmmo(1);
                OnShotFired?.Invoke();
                return;
            }

            if (data.Mechanic == WeaponMechanic.Thermobaric && Instance.HasLiveCloud)
            {
                // Второй выстрел «Пекла» — подрыв живого облака, снаряд не летит.
                PekloCloud cloud = Instance.ActiveCloud;
                Instance.ActiveCloud = null;
                cloud.Detonate(FireContext);
                ReleaseCloud(cloud);
                Instance.ConsumeAmmo(1);
                OnShotFired?.Invoke();
                return;
            }

            Vector3 origin = MuzzlePosition;
            Vector3 dir = Muzzle != null ? Muzzle.forward : transform.forward;

            // v3 snapshot: если у стрелка есть IAimSource — направление
            // берётся из него РОВНО ОДИН запрос на выстрел (все снаряды
            // выстрела делят это направление). false = в этом тике не
            // стрелять: выстрел пропущен, боеприпас не тратится.
            bool hasAimDir = false;
            if (_aimSource == null) _aimSource = GetComponent<IAimSource>();
            if (_aimSource != null)
            {
                if (!_aimSource.TryGetShotDirection(origin, out Vector3 aimDir))
                    return;
                dir = aimDir;
                hasAimDir = true;
            }
            // Угловой разброс ствола поверх направления (замена кубика
            // промаха при CombatConfig.UseAngularSpread; 0 = без разброса).
            dir = ApplyBarrelSpread(dir, data.SpreadAngleDeg);

            if (data.Falloff == FalloffProfile.Pellet)
            {
                // «Гром»: весь патрон (9 дробин) веером; сколько реально попадёт —
                // решит зона дистанции при попадании (см. WeaponProjectile).
                for (int i = 0; i < data.PelletCountNear; i++)
                {
                    WeaponProjectile p = GetProjectile();
                    p.Launch(data, Instance, FireContext, this, origin,
                        SpreadDirection(dir, 0.06f), pelletIndex: i);
                }
            }
            else
            {
                for (int i = 0; i < Mathf.Max(1, data.ProjectilesPerShot); i++)
                {
                    // Револьверы: второй ствол — из Muzzle2, если задан.
                    Transform muzzle = (i == 1 && Muzzle2 != null) ? Muzzle2 : Muzzle;
                    WeaponProjectile p = GetProjectile();
                    // Трассер: каждый N-й снаряд стрелка (визуал, на полёт не влияет).
                    bool tracerShot = data.TracerEveryN > 0
                        && (++_tracerCounter % data.TracerEveryN == 0);
                    p.Launch(data, Instance, FireContext, this,
                        muzzle != null ? muzzle.position : origin,
                        // С IAimSource все снаряды выстрела летят по одному
                        // snapshot-направлению; без него — как раньше, по
                        // forward своего дула.
                        hasAimDir ? dir : (muzzle != null ? muzzle.forward : dir),
                        tracerShot: tracerShot);
                }
            }

            Instance.ConsumeAmmo(Mathf.Max(1, data.ProjectilesPerShot));
            OnShotFired?.Invoke();

            // «Ключ»: подствольник срабатывает САМ одновременно с выстрелом
            // основного контура, если цель в ближней зоне и есть заряд.
            if (data.Mechanic == WeaponMechanic.DualContour)
                TryFireSubBarrel(dir);
        }

        private void TryFireSubBarrel(Vector3 dir)
        {
            WeaponData data = Instance.Data;
            if (Instance.SubCharges <= 0 || Muzzle2 == null) return;

            // Условие автозалпа: цель прицела в ближней зоне (≤8 юнитов).
            if (!Physics.Raycast(Muzzle2.position, dir, out RaycastHit hit,
                    data.SubTriggerRange, TargetMask, QueryTriggerInteraction.Collide))
                return;
            var subTarget = hit.collider.GetComponentInParent<IWeaponTarget>();
            if (subTarget == null || !WeaponTargetRules.CanDamage(subTarget, this))
                return;
            if (!Instance.TryConsumeSubCharge())
                return;

            for (int i = 0; i < data.SubPellets; i++)
            {
                WeaponProjectile p = GetProjectile();
                p.Launch(data, Instance, FireContext, this, Muzzle2.position,
                    SpreadDirection(Muzzle2.forward, 0.09f),
                    pelletIndex: i, isSubBarrelPellet: true);
            }
            OnSubBarrelFired?.Invoke();
        }

        // ------------------------------------------------------------------
        // «Ступа»: удар по самой плотной группе, телеграф 0,8 с
        // ------------------------------------------------------------------
        private void FireMortar()
        {
            Vector3 point = FindDensestGroupPoint();
            _pendingMortars.Add(new PendingMortar
            {
                Point = point,
                Timer = Instance.Data.TelegraphTime,
                Data = Instance.Data
            });
            OnMortarTelegraph?.Invoke(point, Instance.Data.ExplosionFullRadius,
                Instance.Data.TelegraphTime);
        }

        private Vector3 FindDensestGroupPoint()
        {
            // Кандидаты — позиции живых целей; лучшая = с максимумом соседей
            // в радиусе полного урона. Миномёт бьёт вне линии прицела (§2.15).
            Vector3 best = MuzzlePosition + (Muzzle != null ? Muzzle.forward : transform.forward) * 10f;
            int bestCount = -1;
            for (int i = 0; i < TargetRegistry.All.Count; i++)
            {
                IWeaponTarget candidate = TargetRegistry.All[i];
                if (candidate == null || !candidate.IsAlive) continue;
                TargetRegistry.QueryRadius(candidate.Position,
                    Instance.Data.ExplosionFullRadius, _queryBuffer);
                if (_queryBuffer.Count > bestCount)
                {
                    bestCount = _queryBuffer.Count;
                    best = candidate.Position;
                }
            }
            best.y = 0f;
            return best;
        }

        private void TickMortars(float dt)
        {
            for (int i = _pendingMortars.Count - 1; i >= 0; i--)
            {
                PendingMortar m = _pendingMortars[i];
                m.Timer -= dt;
                if (m.Timer > 0f)
                {
                    _pendingMortars[i] = m;
                    continue;
                }
                _pendingMortars.RemoveAt(i);
                ExplosionUtility.Explode(m.Point, m.Data.ExplosionDamage,
                    m.Data.ExplosionFullRadius, m.Data.ExplosionMaxRadius,
                    WeaponId.Stupa, FireContext);
            }
        }

        // ------------------------------------------------------------------
        // Потоки: «Факел» (10 тиков/с) и «Ржавчина» (5 тиков/с)
        // ------------------------------------------------------------------
        private void TickStream(float dt)
        {
            if (!Instance.CanFire) return;
            _streamTickTimer -= dt;
            float interval = 1f / (Instance.Data.FireRate * Mathf.Max(0.01f, AttackSpeedMultiplier));
            if (_streamTickTimer > 0f) return;
            _streamTickTimer = Mathf.Max(_streamTickTimer + NextShotInterval(interval), 0f);

            WeaponData data = Instance.Data;
            Vector3 origin = MuzzlePosition;
            Vector3 forward = Muzzle != null ? Muzzle.forward : transform.forward;

            OnStreamTick?.Invoke(origin, forward, data.MaxRange);
            TargetRegistry.QueryRadius(origin, data.MaxRange, _queryBuffer);
            for (int i = 0; i < _queryBuffer.Count; i++)
                ApplyStreamHit(_queryBuffer[i], data, origin, forward);

            // Интерактивы (колонна/ворота): в TargetRegistry не входят (см.
            // DestructibleRegistry), поток проверяет их тем же конусом отдельно.
            for (int i = 0; i < DestructibleRegistry.All.Count; i++)
            {
                IWeaponTarget t = DestructibleRegistry.All[i];
                if (t == null || !t.IsAlive) continue;
                if (!WeaponTargetRules.CanDamage(t, this)) continue;
                ApplyStreamHit(t, data, origin, forward);
            }

            Instance.ConsumeAmmo(1); // 1 тик = 1 единица запаса струи
            OnShotFired?.Invoke();
        }

        /// <summary>Один тик потока по одной цели: конус ~±20°, честная дальность, ДоТ в контексте.</summary>
        private void ApplyStreamHit(IWeaponTarget t, WeaponData data, Vector3 origin, Vector3 forward)
        {
            Vector3 to = t.Position - origin;
            float dist = to.magnitude;
            if (dist < 0.01f) return;
            // Конус струи ~±20°.
            if (Vector3.Dot(forward, to / dist) < 0.94f) return;
            float factor = DamageFalloff.RangeFactor(data, dist);
            if (factor <= 0f) return;

            bool crit = UnityEngine.Random.value < DamageFalloff.CritChance;
            float dmg = data.Damage * factor * DamageMultiplier;
            if (crit) dmg *= DamageFalloff.CritFactor;
            t.ReceiveHit(new HitContext
            {
                SourceWeapon = data.Id,
                Damage = dmg,
                IsCritical = crit,
                BurnDps = data.BurnDps,
                BurnDuration = data.BurnDuration,
                PoisonDps = data.PoisonDps,
                PoisonDuration = data.PoisonDuration
            });
        }

        // ------------------------------------------------------------------
        // «Игла»: импульсный луч сквозь линию, заряд и перегрев
        // ------------------------------------------------------------------
        private void TickBeam(float dt)
        {
            WeaponData data = Instance.Data;
            if (Instance.IsOverheated) return;

            _fireTimer -= dt;
            float interval = 1f / (data.FireRate * Mathf.Max(0.01f, AttackSpeedMultiplier));
            if (_fireTimer > 0f) return;
            _fireTimer = Mathf.Max(_fireTimer + NextShotInterval(interval), 0f);

            Vector3 origin = MuzzlePosition;
            Vector3 dir = Muzzle != null ? Muzzle.forward : transform.forward;

            // Удержание линии огнём растит заряд (+10%/с до +30%).
            Instance.AddCharge(interval);

            int count = Physics.RaycastNonAlloc(origin, dir, BeamBuffer,
                DamageFalloff.FieldLength, TargetMask, QueryTriggerInteraction.Collide);
            Vector3 beamEnd = origin + dir * DamageFalloff.FieldLength;

            // Попадания по возрастанию дистанции: луч пробивает всю линию.
            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                    if (BeamBuffer[j].distance < BeamBuffer[i].distance)
                        (BeamBuffer[i], BeamBuffer[j]) = (BeamBuffer[j], BeamBuffer[i]);
            }
            for (int i = 0; i < count; i++)
            {
                IWeaponTarget t = BeamBuffer[i].collider.GetComponentInParent<IWeaponTarget>();
                if (t == null || !t.IsAlive) continue;
                if (!WeaponTargetRules.CanDamage(t, this))
                {
                    // Луч помощника упирается в колонну/ворота, но урона не наносит (только герой).
                    beamEnd = BeamBuffer[i].point;
                    continue;
                }
                beamEnd = BeamBuffer[i].point;
                float dist = Vector3.Distance(origin, t.Position);
                DistanceZone zone = DamageFalloff.GetZone(dist);
                float dmg = data.Damage
                    * (1f + Instance.Charge)
                    * DamageFalloff.ZoneMultiplier(data.Falloff, zone)
                    * DamageMultiplier;
                bool crit = UnityEngine.Random.value < DamageFalloff.CritChance;
                if (crit) dmg *= DamageFalloff.CritFactor;
                t.ReceiveHit(HitContext.DamageOnly(data.Id, dmg, crit));
            }
            OnBeamFired?.Invoke(origin, beamEnd);

            // Перегрев: 6 с суммарного огня → остывание 2,0 с (= перезарядка) и сброс заряда.
            Instance.AddHeat(interval);
            OnShotFired?.Invoke();
        }

        private static readonly RaycastHit[] BeamBuffer = new RaycastHit[32];

        // ------------------------------------------------------------------
        // Эффекты из снарядов: сеть и облако (пулы на стрелка)
        // ------------------------------------------------------------------
        public void DeployNet(Vector3 center, WeaponData data, in WeaponFireContext ctx)
        {
            NetEffect net = GetNet();
            net.Deploy(center, data, ctx);
        }

        public void SpawnPekloCloud(Vector3 center, WeaponInstance ownerInstance)
        {
            PekloCloud cloud = GetCloud();
            cloud.Activate(center, Instance.Data);
            if (ownerInstance != null)
            {
                ownerInstance.ActiveCloud = cloud;
                cloud.OnExpired -= HandleCloudExpired;
                cloud.OnExpired += HandleCloudExpired;
            }
        }

        private void HandleCloudExpired(PekloCloud cloud)
        {
            if (Instance.ActiveCloud == cloud)
                Instance.ActiveCloud = null;
            ReleaseCloud(cloud);
        }

        // ------------------------------------------------------------------
        // Пулы
        // ------------------------------------------------------------------
        private WeaponProjectile GetProjectile()
        {
            while (_projectilePool.Count > 0)
            {
                WeaponProjectile p = _projectilePool.Dequeue();
                if (p != null) return p;
            }
            WeaponProjectile created = Instantiate(ProjectilePrefab, transform);
            created.gameObject.SetActive(false);
            return created;
        }

        public void ReleaseProjectile(WeaponProjectile p)
        {
            if (p != null)
                _projectilePool.Enqueue(p);
        }

        private PekloCloud GetCloud()
        {
            while (_cloudPool.Count > 0)
            {
                PekloCloud c = _cloudPool.Dequeue();
                if (c != null) return c;
            }
            PekloCloud created = Instantiate(CloudPrefab, transform);
            created.gameObject.SetActive(false);
            return created;
        }

        public void ReleaseCloud(PekloCloud c)
        {
            if (c != null)
                _cloudPool.Enqueue(c);
        }

        private NetEffect GetNet()
        {
            while (_netPool.Count > 0)
            {
                NetEffect n = _netPool.Dequeue();
                if (n != null) return n;
            }
            NetEffect created = Instantiate(NetPrefab, transform);
            created.Owner = this;
            created.gameObject.SetActive(false);
            return created;
        }

        public void ReleaseNet(NetEffect n)
        {
            if (n != null)
                _netPool.Enqueue(n);
        }

        /// <summary>v3: угловой разброс ствола (SpreadAngleDeg) — случайные
        /// повороты по yaw/pitch в пределах ±angleDeg поверх направления
        /// выстрела. Применяется один раз на выстрел, в момент выстрела.</summary>
        private static Vector3 ApplyBarrelSpread(Vector3 dir, float angleDeg)
        {
            if (angleDeg <= 0f || dir.sqrMagnitude < 0.5f) return dir;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            right = right.sqrMagnitude > 0.001f ? right.normalized : Vector3.right;
            Quaternion q = Quaternion.AngleAxis(UnityEngine.Random.Range(-angleDeg, angleDeg), Vector3.up)
                * Quaternion.AngleAxis(UnityEngine.Random.Range(-angleDeg, angleDeg), right);
            return (q * dir).normalized;
        }

        private static Vector3 SpreadDirection(Vector3 forward, float cone)
        {
            Vector3 dir = forward
                + Vector3.right * UnityEngine.Random.Range(-cone, cone)
                + Vector3.up * UnityEngine.Random.Range(-cone, cone);
            return dir.normalized;
        }
    }
}
