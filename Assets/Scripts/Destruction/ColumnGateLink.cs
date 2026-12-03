using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Core;
using LastFrontier.Entities;
using LastFrontier.Weapons;

namespace LastFrontier.Destruction
{
    /// <summary>
    /// Связка интерактива поля: колонна-стенд и ворота в забеге.
    ///
    /// Это тот самый «модуль интерактива», на который ссылался мёртвый
    /// Combat.Shooter («прицел по колонне/воротам: темп и событие выстрела;
    /// урон — модуль интерактива»), — в проекте его НЕ существовало, поэтому
    /// GateDestruction.ApplyHit и ColumnCollapse.Collapse не вызывал никто,
    /// а события Destroyed / WeaponLaunchStarted / CollapseFinished не имели
    /// ни одного подписчика: главная механика игры была мертва.
    ///
    /// Что делает связка — только существующие пути, новых механик нет:
    ///  • старт забега: WeaponCollection.ResetRun (его больше никто не зовёт),
    ///    прочность по difficulty-spec — колонна 130×(1+t/1000),
    ///    ворота 160×(1+t/1000)×(1+0,15×взятых ворот);
    ///  • WeaponLaunchStarted → выдача предложения колоды существующими
    ///    путями: SquadCoordinator.EquipAll + WeaponCollection.RegisterCollected.
    ///    Засчёт — в момент старта полёта фазы B: отдельного компонента полёта
    ///    ствола к герою в проекте нет (визуальный пробел — см. отчёт фикса);
    ///  • CollapseFinished → регенерация: Setup по текущему времени забега +
    ///    RestoreColumn + новое предложение колоды. При EXHAUSTED — стоп:
    ///    колонну уводит ColumnExhaustedLink, RestoreColumn заблокирован им же;
    ///  • Gate.Destroyed → бонус по существующим путям (SquadCoordinator /
    ///    HeroAgent.Heal) и RaiseNewGate с выросшей прочностью;
    ///  • заполняет пустые ссылки AimController (ColumnTarget / GatesTarget /
    ///    Collection): без них зоны прицела — fallback 20%/80%, а HeroAgent
    ///    не знает объектов, к которым поворачиваться.
    ///
    /// Ссылки: инспектор сцены; пустые добираются FindObjectOfType в Awake.
    /// </summary>
    public sealed class ColumnGateLink : MonoBehaviour
    {
        [Header("Ссылки (пустые добираются поиском по сцене)")]
        public ColumnCollapse Column;
        public GateDestruction Gate;
        public WeaponCollection Collection;
        public SquadCoordinator Squad;
        public GameManager Game;
        public AimController Aim;

        private WeaponDeck _deck;
        private WeaponData _offer;
        private int _gatesTaken;
        private int _bonusCursor;
        private bool _subscribed;
        private bool _runInitialized;

        /// <summary>Текущее предложение колонны (для будущей витрины на вершине).</summary>
        public WeaponData CurrentOffer => _offer;

        /// <summary>Прочность колонны по difficulty-spec: 130 × (1 + t/1000), t — секунды забега.</summary>
        public static float ColumnMaxHp(float runSeconds) => 130f * (1f + runSeconds / 1000f);

        /// <summary>Прочность ворот по difficulty-spec: 160 × (1 + t/1000) × (1 + 0,15 × взятых ворот).</summary>
        public static float GateMaxHp(float runSeconds, int gatesTaken)
            => 160f * (1f + runSeconds / 1000f) * (1f + 0.15f * gatesTaken);

        private float RunSeconds => Game != null && Game.Director != null ? Game.Director.RunTime : 0f;

        private void Awake()
        {
            if (Column == null) Column = FindObjectOfType<ColumnCollapse>();
            if (Gate == null) Gate = FindObjectOfType<GateDestruction>();
            if (Collection == null) Collection = FindObjectOfType<WeaponCollection>();
            if (Squad == null) Squad = FindObjectOfType<SquadCoordinator>();
            if (Game == null) Game = FindObjectOfType<GameManager>();
            if (Aim == null) Aim = FindObjectOfType<AimController>();

            if (Aim != null)
            {
                if (Aim.ColumnTarget == null && Column != null) Aim.ColumnTarget = Column.transform;
                if (Aim.GatesTarget == null && Gate != null) Aim.GatesTarget = Gate.transform;
                if (Aim.Collection == null && Collection != null) Aim.Collection = Collection;
            }
        }

        private void OnEnable() => Subscribe();
        private void OnDisable() => Unsubscribe();

        private void Start()
        {
            // Каркас сцены / до первого забега: объекты уже должны быть
            // поражаемы — прочность по t=0. Настоящий старт забега
            // (HandleRunStarted) всё переустановит.
            if (!_runInitialized)
                InitializeRun();
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            if (Column != null)
            {
                Column.WeaponLaunchStarted += HandleWeaponLaunch;
                Column.CollapseFinished += HandleCollapseFinished;
            }
            if (Gate != null) Gate.Destroyed += HandleGateDestroyed;
            if (Game != null) Game.OnRunStarted += HandleRunStarted;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            _subscribed = false;
            if (Column != null)
            {
                Column.WeaponLaunchStarted -= HandleWeaponLaunch;
                Column.CollapseFinished -= HandleCollapseFinished;
            }
            if (Gate != null) Gate.Destroyed -= HandleGateDestroyed;
            if (Game != null) Game.OnRunStarted -= HandleRunStarted;
        }

        private void HandleRunStarted()
        {
            if (Collection != null) Collection.ResetRun();
            _gatesTaken = 0;
            _bonusCursor = 0;
            _deck = null; // колоды перетасуются под сброшенную коллекцию
            InitializeRun();
        }

        private void InitializeRun()
        {
            _runInitialized = true;
            if (Column != null)
            {
                Column.Setup(ColumnMaxHp(RunSeconds));
                Column.RestoreColumn();
            }
            if (Gate != null)
            {
                if (Gate.IsDestroyed && isActiveAndEnabled)
                    StartCoroutine(Gate.RaiseNewGate(GateMaxHp(RunSeconds, _gatesTaken)));
                else
                    Gate.Setup(GateMaxHp(RunSeconds, _gatesTaken));
            }
            _offer = DrawOffer();
        }

        private WeaponData DrawOffer()
        {
            if (Collection == null || Collection.Database == null || Collection.IsExhausted)
                return null;
            if (_deck == null) _deck = new WeaponDeck(Collection.Database, Collection);
            WeaponId current = WeaponId.RustyPistol;
            if (Squad != null && Squad.Hero != null && Squad.Hero.Weapon != null
                && Squad.Hero.Weapon.CurrentWeapon != null)
                current = Squad.Hero.Weapon.CurrentWeapon.Id;
            return _deck.DrawOffer(current);
        }

        private void HandleWeaponLaunch()
        {
            // Ствол улетел с вершины (фаза B развала) — выдача существующими
            // путями: отряду новый ствол, коллекции — засчёт получения.
            if (_offer == null) return;
            WeaponData granted = _offer;
            _offer = null;
            if (Squad != null) Squad.EquipAll(granted);
            if (Collection != null) Collection.RegisterCollected(granted.Id);
        }

        private void HandleCollapseFinished()
        {
            if (Column == null) return;
            if (Collection != null && Collection.IsExhausted)
                return; // 21/21: колонна не регенерирует, её уведёт ColumnExhaustedLink
            Column.Setup(ColumnMaxHp(RunSeconds));
            Column.RestoreColumn();
            _offer = DrawOffer();
        }

        private void HandleGateDestroyed()
        {
            GrantGateBonus();
            _gatesTaken++;
            if (Gate != null && isActiveAndEnabled)
                StartCoroutine(Gate.RaiseNewGate(GateMaxHp(RunSeconds, _gatesTaken)));
        }

        /// <summary>
        /// Бонус ворот — по существующим путям выдачи (SquadCoordinator,
        /// HeroAgent.Heal). ASSUMPTION: спеки фиксируют НАБОР бонусов
        /// (+100 HP, +1/+2 помощника, +25% темп, +25% урон — база знаний §7),
        /// но не их порядок; здесь — детерминированный цикл по набору: каждое
        /// разрушение даёт ровно один бонус и ни один не выпадает из ротации.
        /// Порядок — на сверку с дизайнером, числа и капы — канонические.
        /// </summary>
        private void GrantGateBonus()
        {
            if (Squad == null) return;
            switch (_bonusCursor % 5)
            {
                case 0: Squad.AddHelpers(1); break;
                case 1: Squad.AddAttackSpeedBonus(); break;
                case 2: if (Squad.Hero != null) Squad.Hero.Heal(100f); break;
                case 3: Squad.AddDamageBonus(); break;
                case 4: Squad.AddHelpers(2); break;
            }
            _bonusCursor++;
        }
    }
}
