using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Core;
using LastFrontier.Entities;

namespace LastFrontier.Animation
{
    /// <summary>
    /// Визуальный свитчер увечий зомби волны (v3, концепция §4.2; закрывает
    /// остаточную дыру №2 отчёта сборщика префабов зомби).
    ///
    /// Механика увечий живёт в ZombieAgent (ролл MutilationRoller 20/10/15,
    /// SetMutilation ДО Activate, конверсия безногого в Ползуна внутри агента) —
    /// этот компонент НИЧЕГО в ней не меняет, только показывает соответствующее
    /// состояние геометрией:
    ///
    ///   Kind == Crawler            -> модель Ползуна (нативный спавн И конверсия:
    ///                               Kind меняется ровно в момент ConvertToCrawler,
    ///                               поза падения до этого идёт на стоячей модели);
    ///   Mutilation.OneArm          -> модель без одной руки;
    ///   Mutilation.TwoArms         -> модель без обеих рук;
    ///   Mutilation.OneLeg          -> модель без одной ноги;
    ///   иначе                      -> базовая модель.
    ///
    /// Как устроено:
    ///  - варианты — дети якоря Visual префаба; активен ровно один, остальные
    ///    выключены. Инстансы создаются лениво из FBX-ассетов полей ниже и
    ///    кэшируются на жизнь объекта пула (Instantiate только при первой
    ///    потребности варианта, меши ассетов общие — геометрия не дублируется).
    ///  - ProceduralRig.Bind() ищет пивоты поиском по ВСЕЙ иерархии объекта
    ///    (GetComponentsInChildren, включая неактивные), поэтому активный
    ///    вариант всегда ставится первым ребёнком якоря (sibling index 0) —
    ///    его пивоты находятся первыми; после каждой смены риг перепривязывается
    ///    (Bind переснимает и rest-позу варианта).
    ///  - Поля культей ZombiePoseDriver (ArmStump/LegStump) синхронизируются со
    ///    сменой модели: драйвер считает позу культи по ним, а не по геометрии.
    ///    Стороны — замер FBX скульптора (modelling-v3/per-model/ZombieBase):
    ///    у ZombieOneArm культя ЛЕВОЙ руки (armFoL отсутствует, armUpL — культя
    ///    со шрамом/кровью/костью), у ZombieOneLeg — ЛЕВОЙ ноги (legShL нет).
    ///    У TwoArms ArmStump остаётся None: позу безрукого драйвер ведёт веткой
    ///    по agent.MissingArms >= 2.
    ///  - Синхронизация — опросом состояния агента в Update (тот же паттерн,
    ///    что у ZombiePoseDriver: источник истины — агент) + подписка на
    ///    ZombieAgent.ConvertedToCrawler для смены в том же кадре, что и Kind.
    ///    Смена только при расхождении состояния — в обычном кадре это одно
    ///    сравнение enum.
    ///  - Пул: ObjectPool.Release делает SetActive(false) -> OnDisable сбрасывает
    ///    визуал в Normal (модель, культИ драйвера, привязка рига), чтобы
    ///    следующий спавн из пула не унаследовал чужое увечье. Труп визуал НЕ
    ///    сбрасывает: поза смерти драйвера читает LegStump до конца лёжки.
    ///  - Радиус коллайдера: ZombieAgent.Activate физический CapsuleCollider по
    ///    типам НЕ подстраивает, а таблица ZombieStats.BodyRadius(kind) — это
    ///    та же kind-таблица, по которой работает логика (Толстяк 0.6, остальные
    ///    0.4). Свитчер приводит радиус капсулы к этой таблице при каждой смене
    ///    состояния (включая конверсию в Ползуна) — физика перестаёт расходиться
    ///    с логическим предикатом inLane. Высота/центр капсулы не трогаются.
    ///
    /// Чужой ребёнок якоря (инстанс плейсхолдера от шага билдера
    /// EnsureZombieVisuals) свитчером гасится в Awake и не показывается никогда;
    /// если NormalModel не назначен, первый такой ребёнок усыновляется как
    /// Normal — префаб остаётся рабочим и без полей свитчера.
    /// </summary>
    [RequireComponent(typeof(ZombieAgent))]
    [RequireComponent(typeof(ProceduralRig))]
    public sealed class MutilationVisualSwitcher : MonoBehaviour
    {
        public enum VisualState { Normal = 0, OneArm = 1, TwoArms = 2, OneLeg = 3, Crawler = 4 }

        [Header("Якорь визуала (пустой ребёнок «Visual» на префабе; пусто = найти по имени)")]
        public Transform VisualAnchor;

        [Header("Модели вариантов (FBX-ассеты; корень ассета = инстанс под якорем)")]
        public GameObject NormalModel;   // Assets/Art/Models/V3/ZombieBase.fbx (sculpt)
        public GameObject OneArmModel;   // Assets/Art/Models/V3/ZombieOneArm.fbx (sculpt)
        public GameObject TwoArmsModel;  // Assets/Art/Models/V3/ZombieNoArms.fbx (sculpt)
        public GameObject OneLegModel;   // Assets/Art/Models/V3/ZombieOneLeg.fbx (sculpt)
        [Tooltip("Плейсхолдер: текущий проектный ZombieCrawler.fbx; финальный Ползун заменит файл поверх его .meta, свитчер подхватит сам.")]
        public GameObject CrawlerModel;  // Assets/Art/Models/ZombieCrawler.fbx

        [Header("Стороны культей у моделей вариантов (замер FBX: обе — левая)")]
        public ZombiePoseDriver.StumpSide OneArmModelSide = ZombiePoseDriver.StumpSide.Left;
        public ZombiePoseDriver.StumpSide OneLegModelSide = ZombiePoseDriver.StumpSide.Left;

        private ZombieAgent _agent;
        private ProceduralRig _rig;
        private ZombiePoseDriver _poseDriver;
        private CapsuleCollider _capsule;

        private GameObject _instNormal, _instOneArm, _instTwoArms, _instOneLeg, _instCrawler;
        private GameObject _foreignChild; // ребёнок якоря не от свитчера (плейсхолдер билдера)
        private VisualState _current;
        private bool _hasCurrent;
        private bool _warnedMissing;

        /// <summary>Текущий показанный вариант (диагностика/тесты).</summary>
        public VisualState Current { get { return _current; } }

        private void Awake()
        {
            _agent = GetComponent<ZombieAgent>();
            _rig = GetComponent<ProceduralRig>();
            _poseDriver = GetComponent<ZombiePoseDriver>();
            _capsule = GetComponent<CapsuleCollider>();

            if (VisualAnchor == null) VisualAnchor = transform.Find("Visual");
            if (VisualAnchor != null)
            {
                // Чужой инстанс плейсхолдера: гасим раз и навсегда — якорем
                // владеет свитчер. Первый ребёнок запоминаем как fallback Normal.
                for (int i = 0; i < VisualAnchor.childCount; i++)
                {
                    GameObject child = VisualAnchor.GetChild(i).gameObject;
                    if (_foreignChild == null) _foreignChild = child;
                    child.SetActive(false);
                }
            }
        }

        private void OnEnable()
        {
            if (_agent != null) _agent.ConvertedToCrawler += HandleConvertedToCrawler;
            Refresh();
        }

        private void OnDisable()
        {
            if (_agent != null) _agent.ConvertedToCrawler -= HandleConvertedToCrawler;
            ResetToNormal();
        }

        private void Update()
        {
            Refresh();
        }

        /// <summary>Принудительная синхронизация визуала с состоянием агента
        /// (Update зовёт каждый кадр; смена — только при расхождении).</summary>
        public void Refresh()
        {
            if (_agent == null || VisualAnchor == null) return;
            VisualState desired = DesiredState();
            if (!_hasCurrent || desired != _current) ApplyVisual(desired);
            SyncColliderRadius();
        }

        private VisualState DesiredState()
        {
            // Ползун — по Kind, не по флагу конверсии: Kind меняется ровно в
            // ConvertToCrawler (до этого безногий падает на стоячей модели —
            // поза цепочки PoseFallTransition на неё и рассчитана), а нативный
            // спавн Kind=Crawler получает модель Ползуна сразу.
            if (_agent.Kind == ZombieKind.Crawler) return VisualState.Crawler;
            switch (_agent.Mutilation)
            {
                case Mutilation.OneArm: return VisualState.OneArm;
                case Mutilation.TwoArms: return VisualState.TwoArms;
                case Mutilation.OneLeg: return VisualState.OneLeg;
                default: return VisualState.Normal;
            }
        }

        private void HandleConvertedToCrawler(ZombieAgent agent)
        {
            // Kind уже Crawler в момент события — DesiredState даст то же,
            // но событие гарантирует смену в этом же кадре, без ожидания Update.
            ApplyVisual(VisualState.Crawler);
            SyncColliderRadius();
        }

        private void ApplyVisual(VisualState state)
        {
            GameObject inst = EnsureInstance(state);
            if (inst == null && state != VisualState.Normal)
            {
                // Вариант не назначен/не импортирован — честный откат на базу,
                // а не невидимый зомби.
                if (!_warnedMissing)
                {
                    _warnedMissing = true;
                    Debug.LogWarning("[MutilationVisualSwitcher] модель варианта " + state +
                        " не назначена на " + name + " — показываю базовую.", this);
                }
                state = VisualState.Normal;
                inst = EnsureInstance(state);
            }

            GameObject prev = _hasCurrent ? InstanceOf(_current) : null;
            if (prev != null && prev != inst) prev.SetActive(false);
            if (inst != null)
            {
                inst.SetActive(true);
                // Пивоты активного варианта обязаны находиться ПЕРВЫМИ:
                // ProceduralRig.Find идёт по иерархии вглубь по порядку детей.
                inst.transform.SetSiblingIndex(0);
            }

            SyncStumpFields(state);
            _current = state;
            _hasCurrent = true;
            // Rest-поза и пивоты — от нового активного варианта.
            if (_rig != null) _rig.Bind();
        }

        private void ResetToNormal()
        {
            // Возврат в пул: гасим вариант увечия, возвращаем базу и чистые
            // поля культей. Инстансы не создаём (объект и так выключается).
            GameObject prev = _hasCurrent ? InstanceOf(_current) : null;
            if (prev != null && prev != _instNormal) prev.SetActive(false);
            if (_instNormal != null)
            {
                _instNormal.SetActive(true);
                _instNormal.transform.SetSiblingIndex(0);
            }
            SyncStumpFields(VisualState.Normal);
            _current = VisualState.Normal;
            _hasCurrent = true;
            if (_rig != null && _instNormal != null) _rig.Bind();
        }

        private GameObject InstanceOf(VisualState state)
        {
            switch (state)
            {
                case VisualState.OneArm: return _instOneArm;
                case VisualState.TwoArms: return _instTwoArms;
                case VisualState.OneLeg: return _instOneLeg;
                case VisualState.Crawler: return _instCrawler;
                default: return _instNormal;
            }
        }

        private GameObject EnsureInstance(VisualState state)
        {
            switch (state)
            {
                case VisualState.OneArm:
                    if (_instOneArm == null) _instOneArm = CreateInstance(OneArmModel);
                    return _instOneArm;
                case VisualState.TwoArms:
                    if (_instTwoArms == null) _instTwoArms = CreateInstance(TwoArmsModel);
                    return _instTwoArms;
                case VisualState.OneLeg:
                    if (_instOneLeg == null) _instOneLeg = CreateInstance(OneLegModel);
                    return _instOneLeg;
                case VisualState.Crawler:
                    if (_instCrawler == null) _instCrawler = CreateInstance(CrawlerModel);
                    return _instCrawler;
                default:
                    if (_instNormal == null)
                    {
                        _instNormal = CreateInstance(NormalModel);
                        // Fallback без назначенной базы: усыновить плейсхолдер билдера.
                        if (_instNormal == null) _instNormal = _foreignChild;
                    }
                    return _instNormal;
            }
        }

        private GameObject CreateInstance(GameObject model)
        {
            if (model == null || VisualAnchor == null) return null;
            GameObject inst = Object.Instantiate(model, VisualAnchor);
            inst.name = model.name; // без "(Clone)": стабильные имена детей якоря
            inst.SetActive(false);
            return inst;
        }

        private void SyncStumpFields(VisualState state)
        {
            if (_poseDriver == null) return;
            switch (state)
            {
                case VisualState.OneArm:
                    _poseDriver.ArmStump = OneArmModelSide;
                    _poseDriver.LegStump = ZombiePoseDriver.StumpSide.None;
                    break;
                case VisualState.OneLeg:
                    _poseDriver.ArmStump = ZombiePoseDriver.StumpSide.None;
                    _poseDriver.LegStump = OneLegModelSide;
                    break;
                default:
                    // Normal / TwoArms / Crawler: у TwoArms позу ведёт ветка
                    // MissingArms >= 2 в драйвере, у Ползуна культИ позой не читаются.
                    _poseDriver.ArmStump = ZombiePoseDriver.StumpSide.None;
                    _poseDriver.LegStump = ZombiePoseDriver.StumpSide.None;
                    break;
            }
        }

        private void SyncColliderRadius()
        {
            if (_capsule == null || _agent == null) return;
            float r = ZombieStats.BodyRadius(_agent.Kind);
            if (!Mathf.Approximately(_capsule.radius, r)) _capsule.radius = r;
        }
    }
}
