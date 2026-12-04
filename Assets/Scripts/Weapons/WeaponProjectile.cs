using System.Collections.Generic;
using UnityEngine;
using LastFrontier.Destruction;
using LastFrontier.Entities;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Пулёный снаряд системы оружия. Один компонент покрывает поведения всех
    /// стволов, летящих физическим снарядом; потоки («Факел»/«Ржавчина»), луч
    /// («Игла») и навесная мина («Ступа») живут в WeaponController.
    /// Поведение задаётся WeaponData.Mechanic / Falloff / флагами спеки:
    /// пробитие (арбалет, «Полярис»), дробины по зонам («Гром»), цепь
    /// («Искра»), фокус («Швейка»), стаки («Мороз»), рикошеты («Циркулярка»),
    /// дуга+отскок+взведение («Прыгун»), взрыв («Комета»), отброс («Якорь»),
    /// капсула сети («Тенёта»), капсула облака («Пекло»), картечь подствольника
    /// («Ключ»). Никаких источников света на снарядах (железное правило №2).
    /// </summary>
    public sealed class WeaponProjectile : MonoBehaviour
    {
        private WeaponData _data;
        private WeaponInstance _instance;
        private WeaponFireContext _ctx;
        private WeaponController _owner;

        private Vector3 _velocity;
        private Vector3 _origin;
        private float _travelled;
        private bool _active;

        // Дробины «Грома»: индекс дробины в патроне (0..8) и уже проигнорированные цели.
        private int _pelletIndex = -1;
        private bool _isSubBarrelPellet;
        private readonly HashSet<IWeaponTarget> _ignored = new HashSet<IWeaponTarget>();
        private readonly HashSet<IWeaponTarget> _alreadyHit = new HashSet<IWeaponTarget>();

        // «Прыгун».
        private bool _bounced;
        private bool _armed;

        // «Циркулярка».
        private int _hitIndex;

        // «Якорь»: возврат троса к дулу.
        private bool _returning;

        // Визуальный слой (ammo-визуал): подмена меша/материала по
        // WeaponData, вращение/покачивание меша, TrailRenderer-следа.
        // На механику (траекторию, попадания, урон) не влияет.
        private ProjectileVisual _visual;
        private TrailRenderer _trail;
        private float _flightTime;

        private static readonly RaycastHit[] RayBuffer = new RaycastHit[16];

        public bool IsActive => _active;

        private void Awake()
        {
            _visual = ProjectileVisual.Attach(gameObject);
            _trail = GetComponent<TrailRenderer>();
            if (_trail == null)
                _trail = gameObject.AddComponent<TrailRenderer>();
            _trail.emitting = false;
            _trail.autodestruct = false;
            _trail.minVertexDistance = 0.02f;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.receiveShadows = false;
        }

        public void Launch(WeaponData data, WeaponInstance instance, in WeaponFireContext ctx,
            WeaponController owner, Vector3 origin, Vector3 direction, int pelletIndex = -1,
            bool isSubBarrelPellet = false, bool tracerShot = false)
        {
            _data = data;
            _instance = instance;
            _ctx = ctx;
            _owner = owner;
            _origin = origin;
            transform.position = origin;
            _velocity = direction.normalized * data.ProjectileSpeed;
            _travelled = 0f;
            _pelletIndex = pelletIndex;
            _isSubBarrelPellet = isSubBarrelPellet;
            _ignored.Clear();
            _alreadyHit.Clear();
            _bounced = false;
            _armed = false;
            _hitIndex = 0;
            _returning = false;
            _active = true;
            gameObject.SetActive(true);
            if (_velocity.sqrMagnitude > 0f)
                transform.rotation = Quaternion.LookRotation(_velocity.normalized);

            // Визуал по стволу: свой меш/материал/масштаб, след, сброс
            // вращения полёта (пул переиспользуется между стволами).
            _flightTime = 0f;
            if (_visual != null)
            {
                _visual.Apply(data, isSubBarrelPellet);
                if (data.SpinRateRevPerSec == 0f && data.WobbleDeg == 0f)
                    _visual.SetFlightRotation(0f, Vector3.right, 0f, Vector3.up);
            }
            ConfigureTrail(data, tracerShot);
        }

        /// <summary>След снаряда по WeaponData: Always — у каждого
        /// («Барьер»/«Полярис»), TracerShots — только у трассерных
        /// (каждый N-й, решает WeaponController). Материал — общий кеш
        /// по цвету, источников света след не создаёт.</summary>
        private void ConfigureTrail(WeaponData data, bool tracerShot)
        {
            if (_trail == null) return;
            bool on = data.TrailMode == ProjectileTrailMode.Always
                || (data.TrailMode == ProjectileTrailMode.TracerShots && tracerShot);
            _trail.emitting = false;
            _trail.Clear();
            if (!on) return;
            _trail.time = Mathf.Max(0.01f, data.TrailDuration);
            _trail.widthMultiplier = Mathf.Max(0.001f, data.TrailWidth);
            _trail.sharedMaterial = GetTrailMaterial(data.TrailColor);
            _trail.emitting = true;
        }

        private static readonly System.Collections.Generic.Dictionary<Color, Material> TrailMaterials
            = new System.Collections.Generic.Dictionary<Color, Material>();

        private static Material GetTrailMaterial(Color color)
        {
            if (TrailMaterials.TryGetValue(color, out Material cached) && cached != null)
                return cached;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var mat = new Material(shader) { name = "ProjectileTrail" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            TrailMaterials[color] = mat;
            return mat;
        }

        /// <summary>Вращение/покачивание визуала в полёте (кувырок
        /// «Прыгуна» 2 об/с, диск «Циркулярки» 15 об/с, рысканье болта,
        /// покачивание хвоста «Кометы»). Только визуал: корень снаряда
        /// и траектория не меняются.</summary>
        private void ApplyFlightRotation()
        {
            if (_visual == null || _data == null) return;
            if (_data.SpinRateRevPerSec == 0f && _data.WobbleDeg == 0f) return;
            float spin = _data.SpinRateRevPerSec * 360f * _flightTime;
            float wobble = 0f;
            if (_data.WobbleDeg > 0f && _data.WobbleHz > 0f)
            {
                float envelope = _data.WobbleDecayTime > 0f
                    ? Mathf.Clamp01(1f - _flightTime / _data.WobbleDecayTime)
                    : 1f;
                wobble = Mathf.Sin(_flightTime * Mathf.PI * 2f * _data.WobbleHz)
                    * _data.WobbleDeg * envelope;
            }
            _visual.SetFlightRotation(spin, _data.SpinAxisLocal, wobble, _data.WobbleAxisLocal);
        }

        private void Update()
        {
            if (!_active) return;
            float dt = Time.deltaTime;

            _flightTime += dt;
            ApplyFlightRotation();

            if (_returning)
            {
                // Гарпун возвращается на тросе к дулу за ~0,2 с, урона на возврате нет.
                Vector3 muzzlePos = _owner != null ? _owner.MuzzlePosition : _origin;
                transform.position = Vector3.MoveTowards(transform.position, muzzlePos,
                    _data.ProjectileSpeed * 2.5f * dt);
                if ((transform.position - muzzlePos).sqrMagnitude < 0.04f)
                    Despawn();
                return;
            }

            if (_data.ProjectileGravity > 0f)
                _velocity.y -= _data.ProjectileGravity * dt;

            Vector3 prev = transform.position;
            Vector3 next = prev + _velocity * dt;
            float step = (next - prev).magnitude;
            _travelled += step;

            // «Прыгун»: взведение по пролёту ≥40% поля, даже без отскока.
            if (_data.Mechanic == WeaponMechanic.GrenadeBounce && !_armed &&
                _travelled >= _data.ArmAfterFieldFraction * DamageFalloff.FieldLength)
                _armed = true;

            if (step > 0f && Sweep(prev, next, step))
                return; // попадание обработано внутри (возможно, со сменой траектории)

            transform.position = next;
            if (_velocity.sqrMagnitude > 0f)
                transform.rotation = Quaternion.LookRotation(_velocity.normalized);

            // AABB-сторож зоны (v3 §2.5): пули не покидают игровую зону.
            // Вышел за расширенный AABB — деспавн без эффектов (страховка
            // от туннелирования сквозь стены ZoneBoundsWalls).
            if (ZoneBoundsGuard.IsOutside(transform.position))
            {
                Despawn();
                return;
            }

            // Раскрытие сети по достижении конца средней зоны (15 юнитов).
            if (_data.Mechanic == WeaponMechanic.Net && _travelled >= _data.NetDeployRange)
            {
                _owner.DeployNet(transform.position, _data, _ctx);
                Despawn();
                return;
            }

            float maxTravel = _data.MaxRange > 0f ? _data.MaxRange : DamageFalloff.FieldLength;
            if (_travelled >= maxTravel || transform.position.y < -2f)
            {
                // Капсула «Пекла» долетает до конца и распыляется в облако.
                if (_data.Mechanic == WeaponMechanic.Thermobaric)
                    _owner.SpawnPekloCloud(transform.position, _instance);
                Despawn();
            }
        }

        /// <summary>Проверка отрезка полёта за кадр. true = полёт прерван/перенаправлен.</summary>
        private bool Sweep(Vector3 from, Vector3 to, float step)
        {
            Vector3 dir = (to - from) / step;
            int count = Physics.RaycastNonAlloc(from, dir, RayBuffer, step,
                _owner != null ? _owner.TargetMask : ~0, QueryTriggerInteraction.Collide);
            RaycastHit nearest = default;
            float nearestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                // Свои исключены из попаданий (v3 §2.5): коллайдер стрелка
                // отряда (на объекте есть WeaponController) снаряд не глушит
                // как «стена» и урона не получает — ищем следующее пересечение.
                // Слои Enemy/World/ZoneBounds заведены в TagManager, маска
                // владельца (WeaponController.TargetMask по умолчанию — ровно
                // этот набор) рейкаст уже сужает; фильтр своих остаётся
                // дополнительной страховкой поверх маски.
                if (RayBuffer[i].collider.GetComponentInParent<WeaponController>() != null)
                    continue;
                if (RayBuffer[i].distance < nearestDist)
                {
                    nearestDist = RayBuffer[i].distance;
                    nearest = RayBuffer[i];
                    found = true;
                }
            }

            // Земля для дуговых снарядов.
            if (to.y <= 0.05f && _data.ProjectileGravity > 0f)
            {
                HandleGroundHit(new Vector3(to.x, 0f, to.z));
                return true;
            }
            if (!found) return false;

            // Стены зоны (ZoneBoundsWalls — разделитель и края): физический
            // поглотитель по решению Wright (2026-12-03 22:17). У стены нет
            // HP и она не цель: снаряд исчезает БЕЗ урона и эффектов — даже
            // «Комета» о стену не взрывается. Одинаково для героя и помощников.
            if (nearest.collider.GetComponentInParent<ZoneBoundsWalls>() != null)
            {
                Despawn();
                return true;
            }

            IWeaponTarget target = nearest.collider.GetComponentInParent<IWeaponTarget>();
            if (target == null)
            {
                // v3: колонна наград — IDamageable, а не IWeaponTarget, и
                // IHeroOnlyTarget она НЕ реализует: путь урона по ней открыт
                // герою и помощникам одинаково (правило v2 «только герой»
                // относится только к старой колонне/воротам ColumnCollapse/
                // GateDestruction и сюда не распространяется).
                RewardColumn column = nearest.collider.GetComponentInParent<RewardColumn>();
                if (column != null && column.IsAlive)
                    return HandleColumnHit(column, nearest.point);
                HandleWorldHit(nearest.point);
                return true;
            }
            if (!target.IsAlive)
            {
                HandleWorldHit(nearest.point);
                return true;
            }
            if (!WeaponTargetRules.CanDamage(target, _owner))
            {
                // Колонна/ворота поражает только герой (дизайн v2): снаряд
                // помощника останавливается о них как о стену, без урона.
                HandleWorldHit(nearest.point);
                return true;
            }
            if (_ignored.Contains(target) || _alreadyHit.Contains(target))
                return false; // пролетаем сквозь уже обработанную цель

            return HandleTargetHit(target, nearest.point);
        }

        private bool HandleTargetHit(IWeaponTarget target, Vector3 point)
        {
            float shooterDistance = Vector3.Distance(_origin, target.Position);
            DistanceZone zone = DamageFalloff.GetZone(shooterDistance);

            // Дробины «Грома»: по зоне определяется, сколько дробин патрона
            // вообще попадает в цель такого размера; лишние пролетают дальше
            // и могут задеть соседа (balance-spec §0.2/§3).
            if (_data.Falloff == FalloffProfile.Pellet && !_isSubBarrelPellet)
            {
                _data.GetPelletPattern(zone, out int pelletCount, out float pelletDamage);
                if (_pelletIndex >= pelletCount)
                {
                    _ignored.Add(target);
                    return false;
                }
                ApplyDirectHit(target, pelletDamage, zone, point);
                Despawn();
                return true;
            }
            if (_isSubBarrelPellet)
            {
                ApplyDirectHit(target, _data.SubPelletDamage, zone, point);
                Despawn();
                return true;
            }

            // Разброс по одиночной цели: «мимо в пустоту» только если цель одна.
            if ((_data.SpreadMidMissChance > 0f || _data.SpreadFarMissChance > 0f) &&
                DamageFalloff.RollSpreadMiss(_data, zone, DamageFalloff.IsIsolated(target)))
            {
                _ignored.Add(target);
                return false;
            }

            switch (_data.Mechanic)
            {
                case WeaponMechanic.Net:
                    // Сеть раскрывается на первом зомби линии; кинетика патрона — 2 урона ему.
                    ApplyDirectHit(target, _data.Damage, zone, point);
                    _owner.DeployNet(target.Position, _data, _ctx);
                    Despawn();
                    return true;

                case WeaponMechanic.Thermobaric:
                    // Капсула распыляется в облако на первом зомби; урона распыл не наносит.
                    _owner.SpawnPekloCloud(target.Position + Vector3.up * 1.0f, _instance);
                    Despawn();
                    return true;

                case WeaponMechanic.Harpoon:
                    HandleHarpoonHit(target, point);
                    return true;

                case WeaponMechanic.GrenadeBounce:
                    if (!_armed)
                    {
                        // До взведения — только кинетика 30%, без взрыва (M203: взведение на дистанции).
                        ApplyDirectHit(target, _data.Damage * _data.UnarmedDamageFactor, zone, point);
                    }
                    else
                    {
                        ApplyDirectHit(target, _data.Damage, zone, point);
                        ExplosionUtility.Explode(point, _data.ExplosionDamage,
                            _data.ExplosionFullRadius, _data.ExplosionMaxRadius,
                            _data.Id, _ctx, target);
                    }
                    Despawn();
                    return true;

                case WeaponMechanic.Ricochet:
                {
                    // v3: САМОНАВЕДЕНИЕ УБРАНО (жёсткое правило «нет магнита»).
                    // Раньше здесь скорость пересчитывалась точно на следующую
                    // ближайшую цель (TargetRegistry.FindNearest) — диск сам
                    // доворачивал в полёте. Теперь диск продолжает лететь по
                    // ИСХОДНОЙ траектории выстрела сквозь цель с существующим
                    // затуханием урона по RicochetDamageFactors; поражается
                    // только то, что физически встанет на прямую. Это
                    // enforcement правила, а НЕ pierce-реворк спеки (он ждёт
                    // отдельного одобрения Wright/баланса).
                    float factor = _hitIndex < _data.RicochetDamageFactors.Length
                        ? _data.RicochetDamageFactors[_hitIndex]
                        : 0f;
                    ApplyDirectHit(target, _data.Damage * factor, zone, point);
                    _alreadyHit.Add(target);
                    _hitIndex++;
                    if (_hitIndex >= _data.RicochetMaxHits)
                    {
                        Despawn();
                        return true;
                    }
                    return false; // летим дальше по исходной траектории
                }

                default:
                    ApplyDirectHit(target, _data.Damage, zone, point);
                    if (_data.Pierce)
                    {
                        _alreadyHit.Add(target);
                        return false; // болт/ядро летят дальше сквозь линию
                    }
                    // «Комета»: прямое попадание + осколочный взрыв по соседям.
                    if (_data.Id == WeaponId.Kometa)
                    {
                        ExplosionUtility.Explode(point, _data.ExplosionDamage,
                            _data.ExplosionFullRadius, _data.ExplosionMaxRadius,
                            _data.Id, _ctx, target);
                    }
                    Despawn();
                    return true;
            }
        }

        /// <summary>
        /// Попадание по колонне наград v3 (Destruction.RewardColumn) — единый
        /// вход IDamageable.ApplyDamage. Колонна — камень, а не существо:
        /// creature-эффекты стволов (стаки «Мороза», фокус «Швейки», цепь
        /// «Искры», отброс/стяжка, замедления) к ней не применяются, работает
        /// только физика прямого попадания: зонный множитель, крит и
        /// множитель урона стрелка — как в ApplyDirectHit. Кубик промаха по
        /// одиночной цели не бросается: попадание уже решил физический
        /// рейкаст. Снаряд о колонну останавливается всегда — пробития
        /// сквозь камень нет. Владелец снаряда (герой/помощник) не важен.
        /// </summary>
        private bool HandleColumnHit(RewardColumn column, Vector3 point)
        {
            float shooterDistance = Vector3.Distance(_origin, column.transform.position);
            DistanceZone zone = DamageFalloff.GetZone(shooterDistance);

            // Дробины «Грома»: рейкаст уже решил, что дробина физически
            // попала в габарит колонны, — паттерн по размеру цели (он
            // настроен на силуэт зомби) не перепроверяем; урон дробины —
            // из паттерна зоны, как в HandleTargetHit.
            if (_data.Falloff == FalloffProfile.Pellet && !_isSubBarrelPellet)
            {
                _data.GetPelletPattern(zone, out _, out float pelletDamage);
                ApplyColumnDamage(column, pelletDamage, zone, DamageKind.Pellet);
                Despawn();
                return true;
            }
            if (_isSubBarrelPellet)
            {
                ApplyColumnDamage(column, _data.SubPelletDamage, zone, DamageKind.Pellet);
                Despawn();
                return true;
            }

            switch (_data.Mechanic)
            {
                case WeaponMechanic.Net:
                    // Капсула сети о камень: только кинетика, сеть на колонне
                    // не раскрываем.
                    ApplyColumnDamage(column, _data.Damage, zone, DamageKind.Bullet);
                    Despawn();
                    return true;

                case WeaponMechanic.Thermobaric:
                    // Как по цели: капсула распыляется в облако на точке
                    // попадания, прямого урона распыл не наносит.
                    _owner.SpawnPekloCloud(point + Vector3.up * 1.0f, _instance);
                    Despawn();
                    return true;

                case WeaponMechanic.Harpoon:
                    // Отброса/стяжки у камня нет: чистая кинетика, гарпун
                    // возвращается на тросе, как после попадания по цели.
                    ApplyColumnDamage(column, _data.Damage, zone, DamageKind.Bolt);
                    _returning = true;
                    return true;

                case WeaponMechanic.GrenadeBounce:
                    if (!_armed)
                    {
                        ApplyColumnDamage(column, _data.Damage * _data.UnarmedDamageFactor,
                            zone, DamageKind.Bullet);
                    }
                    else
                    {
                        ApplyColumnDamage(column, _data.Damage, zone, DamageKind.Bullet);
                        ExplosionUtility.Explode(point, _data.ExplosionDamage,
                            _data.ExplosionFullRadius, _data.ExplosionMaxRadius,
                            _data.Id, _ctx);
                    }
                    Despawn();
                    return true;

                case WeaponMechanic.Ricochet:
                {
                    // Диск о камень не рикошетит: урон по текущему индексу
                    // затухания — и стоп.
                    float factor = _hitIndex < _data.RicochetDamageFactors.Length
                        ? _data.RicochetDamageFactors[_hitIndex]
                        : 0f;
                    ApplyColumnDamage(column, _data.Damage * factor, zone, DamageKind.Disc);
                    Despawn();
                    return true;
                }

                default:
                    ApplyColumnDamage(column, _data.Damage, zone, DamageKind.Bullet);
                    // «Комета»: прямое попадание + осколочный взрыв по соседям
                    // (сама колонна в TargetRegistry не входит — двойного
                    // урона от взрыва по ней нет, только прямое попадание).
                    if (_data.Id == WeaponId.Kometa)
                    {
                        ExplosionUtility.Explode(point, _data.ExplosionDamage,
                            _data.ExplosionFullRadius, _data.ExplosionMaxRadius,
                            _data.Id, _ctx);
                    }
                    Despawn();
                    return true;
            }
        }

        /// <summary>Прямой урон по колонне: зонный множитель + крит +
        /// множитель урона стрелка (как ApplyDirectHit, но без
        /// creature-эффектов) → IDamageable.ApplyDamage.</summary>
        private void ApplyColumnDamage(RewardColumn column, float baseDamage,
            DistanceZone zone, DamageKind kind)
        {
            float damage = baseDamage
                * DamageFalloff.ZoneMultiplier(_data.Falloff, zone)
                * _ctx.DamageMultiplier;
            bool crit = _ctx.RollCrit();
            damage = _ctx.ApplyCrit(damage, crit);
            column.ApplyDamage(damage, new DamageInfo(kind,
                _owner != null ? _owner.gameObject : gameObject, -1, crit, _origin.x));
        }

        /// <summary>Базовое попадание: зоны, крит, особые модификаторы ствола.</summary>
        private void ApplyDirectHit(IWeaponTarget target, float baseDamage, DistanceZone zone, Vector3 point)
        {
            float damage = baseDamage
                * DamageFalloff.ZoneMultiplier(_data.Falloff, zone)
                * _ctx.DamageMultiplier;

            HitContext hit = new HitContext { SourceWeapon = _data.Id };

            switch (_data.Mechanic)
            {
                case WeaponMechanic.Chain:
                    hit.SlowPercent = _data.SlowPercent;
                    hit.SlowDuration = _data.SlowDuration;
                    break;
                case WeaponMechanic.Frost:
                    _instance.RegisterFrostHit(target, out float slow, out float freeze);
                    hit.SlowPercent = slow;
                    hit.SlowDuration = _data.FrostStackDecayTime;
                    hit.FreezeDuration = freeze;
                    break;
                case WeaponMechanic.Focus:
                    damage += _instance.RegisterFocusHit(target) * _ctx.DamageMultiplier;
                    break;
            }

            bool crit = _ctx.RollCrit();
            hit.Damage = _ctx.ApplyCrit(damage, crit);
            hit.IsCritical = crit;
            target.ReceiveHit(in hit);

            // «Искра»: цепь на 2 соседей по 60% с тем же замедлением.
            if (_data.Mechanic == WeaponMechanic.Chain && _data.ChainCount > 0)
            {
                var exclude = new HashSet<IWeaponTarget> { target };
                for (int i = 0; i < _data.ChainCount; i++)
                {
                    IWeaponTarget chained = TargetRegistry.FindNearest(target.Position,
                        _data.ChainRange, target, exclude);
                    if (chained == null) break;
                    exclude.Add(chained);
                    bool chainCrit = _ctx.RollCrit();
                    float chainDamage = baseDamage * _data.ChainDamageFactor * _ctx.DamageMultiplier;
                    chained.ReceiveHit(new HitContext
                    {
                        SourceWeapon = _data.Id,
                        Damage = _ctx.ApplyCrit(chainDamage, chainCrit),
                        IsCritical = chainCrit,
                        SlowPercent = _data.SlowPercent,
                        SlowDuration = _data.SlowDuration
                    });
                }
            }
        }

        private void HandleHarpoonHit(IWeaponTarget target, Vector3 point)
        {
            Vector3 flatDir = _velocity;
            flatDir.y = 0f;
            flatDir.Normalize();

            bool immovable = target.IsBoss || target.IsGiant;
            float damage = _data.Damage * (immovable ? _data.BossDamageFactor : 1f)
                * _ctx.DamageMultiplier;
            bool crit = _ctx.RollCrit();

            HitContext hit = new HitContext
            {
                SourceWeapon = _data.Id,
                Damage = _ctx.ApplyCrit(damage, crit),
                IsCritical = crit
            };

            if (!immovable && !target.IsAirborne)
            {
                // Рывок троса: отброс к спавну. Сторона цели клампит z ≥ −17,5
                // (не выводить за спавн, new-weapons-2-spec §4).
                hit.KnockbackDirection = flatDir;
                hit.KnockbackDistance = target.IsFatty
                    ? _data.KnockbackFattyDistance
                    : _data.KnockbackDistance;

                // Столкновение: все на пути отброса получают 17 и сбой шага 0,3 с.
                Vector3 end = target.Position + flatDir * hit.KnockbackDistance;
                var corridor = new List<IWeaponTarget>(8);
                TargetRegistry.QueryRadius((target.Position + end) * 0.5f,
                    hit.KnockbackDistance * 0.5f + 0.8f, corridor);
                for (int i = 0; i < corridor.Count; i++)
                {
                    IWeaponTarget other = corridor[i];
                    if (other == target) continue;
                    float distToLine = DistanceToSegment(other.Position, target.Position, end);
                    if (distToLine > 0.8f) continue;
                    other.ReceiveHit(new HitContext
                    {
                        SourceWeapon = _data.Id,
                        Damage = _data.CollisionDamage * _ctx.DamageMultiplier,
                        StaggerDuration = _data.CollisionStaggerTime
                    });
                }
            }

            target.ReceiveHit(in hit);

            // Гарпун возвращается на тросе к дулу (урона на возврате нет).
            _returning = true;
        }

        private void HandleWorldHit(Vector3 point)
        {
            switch (_data.Id)
            {
                case WeaponId.Kometa:
                    ExplosionUtility.Explode(point, _data.ExplosionDamage,
                        _data.ExplosionFullRadius, _data.ExplosionMaxRadius, _data.Id, _ctx);
                    Despawn();
                    break;
                case WeaponId.Peklo:
                    _owner.SpawnPekloCloud(point + Vector3.up * 1.0f, _instance);
                    Despawn();
                    break;
                default:
                    Despawn();
                    break;
            }
        }

        private void HandleGroundHit(Vector3 point)
        {
            if (_data.Mechanic == WeaponMechanic.GrenadeBounce)
            {
                if (_armed)
                {
                    ExplosionUtility.Explode(point, _data.ExplosionDamage,
                        _data.ExplosionFullRadius, _data.ExplosionMaxRadius, _data.Id, _ctx);
                    Despawn();
                    return;
                }
                // Первый отскок (~58% пути): взведение взрывателя и рикошет вверх.
                _bounced = true;
                _armed = true;
                _velocity.y = Mathf.Abs(_velocity.y) * 0.55f;
                _velocity.x *= 0.8f;
                _velocity.z *= 0.8f;
                transform.position = point + Vector3.up * 0.06f;
                return;
            }
            HandleWorldHit(point);
        }

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            ab.y = 0f;
            Vector3 ap = p - a;
            ap.y = 0f;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq > 0f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / lenSq) : 0f;
            Vector3 closest = a + ab * t;
            closest.y = p.y;
            return Vector3.Distance(p, closest);
        }

        private void Despawn()
        {
            _active = false;
            if (_trail != null)
                _trail.emitting = false; // след не должен дотянуться до следующего запуска из пула
            gameObject.SetActive(false);
            if (_owner != null)
                _owner.ReleaseProjectile(this);
        }
    }
}
