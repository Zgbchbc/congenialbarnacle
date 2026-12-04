// «Последний рубеж» — адаптер мира для модуля боссов (IBossWorld).
//
// Зачем: Bosses.BossContracts.IBossWorld до этой интеграции НЕ ИМЕЛ ни одной
// реализации в проекте, а GiantDirector.Initialize(world) не вызывал никто —
// единый путь Гиганта-с-машиной (GiantDirector → GiantZombie) был мёртв.
// Адаптер — тонкий мост поверх Core/Entities: линии и время — GameManager,
// герой — SquadCoordinator.Hero, зомби — RunDirector.Alive.
//
// ВАЖНО: адаптер инициализирует ТОЛЬКО GiantDirector. BossManager сознательно
// НЕ трогаем: его Initialize включил бы цикл БТС, а Summon зовёт
// ArenaManager.ShowBossArena при пустых аренах сцены (BossManager в Game.unity
// стоит без сериализованных полей) — NRE на ~50–100 с забега. GiantDirector
// читает только Bosses.AnyBossActivity (безопасно без инициализации) и
// IBossWorld.BossActive. Полноценное включение BossManager — задача интеграции
// модуля боссов (арены/префабы), не Гиганта.
using System.Collections.Generic;
using LastFrontier.Combat;
using LastFrontier.Config;
using LastFrontier.Core;
using LastFrontier.Entities;
using UnityEngine;

namespace LastFrontier.Bosses
{
    [DisallowMultipleComponent]
    public sealed class BossWorldAdapter : MonoBehaviour, IBossWorld
    {
        [Tooltip("Тот же GameConfig, что у GameManager сцены Boot (базовые числа волны для DifficultyCurve).")]
        [SerializeField] private GameConfig _config;
        [Tooltip("SquadCoordinator сцены Game: источник живого HeroAgent.")]
        [SerializeField] private SquadCoordinator _squad;
        [Tooltip("GiantDirector этой же сцены: Initialize на старте забега, ResetRun на финише.")]
        [SerializeField] private GiantDirector _giantDirector;

        private HeroPlayerTarget _player;
        private readonly Dictionary<IZombieAgent, ZombieUnitAdapter> _adapters =
            new Dictionary<IZombieAgent, ZombieUnitAdapter>();
        private readonly List<IZombieUnit> _buffer = new List<IZombieUnit>(32);

        private GameManager Gm { get { return GameManager.Instance; } }

        private void Awake()
        {
            _player = new HeroPlayerTarget(this);
        }

        private void OnEnable()
        {
            var gm = Gm;
            if (gm != null)
            {
                gm.OnRunStarted += HandleRunStarted;
                gm.OnRunEnded += HandleRunEnded;
            }
        }

        private void OnDisable()
        {
            var gm = Gm;
            if (gm != null)
            {
                gm.OnRunStarted -= HandleRunStarted;
                gm.OnRunEnded -= HandleRunEnded;
            }
        }

        private void HandleRunStarted()
        {
            if (_giantDirector != null) _giantDirector.Initialize(this);
        }

        private void HandleRunEnded(float runSeconds)
        {
            if (_giantDirector != null) _giantDirector.ResetRun();
        }

        // ---------------- IBossWorld ----------------

        public IPlayerTarget Player { get { return _player; } }

        public float LaneX(int lane)
        {
            var gm = Gm;
            return gm != null && gm.Lanes != null ? gm.Lanes.GetX(lane) : 0f;
        }

        public int LaneCount
        {
            get
            {
                var gm = Gm;
                return gm != null && gm.Lanes != null ? gm.Lanes.Count : 3;
            }
        }

        public int NearestLane(float x)
        {
            var gm = Gm;
            return gm != null && gm.Lanes != null ? gm.Lanes.NearestLane(x) : 1;
        }

        public float HeroLineZ
        {
            get
            {
                var gm = Gm;
                return gm != null && gm.Lanes != null ? gm.Lanes.HeroPoint(0).z : 6.2f;
            }
        }

        public float SpawnZ
        {
            get
            {
                var gm = Gm;
                return gm != null && gm.Lanes != null ? gm.Lanes.SpawnPoint(0).z : -17f;
            }
        }

        public float BaseZombieHp
        {
            get
            {
                var gm = Gm;
                return _config != null && gm != null
                    ? DifficultyCurve.ZombieBaseHp(_config, gm.Director != null ? gm.Director.RunTime : 0f)
                    : 0f;
            }
        }

        public float BaseZombieSpeed
        {
            get
            {
                var gm = Gm;
                return _config != null && gm != null
                    ? DifficultyCurve.ZombieBaseSpeed(_config, gm.Director != null ? gm.Director.RunTime : 0f)
                    : 0f;
            }
        }

        /// <summary>1 «хит» = урон удара обычного зомби (ZombieStats.StrikeDamage Normal = 8).</summary>
        public float BaseZombieHitDamage
        {
            get { return ZombieStats.StrikeDamage(Core.ZombieKind.Normal); }
        }

        public int HelperCount
        {
            get { var gm = Gm; return gm != null ? gm.HelperCount : 0; }
        }

        public float RunTimeSeconds
        {
            get
            {
                var gm = Gm;
                return gm != null && gm.Director != null ? gm.Director.RunTime : 0f;
            }
        }

        public bool BossActive
        {
            get { var gm = Gm; return gm != null && gm.BossActive; }
        }

        public IReadOnlyList<IZombieUnit> AllZombies
        {
            get
            {
                _buffer.Clear();
                var gm = Gm;
                if (gm != null && gm.Director != null)
                {
                    var alive = gm.Director.Alive;
                    for (int i = 0; i < alive.Count; i++)
                        if (alive[i] is ZombieAgent && alive[i].IsAlive)
                            _buffer.Add(Wrap(alive[i]));
                }
                return _buffer;
            }
        }

        public IReadOnlyList<IZombieUnit> ZombiesInRadius(Vector3 center, float radius)
        {
            // Отдельный буфер: GiantZombie зовёт ZombiesInRadius из
            // CarFlightRoutine, а CarWreck — из своего Update; общий _buffer
            // при вложенных вызовах перезаписывался бы.
            var result = new List<IZombieUnit>();
            var gm = Gm;
            if (gm == null || gm.Director == null) return result;
            float r2 = radius * radius;
            var alive = gm.Director.Alive;
            for (int i = 0; i < alive.Count; i++)
            {
                var z = alive[i];
                if (!(z is ZombieAgent) || !z.IsAlive || z.AimPoint == null) continue;
                Vector3 d = z.AimPoint.position - center;
                d.y = 0f;
                if (d.sqrMagnitude <= r2) result.Add(Wrap(z));
            }
            return result;
        }

        /// <summary>Трупы модулю Entities наружу не выставлены (контракт трупа
        /// не публикуется) — реанимация Главврача получит свой доступ при
        /// интеграции модуля боссов. До тех пор — честный null.</summary>
        public IZombieCorpse NearestCorpse(Vector3 from, float maxDistance)
        {
            return null;
        }

        private IZombieUnit Wrap(IZombieAgent agent)
        {
            ZombieUnitAdapter adapter;
            if (!_adapters.TryGetValue(agent, out adapter))
            {
                adapter = new ZombieUnitAdapter(agent as ZombieAgent);
                _adapters[agent] = adapter;
            }
            return adapter;
        }

        // ---------------- Герой глазами боссов ----------------

        private sealed class HeroPlayerTarget : IPlayerTarget
        {
            private readonly BossWorldAdapter _owner;

            public HeroPlayerTarget(BossWorldAdapter owner) { _owner = owner; }

            private HeroAgent Hero
            {
                get { return _owner._squad != null ? _owner._squad.Hero : null; }
            }

            public Transform Transform { get { var h = Hero; return h != null ? h.transform : null; } }
            public int CurrentLane { get { var h = Hero; return h != null ? h.CurrentLane : 1; } }
            public Vector3 Position { get { var h = Hero; return h != null ? h.transform.position : Vector3.zero; } }
            public bool IsAlive { get { var h = Hero; return h != null && h.IsAlive; } }

            /// <summary>Удар в хитах: hits × урон обычного зомби. Идёт ПРЯМЫМ
            /// уроном (HeroAgent.ApplyDamage — его док называет машину Гиганта
            /// и зоны боссов прямыми источниками, минуя клон-щит).</summary>
            public void TakeHit(int hits, GameObject source)
            {
                var h = Hero;
                if (h != null) h.ApplyDamage(hits * _owner.BaseZombieHitDamage);
            }

            /// <summary>Плоский урон (машина Гиганта = 45) — прямой, мимо клон-щита.</summary>
            public void TakeFlatDamage(float amount, GameObject source)
            {
                var h = Hero;
                if (h != null) h.ApplyDamage(amount);
            }

            // Систем дебаффа прицела, ослепления брызгами и принудительного
            // перемещения героя в HeroAgent НЕТ (это механики Главврача,
            // Комбата и Раздельщика — модуль боссов спит). Честные no-op до
            // интеграции тех боссов; молча выдумывать системы здесь нельзя.
            public void ApplyAimDebuff(float duration) { }
            public void ApplySprayBlind(float duration) { }
            public void ForceMoveToLane(int lane) { }
        }

        // ---------------- Зомби глазами боссов ----------------

        private sealed class ZombieUnitAdapter : IZombieUnit
        {
            private readonly ZombieAgent _agent;

            public ZombieUnitAdapter(ZombieAgent agent) { _agent = agent; }

            public int Lane { get { return _agent.Lane; } }
            public Vector3 Position { get { return _agent.transform.position; } }
            public bool IsBoss { get { return false; } }
            public bool IsGiant { get { return _agent.IsGiant; } }
            public bool IsAlive { get { return _agent.IsAlive; } }
            public float CurrentHp { get { return _agent.CurrentHp; } }
            public float MaxHp { get { return _agent.MaxHp; } }
            public Transform AimPoint { get { return _agent.AimPoint; } }

            public float ApplyDamage(float amount, DamageInfo info)
            {
                return ((IDamageable)_agent).ApplyDamage(amount, info);
            }

            public void TakeDamage(float amount, DamageKind kind, GameObject source)
            {
                _agent.TakeDamage(amount, kind, source);
            }

            public void Kill(GameObject source)
            {
                if (_agent.IsAlive) _agent.TakeDamage(_agent.CurrentHp, DamageKind.Crushing, source);
            }

            /// <summary>Временный множитель скорости — именованный API
            /// ZombieAgent (слой внешних модификаторов интеграции Гиганта).</summary>
            public void AddSpeedModifier(string sourceId, float multiplier, float duration)
            {
                _agent.AddSpeedModifier(sourceId, multiplier, duration);
            }

            /// <summary>Зона обломка машины: РЕАЛЬНО замедляет через именованный
            /// зональный модификатор ZombieAgent (снимается RemoveSlowZone).</summary>
            public void AddSlowZone(string sourceId, float fraction)
            {
                _agent.AddZoneSlow(sourceId, fraction);
            }

            public void RemoveSlowZone(string sourceId)
            {
                _agent.RemoveZoneSlow(sourceId);
            }

            // Приманки (GatherTo) и хитового щита (AddHitShield) у ZombieAgent
            // нет — это механики Раздельщика и Фазана, модуль боссов спит.
            // Честные no-op до их интеграции.
            public void GatherTo(Vector3 point, float duration) { }
            public void AddHitShield(int hits, float duration) { }
        }
    }
}
