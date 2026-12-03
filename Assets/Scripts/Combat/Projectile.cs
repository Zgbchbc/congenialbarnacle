using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Снаряд из пула (кап 90 — железное правило №4). Полёт — строго вдоль −z
    /// от стрелка к зомби (поле трёх линий), попадание — swept-тестом по
    /// пересечению плоскости цели: prevZ > targetZ && newZ ≤ targetZ + запас,
    /// чтобы быстрый снаряд не туннелировал сквозь зомби (тот же приём, что
    /// в HTML-версии). Объекты в кадре не создаются: пул предсоздан.
    /// </summary>
    public sealed class Projectile : MonoBehaviour
    {
        public bool Active { get; private set; }
        public WeaponDef Weapon { get; private set; }
        public Shooter Owner { get; private set; }
        public int Lane { get; private set; }
        public float Damage { get; private set; }        // уже с зоной/критом на момент выстрела — пересчитывает WeaponMechanics при попадании по фактической дистанции
        public bool Pierce { get; private set; }         // арбалет/рельса/«Игла»: летит сквозь линию
        float _speed;
        float _prevZ;
        readonly HashSet<IZombieTarget> _hitSet = new HashSet<IZombieTarget>(); // только для пробивающих
        static readonly List<IZombieTarget> _laneBuffer = new List<IZombieTarget>(32);

        public void Launch(Shooter owner, WeaponDef weapon, int lane, Vector3 muzzle, float speed, bool pierce)
        {
            Owner = owner; Weapon = weapon; Lane = lane; Pierce = pierce;
            _speed = speed;
            transform.position = muzzle;
            _prevZ = muzzle.z;
            _hitSet.Clear();
            Active = true;
            gameObject.SetActive(true);
        }

        public void Despawn()
        {
            Active = false;
            gameObject.SetActive(false);
        }

        void Update()
        {
            if (!Active) return;
            _prevZ = transform.position.z;
            transform.position += Vector3.back * (_speed * Time.deltaTime);
            float z = transform.position.z;

            if (z < CombatConfig.SpawnZ - 4f) { Despawn(); return; } // улетел за спавн

            var alive = CombatServices.Zombies != null ? CombatServices.Zombies.Alive : null;
            if (alive == null) return;

            if (Pierce)
            {
                // Пробитие: поражаем КАЖДОГО ещё не поражённого зомби линии,
                // чью плоскость пересёк снаряд в этом кадре.
                Targeting.CollectInLane(alive, Lane, _laneBuffer);
                for (int i = 0; i < _laneBuffer.Count; i++)
                {
                    var t = _laneBuffer[i];
                    if (_hitSet.Contains(t)) continue;
                    float pz = t.Position.z;
                    if (_prevZ > pz && z <= pz + 0.25f)
                    {
                        WeaponMechanics.OnProjectileHit(this, t);
                        _hitSet.Add(t);
                    }
                }
                return;
            }

            var target = Targeting.FrontInLane(alive, Lane);
            if (target == null) return;

            float tz = target.Position.z;
            if (_prevZ > tz && z <= tz + 0.25f)
            {
                WeaponMechanics.OnProjectileHit(this, target);
                Despawn();
            }
        }
    }

    /// <summary>Пул снарядов: предсоздаёт ProjectilePoolCap объектов, в кадре — ноль аллокаций.</summary>
    public sealed class ProjectilePool : MonoBehaviour
    {
        [SerializeField] Projectile _prefab;
        readonly List<Projectile> _pool = new List<Projectile>(CombatConfig.ProjectilePoolCap);

        void Awake()
        {
            for (int i = 0; i < CombatConfig.ProjectilePoolCap; i++)
            {
                var p = Instantiate(_prefab, transform);
                p.Despawn();
                _pool.Add(p);
            }
        }

        public Projectile Get()
        {
            for (int i = 0; i < _pool.Count; i++)
                if (!_pool[i].Active) return _pool[i];
            return null; // пул исчерпан — выстрел пропускается (как кап в HTML)
        }
    }

    /// <summary>
    /// Точка доступа боевой системы к реестрам других модулей.
    /// ASSUMPTION: Core при старте сцены регистрирует сюда IZombieRegistry и IRunClock.
    /// </summary>
    public static class CombatServices
    {
        public static IZombieRegistry Zombies;
        public static IRunClock Clock;
        public static ProjectilePool Projectiles;
    }
}
