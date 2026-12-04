// ГИГАНТ — мини-элит обычной волны, НЕ босс: без арены, без фаз, без кнопки вызова.
// Спека: zombie-specialist-report-1 §2. Рост 2.05, HP ×30 обычного, скорость 0.50 м/с
// с машиной и 0.65 после броска. Несёт седан 4.5×1.75×1.45 над головой и ОДИН раз бросает
// его с дистанции 10–12 юнитов: телеграф 1.2 с (подъём 0.45 / замах 0.35 / бросок 0.25),
// полёт 0.85 с в позицию героя НА МОМЕНТ RELEASE, красная зона по контуру кузова на весь
// полёт, урон 45 герою, зомби в зоне гибнут, боссам/гигантам 60 без сдвига. Упавшая машина —
// обломок на 25 с: замедляет зомби на 20% в R1.5, снаряды НЕ блокирует.
// Сопротивления: «Якорь» не двигает (+50% урона по нему — флажок для оружейного кода),
// сеть — только замедление 50% на 1.0 с, заморозка 0.35 с вместо 0.7.
using System.Collections;
using LastFrontier.Entities;
using LastFrontier.UI;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Bosses
{
    [DisallowMultipleComponent]
    public class GiantZombie : MonoBehaviour, IZombieUnit, IWeaponTarget
    {
        [Header("Гигант (спека специалиста по зомби §2)")]
        public float HpMultiplier = 30f;
        public float SpeedWithCar = 0.50f;
        public float SpeedAfterThrow = 0.65f;
        public float ThrowTriggerDistance = 11f;     // бросок при дистанции 10–12 до рубежа
        public float TelegraphLiftSeconds = 0.45f;
        public float TelegraphSwingSeconds = 0.35f;
        public float ThrowReleaseSeconds = 0.40f;    // суммарный телеграф ровно 1.2 с (0.45+0.35+0.40; было 1.05 — аудит поведения Н-6)
        public float RecoverySeconds = 0.5f;
        public float FlightSeconds = 0.85f;
        public float CarDamageToPlayer = 45f;
        public float CarDamageToBosses = 60f;
        public float AttackCycleSeconds = 1.1f;
        public float AttackHitMoment = 0.50f;
        public int AttackHits = 2;                   // урон атаки ×2 обычного
        [Tooltip("Группа машины над головой (carG): origin — центр днища, y ≈ 2.35 при поднятых руках.")]
        public Transform CarGroup;
        [Tooltip("Префаб обломка машины (та же модель седана, состояние «битая»).")]
        public GameObject CarWreckPrefab;
        [Tooltip("Визуал красной зоны предупреждения по контуру кузова 4.5×1.75.")]
        public GameObject DangerZonePrefab;

        public IBossWorld World { get; private set; }
        public float MaxHp { get; private set; }
        public float Hp { get; private set; }
        public bool HasCar { get; private set; }
        public bool IsAlive => _alive;
        public bool IsBoss => false;
        public bool IsGiant => true;
        public int Lane { get; private set; }
        public Vector3 Position => transform.position;
        public Transform AimPoint => transform;

        /// <summary>Атака у рубежа идёт прямо сейчас (анимационному слою, GiantCarryDriver).</summary>
        public bool IsAttacking => _alive && _attacking;

        /// <summary>Фаза цикла атаки 0..1 (−1 — не атакует) — аналог ZombieAgent.AttackPhase01.
        /// Момент урона внутри фазы — AttackHitMoment / AttackCycleSeconds. Публикация фазы
        /// закрывает рассинхрон ±0,1 с бывшего локального цикла драйвера (animation-spec §11 п.3).</summary>
        public float AttackPhase01 => _alive && _attacking
            ? Mathf.Clamp01(_attackTimer / Mathf.Max(0.01f, AttackCycleSeconds))
            : -1f;

        /// <summary>Для оружейного кода: гарпун «Якорь» Гиганта не двигает, урон по нему ×1.5.</summary>
        public bool ImmuneToKnockback => true;
        public float AnchorDamageMultiplier => 1.5f;
        /// <summary>Для «Мороза»: длительность заморозки по Гиганту.</summary>
        public float FreezeDurationOverride => 0.35f;
        /// <summary>Для «Тенёт»: сеть только замедляет (не обездвиживает).</summary>
        public float NetSlowFraction => 0.5f;
        public float NetSlowDuration => 1.0f;

        bool _alive;
        bool _throwing;
        bool _thrown;
        bool _attacking;
        float _speedScale = 1f;
        float _speedScaleTimer;
        float _attackTimer;
        GameObject _dangerZone; // красная зона: живёт от начала телеграфа до приземления машины

        // Статусы канонического стека оружия (ReceiveHit): мороз — внутренний
        // таймер с капом FreezeDurationOverride; горение/яд — DoT без особых
        // правил спеки (как у обычных зомби).
        float _freezeT, _burnT, _burnDps, _poisonT, _poisonDps;
        Coroutine _deathRoutine; // отсроченная деактивация: падение 1.1 с + лёжка 1.0 с

        public void Spawn(IBossWorld world, int lane)
        {
            World = world;
            Lane = Mathf.Clamp(lane, 0, world.LaneCount - 1);
            MaxHp = world.BaseZombieHp * HpMultiplier;
            Hp = MaxHp;
            HasCar = true;
            _thrown = false;
            _throwing = false;
            _alive = true;
            _speedScale = 1f;
            _speedScaleTimer = 0f;
            _attackTimer = 0f;
            _attacking = false;
            _freezeT = 0f;
            _burnT = 0f;
            _poisonT = 0f;
            if (_deathRoutine != null) { StopCoroutine(_deathRoutine); _deathRoutine = null; }
            TargetRegistry.Register(this);
            Vector3 p = transform.position;
            p.x = world.LaneX(Lane);
            p.z = world.SpawnZ;
            transform.position = p;
            transform.rotation = Quaternion.identity;
            if (CarGroup != null) CarGroup.gameObject.SetActive(true);
            gameObject.SetActive(true);
            BossEvents.RaiseGiantSpawned();
            // UI-предупреждение (GiantWarningView): раньше PublishGiant не вызывал НИКТО —
            // фаза Telegraph до кольца телеграфа не доходила (аудит поведения §1.1).
            GameUiEvents.PublishGiant(GiantPhase.Appeared);
        }

        public void Despawn()
        {
            _alive = false;
            StopAllCoroutines();
            _deathRoutine = null;
            TargetRegistry.Unregister(this);
            DestroyDangerZone();
            GameUiEvents.PublishGiant(GiantPhase.None);
            gameObject.SetActive(false);
        }

        // ---------- IZombieUnit (канонический IDamageable — Entities/Contracts.cs) ----------

        public float CurrentHp => Hp;

        /// <summary>Мост канонического контракта к TakeDamage Гиганта.</summary>
        public float ApplyDamage(float amount, DamageInfo info)
        {
            if (!_alive || amount <= 0f) return 0f;
            float before = Hp;
            TakeDamage(amount, info.Kind, info.Source);
            return Mathf.Max(0f, before - Hp);
        }

        public void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            if (!_alive || amount <= 0f) return;
            Hp -= amount;
            if (Hp <= 0f) Die(withCar: HasCar);
        }

        public void Kill(GameObject source) => Die(withCar: HasCar);

        // ---------- IWeaponTarget (канонический стек оружия) ----------
        // Без этой реализации снаряды Гиганта НЕ ВИДЕЛИ: WeaponProjectile
        // резолвит цель только через GetComponentInParent<IWeaponTarget>().
        // Правила — спека §2: масса (нет отброса/стагера/стяжки), «Якорь» ×1.5
        // урона, сеть — только замедление 50% на 1.0 с, мороз — кап 0.35 с.

        public bool IsFatty => false;
        public bool IsAirborne => false;

        public void ReceiveHit(in HitContext hit)
        {
            if (!_alive) return;

            if (hit.Damage > 0f)
            {
                float dmg = hit.Damage;
                if (hit.SourceWeapon == WeaponId.Yakir) dmg *= AnchorDamageMultiplier;
                TakeDamage(dmg, DamageKind.Bullet, null);
            }
            if (!_alive) return; // умер от прямого урона — контроль не нужен

            if (hit.BurnDps > 0f && hit.BurnDuration > 0f) { _burnDps = hit.BurnDps; _burnT = hit.BurnDuration; }
            if (hit.PoisonDps > 0f && hit.PoisonDuration > 0f) { _poisonDps = hit.PoisonDps; _poisonT = hit.PoisonDuration; }

            if (hit.ImmobilizeDuration > 0f)
            {
                // «Тенёта»: сеть Гиганта не держит — только замедление
                // NetSlowFraction на NetSlowDuration (спека §2).
                AddSpeedModifier("net", 1f - NetSlowFraction, NetSlowDuration);
            }
            else if (hit.SlowDuration > 0f && hit.SlowPercent > 0f)
            {
                AddSpeedModifier("weapon_slow", 1f - Mathf.Clamp01(hit.SlowPercent), hit.SlowDuration);
            }

            if (hit.FreezeDuration > 0f)
                _freezeT = Mathf.Max(_freezeT, Mathf.Min(hit.FreezeDuration, FreezeDurationOverride));

            // Knockback/Stagger/Pull сознательно игнорируются: масса Гиганта
            // (ImmuneToKnockback) — отброс, сбой шага и стяжка сети не действуют.
        }

        public void GatherTo(Vector3 point, float duration) { /* масса: приманка Раздельщика Гиганта не уводит */ }
        public void AddSpeedModifier(string sourceId, float multiplier, float duration)
        {
            _speedScale = Mathf.Min(_speedScale, multiplier);
            _speedScaleTimer = Mathf.Max(_speedScaleTimer, duration);
        }
        public void AddHitShield(int hits, float duration) { /* Гигант не подпитывается */ }
        public void AddSlowZone(string sourceId, float fraction) => AddSpeedModifier(sourceId, 1f - fraction, 0.25f);
        public void RemoveSlowZone(string sourceId) { }

        // ---------- Поведение ----------

        void Update()
        {
            if (!_alive || World == null || _throwing) return;

            // DoT из HitContext (горение/яд): тикает и в заморозке, как у
            // обычных зомби; смерть от DoT — обычный Die.
            float dt = Time.deltaTime;
            if (_burnT > 0f) { _burnT -= dt; TakeDamage(_burnDps * dt, DamageKind.Bullet, null); if (!_alive) return; }
            if (_poisonT > 0f) { _poisonT -= dt; TakeDamage(_poisonDps * dt, DamageKind.Bullet, null); if (!_alive) return; }

            // Заморозка (кап FreezeDurationOverride в ReceiveHit): тело стоит,
            // цикл атаки не крутится — паритет с IsStopped у ZombieAgent.
            if (_freezeT > 0f) { _freezeT -= dt; return; }

            if (_speedScaleTimer > 0f)
            {
                _speedScaleTimer -= Time.deltaTime;
                if (_speedScaleTimer <= 0f) _speedScale = 1f;
            }

            float speed = (HasCar ? SpeedWithCar : SpeedAfterThrow) * _speedScale;
            Vector3 p = transform.position;
            float distToLine = World.HeroLineZ - p.z;

            // Условие броска: впервые подошёл на 10–12 юнитов до рубежа с машиной.
            if (HasCar && !_thrown && distToLine <= ThrowTriggerDistance && distToLine >= 9.5f)
            {
                StartCoroutine(ThrowRoutine());
                return;
            }

            if (distToLine > 1.7f)
            {
                _attacking = false;
                p.z += speed * Time.deltaTime;
                transform.position = p;
            }
            else
            {
                // Атака у рубежа: цикл 1.1 с, урон в момент 0.50 с.
                _attacking = true;
                _attackTimer += Time.deltaTime;
                if (_attackTimer >= AttackHitMoment && _attackTimer - Time.deltaTime < AttackHitMoment)
                {
                    if (World.Player != null && World.Player.IsAlive && World.Player.CurrentLane == Lane)
                        World.Player.TakeHit(AttackHits, gameObject);
                }
                if (_attackTimer >= AttackCycleSeconds) _attackTimer = 0f;
            }
        }

        IEnumerator ThrowRoutine()
        {
            _throwing = true;
            _thrown = true;
            // Телеграф 1.2 с: остановка и подъём (0.45) → замах назад (0.35) → доводка (0.40).
            // Анимационные позы крутит аниматор по этим фазам; здесь — тайминги и логика.
            // СТАРТ телеграфа публикуется наружу: звук giant_lift (BossEvents.GiantTelegraph →
            // AudioDirector) и кольцо обратного отсчёта UI (GiantPhase.Telegraph + тики).
            BossEvents.RaiseGiantTelegraph();
            GameUiEvents.PublishGiant(GiantPhase.Telegraph);
            // Красная зона видна С НАЧАЛА телеграфа, а не только в полёте (отчёт
            // игрока §1.5/§2.6): во время замаха зона следует за текущей позицией
            // героя, в момент release — фиксируется на цели броска.
            if (DangerZonePrefab != null && World.Player != null)
            {
                Vector3 p0 = World.Player.Position; p0.y = 0f;
                _dangerZone = Instantiate(DangerZonePrefab, p0 + Vector3.up * 0.02f, Quaternion.identity);
            }
            float total = TelegraphLiftSeconds + TelegraphSwingSeconds + ThrowReleaseSeconds;
            float elapsed = 0f;
            while (elapsed < total)
            {
                if (!_alive) { DestroyDangerZone(); yield break; }
                elapsed += Time.deltaTime;
                GameUiEvents.PublishGiantTelegraph(1f - Mathf.Clamp01(elapsed / total));
                if (_dangerZone != null && World.Player != null)
                {
                    Vector3 pz = World.Player.Position; pz.y = 0f;
                    _dangerZone.transform.position = pz + Vector3.up * 0.02f;
                }
                yield return null;
            }

            // RELEASE: цель — позиция героя именно сейчас. Смена линии после — полный уход из зоны.
            Vector3 target = World.Player != null ? World.Player.Position : transform.position + Vector3.forward * 10f;
            target.y = 0f;
            Vector3 from = CarGroup != null ? CarGroup.position : transform.position + Vector3.up * 3.1f;
            HasCar = false;
            if (CarGroup != null) CarGroup.gameObject.SetActive(false);
            BossEvents.RaiseGiantCarReleased();
            GameUiEvents.PublishGiant(GiantPhase.Thrown);
            StartCoroutine(CarFlightRoutine(from, target));
            yield return new WaitForSeconds(RecoverySeconds);
            _throwing = false;
        }

        void DestroyDangerZone()
        {
            if (_dangerZone != null) Destroy(_dangerZone);
            _dangerZone = null;
        }

        IEnumerator CarFlightRoutine(Vector3 from, Vector3 target)
        {
            // Красная зона живёт с начала телеграфа (ThrowRoutine); здесь только
            // фиксируем её на цели release — она видна весь полёт до приземления.
            GameObject zone = _dangerZone;
            if (zone != null) zone.transform.position = target + Vector3.up * 0.02f;
            else if (DangerZonePrefab != null)
                zone = _dangerZone = Instantiate(DangerZonePrefab, target + Vector3.up * 0.02f, Quaternion.identity);
            GameObject carView = CarWreckPrefab != null
                ? Instantiate(CarWreckPrefab, from, Quaternion.identity)
                : null;

            float t = 0f;
            while (t < FlightSeconds)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / FlightSeconds);
                if (carView != null)
                {
                    // Баллистическая дуга + кувырок ~120° носом вниз.
                    Vector3 pos = Vector3.Lerp(from, target, k);
                    pos.y = Mathf.Lerp(from.y, 0.7f, k) + Mathf.Sin(k * Mathf.PI) * 1.6f;
                    carView.transform.position = pos;
                    carView.transform.rotation = Quaternion.Euler(Mathf.Lerp(0f, 120f, k), 0f, 0f);
                }
                yield return null;
            }

            if (zone != null) Destroy(zone);
            if (_dangerZone == zone) _dangerZone = null;
            BossEvents.RaiseGiantCarLanded();

            // Поражение зоны — СТРОГО по видимому кузову 4.5×1.75 (отчёт игрока
            // §2.6: «картинка = правда»). Раньше было |x|≤1.15 (до середины соседних
            // линий при шаге 2.3) и |z|≤2.4 — шире машины, наказание за правильную игру.
            if (World != null)
            {
                if (World.Player != null && World.Player.IsAlive)
                {
                    Vector3 pp = World.Player.Position;
                    if (Mathf.Abs(pp.x - target.x) <= 0.875f && Mathf.Abs(pp.z - target.z) <= 2.25f)
                        World.Player.TakeFlatDamage(CarDamageToPlayer, gameObject);
                }
                var victims = World.ZombiesInRadius(target, 2.3f);
                foreach (var z in victims)
                {
                    if (z == (IZombieUnit)this) continue;
                    if (z.IsBoss || z.IsGiant) z.TakeDamage(CarDamageToBosses, DamageKind.Crushing, gameObject);
                    else z.Kill(gameObject); // кузов давит всех обычных, включая Толстяка
                }
            }

            // Обломок остаётся на 25 с: замедляет зомби, снаряды не блокирует.
            if (carView != null)
            {
                var wreck = carView.GetComponent<CarWreck>();
                if (wreck == null) wreck = carView.AddComponent<CarWreck>();
                wreck.Initialize(World, 25f);
            }
        }

        void Die(bool withCar)
        {
            if (!_alive) return;
            _alive = false;
            StopAllCoroutines();
            DestroyDangerZone();
            GameUiEvents.PublishGiant(GiantPhase.None);
            if (withCar && CarGroup != null)
            {
                // Смерть до броска: машина падает вертикально за спину, БЕЗ урона по площади.
                CarGroup.gameObject.SetActive(false);
                if (CarWreckPrefab != null)
                {
                    var wreckGo = Instantiate(CarWreckPrefab,
                        transform.position - Vector3.forward * 1.2f + Vector3.up * 0.35f,
                        Quaternion.Euler(160f, 0f, 0f));
                    var wreck = wreckGo.GetComponent<CarWreck>();
                    if (wreck == null) wreck = wreckGo.AddComponent<CarWreck>();
                    wreck.Initialize(World, 25f);
                }
            }
            // Тело: падение назад + лёжка 1 с — общий пайплайн смерти зомби
            // (внешний слой). Деактивация ОТСРОЧЕНА: GiantCarryDriver играет
            // падение 1.1 с по !IsAlive на АКТИВНОМ объекте; мгновенный
            // SetActive(false) позу смерти обрывал (фикс интеграции Гиганта).
            TargetRegistry.Unregister(this);
            _deathRoutine = StartCoroutine(DeathDeactivateRoutine());
        }

        IEnumerator DeathDeactivateRoutine()
        {
            yield return new WaitForSeconds(2.1f); // падение 1.1 с + лёжка ровно 1.0 с
            _deathRoutine = null;
            gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Обломок машины на поле: 25 с замедляет зомби на 20% в радиусе 1.5.
    /// Снаряды игрока НЕ блокирует (не является IDamageable-целью для прицеливания).
    /// </summary>
    [DisallowMultipleComponent]
    public class CarWreck : MonoBehaviour
    {
        public float SlowFraction = 0.2f;
        public float SlowRadius = 1.5f;
        IBossWorld _world;
        float _until;
        readonly System.Collections.Generic.HashSet<IZombieUnit> _slowed =
            new System.Collections.Generic.HashSet<IZombieUnit>();

        public void Initialize(IBossWorld world, float lifetimeSeconds)
        {
            _world = world;
            _until = Time.time + lifetimeSeconds;
        }

        void Update()
        {
            if (_world == null) return;
            if (Time.time >= _until)
            {
                foreach (var z in _slowed) z.RemoveSlowZone("car_wreck");
                _slowed.Clear();
                Destroy(gameObject);
                return;
            }
            var inside = _world.ZombiesInRadius(transform.position, SlowRadius);
            var now = new System.Collections.Generic.HashSet<IZombieUnit>();
            foreach (var z in inside)
            {
                if (z.IsBoss || z.IsGiant) continue;
                now.Add(z);
                if (_slowed.Add(z)) z.AddSlowZone("car_wreck", SlowFraction);
            }
            foreach (var z in _slowed)
                if (!now.Contains(z)) z.RemoveSlowZone("car_wreck");
            _slowed.Clear();
            foreach (var z in now) _slowed.Add(z);
        }
    }

    /// <summary>
    /// Спавн Гиганта (спека §2.8 + difficulty-spec): не раньше 270 с (4:30) забега,
    /// в среднем 1 на 35–50 с, максимум 1 живой, никогда при активном боссе или
    /// идущем вызове босса. ЭТО ЕДИНЫЙ путь спавна Гиганта в игре: дублирующий
    /// таймер в Core.RunDirector удалён интегратором (аудит баланса §3.4).
    /// Линия спавна — текущая линия героя. За 1 с — предупреждение (тяжёлые шаги/тряска).
    /// </summary>
    [DisallowMultipleComponent]
    public class GiantDirector : MonoBehaviour
    {
        public GiantZombie GiantPrefab;
        public BossManager Bosses;
        public float FirstSpawnAt = 270f;
        public float IntervalMin = 35f;
        public float IntervalMax = 50f;
        public float WarningSeconds = 1f;
        public event System.Action GiantWarning; // тряска камеры/звук шагов — внешний слой

        IBossWorld _world;
        GiantZombie _active;
        float _nextAt;
        bool _warningSent;

        public void Initialize(IBossWorld world)
        {
            _world = world;
            _nextAt = FirstSpawnAt + Random.Range(IntervalMin, IntervalMax);
            _warningSent = false;
        }

        /// <summary>Конец забега (BossWorldAdapter по GameManager.OnRunEnded):
        /// живой Гигант убирается с поля, таймер и предупреждение сбрасываются —
        /// следующий забег снова стартует с FirstSpawnAt.</summary>
        public void ResetRun()
        {
            if (_active != null)
            {
                _active.Despawn();
                Destroy(_active.gameObject);
                _active = null;
            }
            _nextAt = FirstSpawnAt + Random.Range(IntervalMin, IntervalMax);
            _warningSent = false;
        }

        void Update()
        {
            if (_world == null || GiantPrefab == null) return;
            if (_active != null && !_active.IsAlive) _active = null;
            if (_active != null) return;
            if (Bosses != null && Bosses.AnyBossActivity) return; // босс + Гигант = несправедливая плотность HP
            if (_world.BossActive) return;

            float t = _world.RunTimeSeconds;
            if (t < _nextAt - WarningSeconds) return;
            if (!_warningSent)
            {
                _warningSent = true;
                GiantWarning?.Invoke();
                return;
            }
            if (t < _nextAt) return;

            int lane = _world.Player != null ? _world.Player.CurrentLane : 1;
            _active = Instantiate(GiantPrefab);
            _active.Spawn(_world, lane);
            _warningSent = false;
            _nextAt = t + Random.Range(IntervalMin, IntervalMax);
        }
    }
}
