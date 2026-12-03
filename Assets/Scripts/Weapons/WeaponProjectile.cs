using System.Collections.Generic;
using UnityEngine;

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

        private static readonly RaycastHit[] RayBuffer = new RaycastHit[16];

        public bool IsActive => _active;

        public void Launch(WeaponData data, WeaponInstance instance, in WeaponFireContext ctx,
            WeaponController owner, Vector3 origin, Vector3 direction, int pelletIndex = -1,
            bool isSubBarrelPellet = false)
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
        }

        private void Update()
        {
            if (!_active) return;
            float dt = Time.deltaTime;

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

            IWeaponTarget target = nearest.collider.GetComponentInParent<IWeaponTarget>();
            if (target == null || !target.IsAlive)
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
                    IWeaponTarget next = TargetRegistry.FindNearest(target.Position,
                        _data.RicochetRange, target, _alreadyHit);
                    if (next == null)
                    {
                        Despawn();
                        return true;
                    }
                    Vector3 aim = next.Position + Vector3.up * 1.0f;
                    _velocity = (aim - transform.position).normalized * _data.ProjectileSpeed;
                    transform.position += _velocity.normalized * 0.1f; // выйти из текущей цели
                    return true;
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
            gameObject.SetActive(false);
            if (_owner != null)
                _owner.ReleaseProjectile(this);
        }
    }
}
