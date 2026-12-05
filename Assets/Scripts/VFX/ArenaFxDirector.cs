using LastFrontier.Bosses;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastFrontier.VFX
{
    /// <summary>
    /// Директор VFX АРЕН боссов (VFX-художник №4, второй пак): эффекты мест, а не взрывов.
    /// Взрывы — зона ExplosionFxDirector, этот файл их НЕ дублирует и не трогает.
    ///
    /// Состав по аренам:
    ///  • Танцор 🎭 — объёмные конусы прожекторов с 6 боковых стоек: телеграф тёплым
    ///    #FFF2CC (конус + пятно на земле + вспышка корпуса), удар — ярко-белым;
    ///    пыль в луче (общий эмиттер FxBeamDust). Тройная привязка «корпус → луч → зона»
    ///    по models-arenas-rebuild §72: игрок видит, КАКОЙ прожектор бьёт.
    ///    Источники событий: DancerBoss.TelegraphZone / ZoneStrike.
    ///  • Молотобоец 🔨 / Комбат 🚒 — горн и тлеющее депо: тлеющие точки и языки пламени
    ///    на якорях арены (FxEmbers + 2 билборда пламени), искры удара молота
    ///    (HammerBoss.SlamLanded), дымовая завеса Комбата (TelegraphStarted "SmokeVeil" —
    ///    код босса прямо говорит «визуал вешает внешний слой»), струя пара из сорванного
    ///    баллона (BossEvents.WeakPointDestroyed, weak_balloon).
    ///  • Фазан ⚡ — электрические дуги ломаными линиями (пул LineRenderer): дуговая
    ///    завеса (FazanBoss.CurtainTelegraph / CurtainArcFlash), КЗ-залп по линии после
    ///    телеграфа "ShortCircuit", потрескивание живых луж (FazanBoss.Puddles.IsLive),
    ///    дуговой взрыв трансформатора (weak_transformer_*), искры подпитки ("BuffZombie").
    ///  • Сеятель 🌱 — облака спор/пыльцы: общий эмиттер FxSpores + наземные диски зон.
    ///    Точный вход — публичный PlaySporeCloud(pos, radius, life); встроенный фолбэк
    ///    по телеграфу "SowSpores" ставит облако главной линии детерминированно
    ///    (та же формула, что SeedLane босса); вторую линию фазы 2 фолбэк НЕ рисует —
    ///    её ставит только точный вызов (см. отчёт, интеграция одной строкой).
    ///
    /// Система полностью автономна (паттерн ExplosionFxDirector): пулы преаллочены в
    /// Awake из процедурной геометрии/текстур, Instantiate в рантайме нет, активных
    /// объектов — фиксированные массивы, обновление — один Update, без корутин.
    /// НИ ОДНОГО Light: свет арен — emissive и аддитивные спрайты (канон §2.1
    /// арт-дирекшн; урок 3 FPS из performance-budget).
    ///
    /// Бюджеты A55 (performance-budget §2.2/§3, v3-vfx-tech §7): босс на арене один,
    /// поэтому системы арен не складываются: худший случай одной арены — Танцор:
    /// ≤7 draw calls (2 конуса × (конус+пятно+вспышка) + пыль). Частицы по эмиттерам:
    /// BeamDust 120 + Embers 90 + Sparks 240 + ArenaSmoke 200 + Spores 420 = 1070 —
    /// это СУММА maxParticles всех эмиттеров; одновременно живых в одной арене ≤ ~450.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArenaFxDirector : MonoBehaviour
    {
        [Tooltip("Масштаб деградации от системы производительности: режет только rate эмиссий. Конусы, дуги и диски зон не отключаются никогда — это обратная связь урона.")]
        [Range(0.35f, 1f)]
        public float QualityScale = 1f;

        [Tooltip("Корпуса прожекторов арены Танцора (необязательно): пусто = виртуальные стойки по бокам поля. Если заданы — луч идёт от ближайшего корпуса к зоне.")]
        public Transform[] SpotlightFixtures;

        [Tooltip("Якоря тления/горна арен Молотобойца и Комбата (необязательно): устья горна, тлеющие точки депо. Пусто = две точки по бокам арены.")]
        public Transform[] EmberAnchors;

        [Tooltip("Фолбэк облаков Сеятеля по телеграфу SowSpores (только главная линия). Выключить, когда SeedLane босса дёргает PlaySporeCloud напрямую.")]
        public bool SowerAutoClouds = true;

        // --- Капы пулов и эмиттеров ---
        private const int ConeCap = 3;        // Танцор: ZonesPerStrike = 2, +1 запас
        private const int ArcCap = 3;         // завеса + КЗ + трансформатор
        private const int GlintCap = 4;       // наземные блики: дуги, лужи, удар молота
        private const int CloudCap = 4;       // Сеятель: цикл 3.2 с при жизни 6 с = ≤2 живых, ×2 запас
        private const int FlameCap = 2;       // языки пламени горна
        private const int PendingCap = 8;     // отложенные срабатывания (КЗ, облако спор)

        private const int BeamDustMaxParticles = 120;
        private const int EmbersMaxParticles = 90;
        private const int SparksMaxParticles = 240;
        private const int ArenaSmokeMaxParticles = 200;
        private const int SporesMaxParticles = 420;

        private const float StrikeFlashSeconds = 0.22f;  // длительность яркой фазы удара прожектора
        private const float ConeTelegraphAlpha = 0.32f;
        private const float ConeStrikeAlpha = 0.95f;
        private const float ConeBaseRadius = 1.25f;      // радиус пятна луча на земле

        private static readonly Color TelegraphColor = new Color(1f, 0.949f, 0.8f, 1f);   // #FFF2CC
        private static readonly Color StrikeColor = new Color(1f, 0.973f, 0.902f, 1f);    // #FFF8E6
        private static readonly Color ArcColor = new Color(0.847f, 0.925f, 1f, 1f);       // #D8ECFF
        private static readonly Color SporeDiscColor = new Color(0.467f, 0.506f, 0.235f, 1f); // #77813C
        private static readonly Color DustColor = new Color(0.725f, 0.698f, 0.643f, 1f);    // #B9B2A4
        private static readonly Color VeilColor = new Color(0.4f, 0.412f, 0.427f, 1f);      // #66696D

        // ---------------------------------------------------------------
        // Состояние подсистем (фиксированные массивы, без корутин)
        // ---------------------------------------------------------------

        private struct ConeSlot
        {
            public GameObject Root;        // стоит в точке корпуса прожектора
            public MeshRenderer Cone;
            public Material ConeMat;
            public GameObject Spot;        // пятно света на земле (мировой объект)
            public MeshRenderer SpotRenderer;
            public Material SpotMat;
            public GameObject Glow;        // вспышка корпуса (билборд)
            public MeshRenderer GlowRenderer;
            public Material GlowMat;
            public bool Active;
            public int Lane;
            public int Mode;               // 1 = телеграф, 2 = удар
            public float StrikeUntil;
            public float Phase;            // фаза покачивания луча
            public Vector3 Fixture;
            public Vector3 Target;
        }

        private struct ArcSlot
        {
            public LineRenderer Line;
            public Material Mat;
            public Vector3[] Points;
            public bool Active;
            public Vector3 A;
            public Vector3 B;
            public float Lift;             // высота дуги над прямой A→B
            public float Alpha;
            public float Until;
            public float NextJitterAt;
        }

        private struct GlintSlot
        {
            public GameObject Root;
            public Material Mat;
            public bool Active;
            public float Age;
            public float Life;
            public float PeakAlpha;
        }

        private struct CloudSlot
        {
            public GameObject Disc;
            public Material DiscMat;
            public bool Active;
            public Vector3 Pos;
            public float Radius;
            public float Until;
            public float EmitAcc;
            public float Seed;
        }

        private struct FlameSlot
        {
            public GameObject Root;
            public MeshRenderer Renderer;
            public Material Mat;
            public bool Active;
            public Vector3 Pos;
            public float BaseScale;
            public float Phase;
        }

        private struct Pending
        {
            public bool Active;
            public float At;
            public int Kind;               // 0 = КЗ-залп Фазана, 1 = облако Сеятеля (фолбэк)
            public int Lane;
        }

        private readonly ConeSlot[] _cones = new ConeSlot[ConeCap];
        private readonly ArcSlot[] _arcs = new ArcSlot[ArcCap];
        private readonly GlintSlot[] _glints = new GlintSlot[GlintCap];
        private readonly CloudSlot[] _clouds = new CloudSlot[CloudCap];
        private readonly FlameSlot[] _flames = new FlameSlot[FlameCap];
        private readonly Pending[] _pending = new Pending[PendingCap];

        private ParticleSystem _beamDust;
        private ParticleSystem _embers;
        private ParticleSystem _sparks;
        private ParticleSystem _arenaSmoke;
        private ParticleSystem _spores;

        private Mesh _coneMesh;
        private Mesh _groundQuad;
        private Mesh _billboardQuad;
        private Texture2D _beamTex;
        private Texture2D _radialTex;
        private Texture2D _smokeTex;
        private Texture2D _sparkTex;
        private Texture2D _sporeTex;
        private Camera _camera;
        private bool _built;

        // Текущий босс и типизированные ссылки (события боссов — инстансные).
        private BossBase _boss;
        private DancerBoss _dancer;
        private HammerBoss _hammer;
        private FazanBoss _fazan;
        private KombatBoss _kombat;
        private SowerBoss _sower;

        private bool _fireArenaActive;         // Молотобоец/Комбат на арене: тление и пламя живут
        private readonly Vector3[] _emberPoints = new Vector3[4];
        private int _emberPointCount;
        private float _emberAcc;
        private float _forgeSmokeAcc;

        private bool _veilActive;              // дымовая завеса Комбата
        private float _veilUntil;
        private float _veilAcc;

        private bool _steamActive;             // струя пара из сорванного баллона
        private float _steamUntil;
        private float _steamAcc;
        private Vector3 _steamPos;

        private float _chargeSparksUntil;      // искры телеграфа Фазана (КЗ/подпитка)
        private float _chargeAcc;
        private float _puddleTimer;

        // ---------------------------------------------------------------
        // Жизненный цикл
        // ---------------------------------------------------------------

        private void Awake()
        {
            BuildResources();
            BuildEmitters();
            BuildConePool();
            BuildArcPool();
            BuildGlintPool();
            BuildCloudPool();
            BuildFlamePool();
            _camera = Camera.main;
            _built = true;
        }

        private void OnEnable()
        {
            BossEvents.BossSpawned += HandleBossSpawned;
            BossEvents.BossDefeated += HandleBossDefeated;
            BossEvents.WeakPointDestroyed += HandleWeakPointDestroyed;
        }

        private void OnDisable()
        {
            BossEvents.BossSpawned -= HandleBossSpawned;
            BossEvents.BossDefeated -= HandleBossDefeated;
            BossEvents.WeakPointDestroyed -= HandleWeakPointDestroyed;
            UnwireBoss();
            ClearAllFx();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < ConeCap; i++)
            {
                if (_cones[i].ConeMat != null) Destroy(_cones[i].ConeMat);
                if (_cones[i].SpotMat != null) Destroy(_cones[i].SpotMat);
                if (_cones[i].GlowMat != null) Destroy(_cones[i].GlowMat);
            }
            for (int i = 0; i < ArcCap; i++)
                if (_arcs[i].Mat != null) Destroy(_arcs[i].Mat);
            for (int i = 0; i < GlintCap; i++)
                if (_glints[i].Mat != null) Destroy(_glints[i].Mat);
            for (int i = 0; i < CloudCap; i++)
                if (_clouds[i].DiscMat != null) Destroy(_clouds[i].DiscMat);
            for (int i = 0; i < FlameCap; i++)
                if (_flames[i].Mat != null) Destroy(_flames[i].Mat);
            DestroyMaterialOf(_beamDust);
            DestroyMaterialOf(_embers);
            DestroyMaterialOf(_sparks);
            DestroyMaterialOf(_arenaSmoke);
            DestroyMaterialOf(_spores);
            if (_coneMesh != null) Destroy(_coneMesh);
            if (_groundQuad != null) Destroy(_groundQuad);
            if (_billboardQuad != null) Destroy(_billboardQuad);
            if (_beamTex != null) Destroy(_beamTex);
            if (_radialTex != null) Destroy(_radialTex);
            if (_smokeTex != null) Destroy(_smokeTex);
            if (_sparkTex != null) Destroy(_sparkTex);
            if (_sporeTex != null) Destroy(_sporeTex);
        }

        private static void DestroyMaterialOf(ParticleSystem ps)
        {
            if (ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r != null && r.sharedMaterial != null) Destroy(r.sharedMaterial);
        }

        // ---------------------------------------------------------------
        // Подписки на босса (паттерн BossTelegraphZones: один живой босс)
        // ---------------------------------------------------------------

        private void HandleBossSpawned(BossBase boss)
        {
            UnwireBoss();
            ClearAllFx();
            _boss = boss;
            _dancer = boss as DancerBoss;
            _hammer = boss as HammerBoss;
            _fazan = boss as FazanBoss;
            _kombat = boss as KombatBoss;
            _sower = boss as SowerBoss;

            if (_boss != null) _boss.TelegraphStarted += HandleTelegraphStarted;
            if (_dancer != null)
            {
                _dancer.TelegraphZone += HandleTelegraphZone;
                _dancer.ZoneStrike += HandleZoneStrike;
            }
            if (_hammer != null) _hammer.SlamLanded += HandleSlamLanded;
            if (_fazan != null)
            {
                _fazan.CurtainTelegraph += HandleCurtainTelegraph;
                _fazan.CurtainArcFlash += HandleCurtainArcFlash;
            }

            _fireArenaActive = _hammer != null || _kombat != null;
            SetupEmberPoints();
            SetupFlames();
        }

        private void HandleBossDefeated(BossBase boss)
        {
            if (boss != _boss) return;
            UnwireBoss();
            ClearAllFx();
        }

        private void UnwireBoss()
        {
            if (_boss != null) _boss.TelegraphStarted -= HandleTelegraphStarted;
            if (_dancer != null)
            {
                _dancer.TelegraphZone -= HandleTelegraphZone;
                _dancer.ZoneStrike -= HandleZoneStrike;
            }
            if (_hammer != null) _hammer.SlamLanded -= HandleSlamLanded;
            if (_fazan != null)
            {
                _fazan.CurtainTelegraph -= HandleCurtainTelegraph;
                _fazan.CurtainArcFlash -= HandleCurtainArcFlash;
            }
            _boss = null;
            _dancer = null;
            _hammer = null;
            _fazan = null;
            _kombat = null;
            _sower = null;
            _fireArenaActive = false;
        }

        private void ClearAllFx()
        {
            for (int i = 0; i < ConeCap; i++) DeactivateCone(i);
            for (int i = 0; i < ArcCap; i++)
            {
                _arcs[i].Active = false;
                if (_arcs[i].Line != null) _arcs[i].Line.gameObject.SetActive(false);
            }
            for (int i = 0; i < GlintCap; i++)
            {
                _glints[i].Active = false;
                if (_glints[i].Root != null) _glints[i].Root.SetActive(false);
            }
            for (int i = 0; i < CloudCap; i++)
            {
                _clouds[i].Active = false;
                if (_clouds[i].Disc != null) _clouds[i].Disc.SetActive(false);
            }
            for (int i = 0; i < FlameCap; i++)
            {
                _flames[i].Active = false;
                if (_flames[i].Root != null) _flames[i].Root.SetActive(false);
            }
            for (int i = 0; i < PendingCap; i++) _pending[i].Active = false;
            _veilActive = false;
            _steamActive = false;
            _chargeSparksUntil = 0f;
        }

        // ---------------------------------------------------------------
        // Телеграфы по именам атак (BossBase.TelegraphStarted)
        // ---------------------------------------------------------------

        private void HandleTelegraphStarted(BossBase boss, string attack)
        {
            if (!_built || boss != _boss) return;
            switch (attack)
            {
                case "SmokeVeil":
                    // Комбат уходит в дым на SmokeVeilSeconds (фаза 2): плотная завеса
                    // вокруг босса; позиция читается каждый кадр — босс меняет линию внутри.
                    _veilActive = true;
                    _veilUntil = Time.time + (_kombat != null ? _kombat.SmokeVeilSeconds : 4f);
                    _veilAcc = 0f;
                    break;

                case "ShortCircuit":
                    // КЗ Фазана: телеграф 0.7 с — искры на клещах у груди; залп — дуга
                    // по линии босса в момент конца телеграфа (события удара нет —
                    // откладываем по публичному полю босса).
                    _chargeSparksUntil = Time.time + (_fazan != null ? _fazan.ShortCircuitTelegraphSeconds : 0.7f);
                    _chargeAcc = 0f;
                    Schedule(0, _fazan != null ? _fazan.ShortCircuitTelegraphSeconds : 0.7f, _boss != null ? _boss.Lane : 1);
                    break;

                case "BuffZombie":
                    // Подпитка: выпад кабелем 0.5 с — искры на конце кабеля у босса.
                    _chargeSparksUntil = Time.time + 0.5f;
                    _chargeAcc = 0f;
                    break;

                case "SowSpores":
                    // Фолбэк главной линии: SeedLane босса сеет в линию героя на
                    // (LaneX, 0, HeroLineZ − 1.2) после телеграфа — повторяем формулу.
                    if (SowerAutoClouds && _sower != null)
                        Schedule(1, _sower.SowTelegraphSeconds, -1);
                    break;
            }
        }

        private void Schedule(int kind, float delay, int lane)
        {
            for (int i = 0; i < PendingCap; i++)
            {
                if (_pending[i].Active) continue;
                _pending[i].Active = true;
                _pending[i].At = Time.time + delay;
                _pending[i].Kind = kind;
                _pending[i].Lane = lane;
                return;
            }
        }

        private void TickPending()
        {
            float now = Time.time;
            for (int i = 0; i < PendingCap; i++)
            {
                if (!_pending[i].Active || now < _pending[i].At) continue;
                _pending[i].Active = false;
                if (_boss == null || !_boss.IsAlive) continue;

                if (_pending[i].Kind == 0)
                {
                    // КЗ-залп: дуга от груди босса к рубежу по его линии.
                    Vector3 from = _boss.transform.position + new Vector3(0f, 1.35f, 0f);
                    Vector3 to = new Vector3(_boss.World.LaneX(_pending[i].Lane), 0.7f,
                        _boss.World.HeroLineZ + 0.4f);
                    PlayArc(from, to, 0.55f, 0.18f, 1f);
                    SpawnGlint(to + new Vector3(0f, -0.68f, 0f), 2.6f, 0.2f, ArcColor, 0.5f);
                }
                else if (_pending[i].Kind == 1 && _sower != null)
                {
                    var w = _sower.World;
                    if (w == null || w.Player == null) continue;
                    Vector3 pos = new Vector3(w.LaneX(w.Player.CurrentLane), 0f, w.HeroLineZ - 1.2f);
                    PlaySporeCloud(pos, _sower.CloudRadius, _sower.CloudLifetime);
                }
            }
        }

        // ---------------------------------------------------------------
        // ТАНЦОР: конусы прожекторов
        // ---------------------------------------------------------------

        private void HandleTelegraphZone(int lane)
        {
            if (!_built || _boss == null) return;
            int idx = FindCone(lane);
            if (idx < 0) idx = TakeCone();
            if (idx < 0) return;
            var w = _boss.World;
            Vector3 target = new Vector3(w.LaneX(lane), 0f, w.HeroLineZ - 1.0f);
            _cones[idx].Active = true;
            _cones[idx].Lane = lane;
            _cones[idx].Mode = 1;
            _cones[idx].Phase = Random.Range(0f, Mathf.PI * 2f);
            _cones[idx].Fixture = ResolveFixture(target, idx);
            _cones[idx].Target = target;
            _cones[idx].Root.SetActive(true);
            _cones[idx].Spot.SetActive(true);
            _cones[idx].Glow.SetActive(true);
            ApplyConeVisual(idx, 0f);
        }

        private void HandleZoneStrike(int lane)
        {
            int idx = FindCone(lane);
            if (idx < 0)
            {
                // Удар без телеграфного слота (слот вытеснили): короткий конус сразу в ударе.
                HandleTelegraphZone(lane);
                idx = FindCone(lane);
                if (idx < 0) return;
            }
            _cones[idx].Mode = 2;
            _cones[idx].StrikeUntil = Time.time + StrikeFlashSeconds;
            ApplyConeVisual(idx, 0f);
        }

        private int FindCone(int lane)
        {
            for (int i = 0; i < ConeCap; i++)
                if (_cones[i].Active && _cones[i].Lane == lane) return i;
            return -1;
        }

        private int TakeCone()
        {
            for (int i = 0; i < ConeCap; i++)
                if (!_cones[i].Active) return i;
            // Все заняты: вытесняем телеграфный (не ударный) — удар важнее телеграфа.
            for (int i = 0; i < ConeCap; i++)
                if (_cones[i].Active && _cones[i].Mode == 1) return i;
            return -1;
        }

        private void DeactivateCone(int idx)
        {
            _cones[idx].Active = false;
            _cones[idx].Mode = 0;
            if (_cones[idx].Root != null) _cones[idx].Root.SetActive(false);
            if (_cones[idx].Spot != null) _cones[idx].Spot.SetActive(false);
            if (_cones[idx].Glow != null) _cones[idx].Glow.SetActive(false);
        }

        /// <summary>Точка корпуса прожектора: заданный трансформ арены (ближайший к зоне)
        /// или виртуальная стойка сбоку поля — башни/стойки стоят по бокам (арена-спека).
        /// По контракту риггера №3 точка истока луча — EMPTY beamAnchor на передней
        /// кромке линзы (+0,21 по оси корпуса): если у стойки есть потомок с этим
        /// именем, луч стартует из него, а не из корня стойки.</summary>
        private Vector3 ResolveFixture(Vector3 target, int slot)
        {
            if (SpotlightFixtures != null)
            {
                Transform best = null;
                float bestDist = float.MaxValue;
                for (int i = 0; i < SpotlightFixtures.Length; i++)
                {
                    var t = SpotlightFixtures[i];
                    if (t == null) continue;
                    float d = (t.position - target).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; best = t; }
                }
                if (best != null)
                {
                    var children = best.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < children.Length; i++)
                        if (children[i].name == "beamAnchor") return children[i].position;
                    return best.position;
                }
            }
            // Виртуальные стойки: чередуем стороны по слоту, высота стойки ~3.6 м,
            // луч идёт из-за спины босса к рубежу — читается как боковой спот.
            float side = (slot % 2 == 0) ? -1f : 1f;
            if (target.x * side < 0f) side = -side; // стойка со стороны зоны, не через всё поле
            return new Vector3(target.x + side * 4.4f, 3.6f, target.z - 6.0f);
        }

        private void ApplyConeVisual(int idx, float time)
        {
            var c = _cones[idx];
            // Лёгкое покачивание луча в телеграфе: «вращающиеся споты» третьей сцены
            // Танцора; пятно НЕ выходит за линию (амплитуда 0.25 при полуширине ~1.1).
            float sway = c.Mode == 1 ? Mathf.Sin(time * 0.9f + c.Phase) * 0.25f : 0f;
            Vector3 target = c.Target + new Vector3(sway, 0f, 0f);
            Vector3 dir = target - c.Fixture;
            float len = Mathf.Max(0.5f, dir.magnitude);

            var coneTr = c.Cone.transform;
            coneTr.position = c.Fixture;
            coneTr.rotation = Quaternion.FromToRotation(Vector3.up, dir / len);
            coneTr.localScale = new Vector3(ConeBaseRadius, len, ConeBaseRadius);

            float alpha = c.Mode == 2
                ? ConeStrikeAlpha
                : ConeTelegraphAlpha + 0.05f * Mathf.Sin(time * 7f + c.Phase);
            Color col = c.Mode == 2 ? StrikeColor : TelegraphColor;
            col.a = alpha;
            SetMaterialColor(c.ConeMat, col);

            var spotTr = c.Spot.transform;
            spotTr.position = target + new Vector3(0f, 0.025f, 0f);
            float spotD = ConeBaseRadius * 2.3f;
            spotTr.localScale = new Vector3(spotD, 1f, spotD);
            Color sc = col;
            sc.a = c.Mode == 2 ? 0.75f : 0.30f;
            SetMaterialColor(c.SpotMat, sc);

            // Вспышка корпуса в точке стойки — первый элемент тройной привязки.
            var glowTr = c.Glow.transform;
            glowTr.position = c.Fixture;
            if (_camera != null) glowTr.rotation = _camera.transform.rotation;
            float glowD = c.Mode == 2 ? 0.85f : 0.5f;
            glowTr.localScale = new Vector3(glowD, glowD, 1f);
            Color gc = col;
            gc.a = c.Mode == 2 ? 0.9f : 0.45f;
            SetMaterialColor(c.GlowMat, gc);
        }

        /// <summary>Пыль в луче: мошки в конусе активного прожектора — объём читается
        /// движением пыли, а не только прозрачным мешем.</summary>
        private void EmitBeamDust(int idx)
        {
            if (_beamDust == null) return;
            var c = _cones[idx];
            float t = Random.value;
            Vector3 axis = (c.Target - c.Fixture);
            float len = axis.magnitude;
            if (len < 0.01f) return;
            axis /= len;
            Vector3 pos = c.Fixture + axis * (len * t);
            // Случайное смещение внутри радиуса конуса на этой глубине.
            float r = ConeBaseRadius * t * 0.7f;
            pos += new Vector3(Random.Range(-r, r), Random.Range(-r, r) * 0.4f, Random.Range(-r, r));
            if (pos.y < 0.05f) pos.y = 0.05f;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = axis * 0.22f + new Vector3(0f, -0.05f, 0f),
                startLifetime = Random.Range(0.7f, 1.2f),
                startSize = Random.Range(0.04f, 0.09f),
                startColor = new Color(1f, 0.95f, 0.8f, 0.5f)
            };
            _beamDust.Emit(ep, 1);
        }

        // ---------------------------------------------------------------
        // ФАЗАН: дуги ломаными линиями + слабые места арен
        // ---------------------------------------------------------------

        /// <summary>
        /// Публичный API дуги: ломаная A→B с подъёмом Lift над прямой, жизнь Life с,
        /// Alpha — доля полной яркости. Для интегратора и внешних систем арен.
        /// </summary>
        public void PlayArc(Vector3 a, Vector3 b, float lift, float life, float alpha)
        {
            if (!_built) return;
            int idx = -1;
            for (int i = 0; i < ArcCap; i++)
                if (!_arcs[i].Active) { idx = i; break; }
            if (idx < 0) idx = 0; // все заняты: дуга — обратная связь урона, перезаписываем старейший слот
            _arcs[idx].Active = true;
            _arcs[idx].A = a;
            _arcs[idx].B = b;
            _arcs[idx].Lift = lift;
            _arcs[idx].Alpha = alpha;
            _arcs[idx].Until = Time.time + life;
            _arcs[idx].NextJitterAt = 0f;
            _arcs[idx].Line.gameObject.SetActive(true);
            JitterArc(idx);
            ApplyArcVisual(idx);
        }

        private void HandleCurtainTelegraph(int boundary)
        {
            if (_boss == null) return;
            var w = _boss.World;
            float bx = (w.LaneX(boundary) + w.LaneX(boundary + 1)) * 0.5f;
            float bossZ = _boss.transform.position.z;
            // Телеграф дуги: faint-дуга вдоль границы на время телеграфа (0.9 с) —
            // кабель воткнут, цепь «дышит» редкими пробоями до основной вспышки.
            PlayArc(new Vector3(bx, 0.15f, bossZ + 0.5f),
                    new Vector3(bx, 0.15f, w.HeroLineZ + 0.2f),
                    0.8f, _fazan != null ? _fazan.CurtainTelegraphSeconds : 0.9f, 0.22f);
        }

        private void HandleCurtainArcFlash(int boundary)
        {
            if (_boss == null) return;
            var w = _boss.World;
            float bx = (w.LaneX(boundary) + w.LaneX(boundary + 1)) * 0.5f;
            float bossZ = _boss.transform.position.z;
            // Момент опасности: полная дуга по завесе + блик по земле у рубежа.
            PlayArc(new Vector3(bx, 0.15f, bossZ + 0.5f),
                    new Vector3(bx, 0.15f, w.HeroLineZ + 0.2f),
                    1.15f, 0.16f, 1f);
            SpawnGlint(new Vector3(bx, 0f, w.HeroLineZ - 1.6f), 2.4f, 0.18f, ArcColor, 0.5f);
            EmitSparks(new Vector3(bx, 0.4f, w.HeroLineZ - 1.6f), 5, 1.6f);
        }

        private void HandleWeakPointDestroyed(WeakPoint wp)
        {
            if (!_built || wp == null) return;
            string n = !string.IsNullOrEmpty(wp.WeakPointName) ? wp.WeakPointName : wp.gameObject.name;
            Vector3 pos = wp.transform.position;

            if (n.StartsWith("weak_transformer"))
            {
                // КЗ трансформатора: две дуги вверх/вбок + сноп искр (стан босса читается).
                PlayArc(pos + new Vector3(0f, 1.2f, 0f), pos + new Vector3(0.9f, 2.6f, 0.3f), 0.3f, 0.3f, 1f);
                PlayArc(pos + new Vector3(0f, 1.2f, 0f), pos + new Vector3(-0.8f, 2.3f, -0.4f), 0.3f, 0.26f, 0.9f);
                EmitSparks(pos + new Vector3(0f, 1.0f, 0f), 26, 3.4f);
                EmitArenaSmoke(pos + new Vector3(0f, 1.2f, 0f), 3, new Color(0.23f, 0.23f, 0.24f, 0.45f), 1.1f);
            }
            else if (n == "weak_balloon")
            {
                // Баллон Комбата сорван: струя пара назад-вверх от спины босса на 0.45 с.
                _steamActive = true;
                _steamUntil = Time.time + 0.45f;
                _steamAcc = 0f;
                _steamPos = pos;
            }
        }

        /// <summary>Ломаная дуги: концы фиксированы, середина смещена фрактально —
        /// перегенерация каждые ~0.03 с даёт живое «электрическое» дрожание.</summary>
        private void JitterArc(int idx)
        {
            var pts = _arcs[idx].Points;
            Vector3 a = _arcs[idx].A;
            Vector3 b = _arcs[idx].B;
            int n = pts.Length;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                Vector3 p = Vector3.Lerp(a, b, t);
                float env = Mathf.Sin(t * Mathf.PI); // 0 на концах, 1 в середине
                p.y += _arcs[idx].Lift * env;
                if (i > 0 && i < n - 1)
                {
                    float amp = 0.28f * env + 0.05f;
                    p.x += Random.Range(-amp, amp);
                    p.y += Random.Range(-amp, amp) * 0.7f;
                    p.z += Random.Range(-amp, amp);
                }
                pts[i] = p;
            }
            _arcs[idx].Line.SetPositions(pts);
        }

        private void ApplyArcVisual(int idx)
        {
            Color c = ArcColor;
            c.a = _arcs[idx].Alpha;
            if (_arcs[idx].Mat.HasProperty("_BaseColor")) _arcs[idx].Mat.SetColor("_BaseColor", c);
            if (_arcs[idx].Mat.HasProperty("_Color")) _arcs[idx].Mat.SetColor("_Color", c);
        }

        // ---------------------------------------------------------------
        // Наземные блики (общий пул: дуги, лужи, удар молота)
        // ---------------------------------------------------------------

        private void SpawnGlint(Vector3 pos, float diameter, float life, Color color, float peakAlpha)
        {
            int idx = -1;
            for (int i = 0; i < GlintCap; i++)
                if (!_glints[i].Active) { idx = i; break; }
            if (idx < 0) return;
            _glints[idx].Active = true;
            _glints[idx].Age = 0f;
            _glints[idx].Life = Mathf.Max(0.05f, life);
            _glints[idx].PeakAlpha = peakAlpha;
            var tr = _glints[idx].Root.transform;
            tr.position = pos + new Vector3(0f, 0.028f, 0f);
            tr.localScale = new Vector3(diameter, 1f, diameter);
            _glints[idx].Root.SetActive(true);
            Color c = color;
            c.a = peakAlpha;
            SetMaterialColor(_glints[idx].Mat, c);
        }

        // ---------------------------------------------------------------
        // МОЛОТОБОЕЦ: удар молота — искры и пыль
        // ---------------------------------------------------------------

        private void HandleSlamLanded(Vector3 pos)
        {
            if (!_built) return;
            EmitSparks(pos + new Vector3(0f, 0.15f, 0f), 16, 3.6f);
            // Пыль по земле: клубы общего дымового эмиттера, цвет пыли арены.
            for (int i = 0; i < 5; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 p = pos + new Vector3(Mathf.Cos(ang) * 0.7f, 0.2f, Mathf.Sin(ang) * 0.7f);
                EmitArenaSmoke(p, 1, new Color(DustColor.r, DustColor.g, DustColor.b, 0.38f), 0.8f);
            }
            SpawnGlint(pos, 3.4f, 0.18f, new Color(1f, 0.85f, 0.6f, 1f), 0.32f);
        }

        // ---------------------------------------------------------------
        // Общие эмиссии искр и дыма арены
        // ---------------------------------------------------------------

        private void EmitSparks(Vector3 pos, int count, float speed)
        {
            if (_sparks == null) return;
            count = Mathf.Max(1, Mathf.RoundToInt(count * QualityScale));
            for (int i = 0; i < count; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float sp = speed * Random.Range(0.4f, 1f);
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = new Vector3(Mathf.Cos(ang) * sp, Random.Range(0.8f, 2.2f), Mathf.Sin(ang) * sp),
                    startLifetime = Random.Range(0.25f, 0.6f),
                    startSize = Random.Range(0.03f, 0.07f),
                    startColor = new Color(1f, 0.85f, 0.55f, 1f),
                    startRotation3D = new Vector3(0f, 0f, ang)
                };
                _sparks.Emit(ep, 1);
            }
        }

        private void EmitArenaSmoke(Vector3 pos, int count, Color color, float sizeMul)
        {
            if (_arenaSmoke == null) return;
            for (int i = 0; i < count; i++)
            {
                Color c = color;
                c.a = color.a * Random.Range(0.85f, 1.1f);
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos + new Vector3(Random.Range(-0.2f, 0.2f), 0f, Random.Range(-0.2f, 0.2f)),
                    velocity = new Vector3(Random.Range(-0.2f, 0.2f), Random.Range(0.4f, 0.8f), Random.Range(-0.2f, 0.2f)),
                    startLifetime = Random.Range(1.2f, 2.0f),
                    startSize = Random.Range(0.6f, 1.0f) * sizeMul,
                    startColor = c
                };
                _arenaSmoke.Emit(ep, 1);
            }
        }

        // ---------------------------------------------------------------
        // СЕЯТЕЛЬ: облака спор/пыльцы
        // ---------------------------------------------------------------

        /// <summary>
        /// Точный вход облака спор: позиция центра, радиус зоны (у босса 1.6),
        /// жизнь (у босса 6 с). Интеграция одной строкой из SowerBoss.SeedLane —
        /// тогда облако совпадёт с DoT-зоной и на второй линии фазы 2.
        /// </summary>
        public void PlaySporeCloud(Vector3 pos, float radius, float lifetime)
        {
            if (!_built) return;
            int idx = -1;
            float oldest = float.MaxValue;
            int oldestIdx = -1;
            for (int i = 0; i < CloudCap; i++)
            {
                if (!_clouds[i].Active) { idx = i; break; }
                if (_clouds[i].Until < oldest) { oldest = _clouds[i].Until; oldestIdx = i; }
            }
            if (idx < 0) idx = oldestIdx; // пул полон: вытесняем самое старое облако
            if (idx < 0) return;

            _clouds[idx].Active = true;
            _clouds[idx].Pos = pos;
            _clouds[idx].Radius = Mathf.Max(0.4f, radius);
            _clouds[idx].Until = Time.time + Mathf.Max(0.5f, lifetime);
            _clouds[idx].EmitAcc = 0f;
            _clouds[idx].Seed = Random.Range(0f, 100f);
            var tr = _clouds[idx].Disc.transform;
            tr.position = pos + new Vector3(0f, 0.024f, 0f);
            float d = _clouds[idx].Radius * 2f;
            tr.localScale = new Vector3(d, 1f, d);
            _clouds[idx].Disc.SetActive(true);
        }

        private void EmitSporeParticle(Vector3 center, float radius)
        {
            if (_spores == null) return;
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float rr = radius * Mathf.Sqrt(Random.value);
            // Пыльца — жёлто-зелёная, споры — серо-зелёные: два тона одним эмиттером.
            Color c = Random.value < 0.5f
                ? new Color(0.788f, 0.851f, 0.478f, 1f)   // #C9D97A пыльца
                : new Color(0.561f, 0.659f, 0.361f, 1f);  // #8FA85C споры
            c.a = Random.Range(0.45f, 0.7f);
            var ep = new ParticleSystem.EmitParams
            {
                position = center + new Vector3(Mathf.Cos(ang) * rr, Random.Range(0.06f, 0.9f), Mathf.Sin(ang) * rr),
                velocity = new Vector3(Random.Range(-0.07f, 0.07f), Random.Range(0.03f, 0.11f), Random.Range(-0.07f, 0.07f)),
                startLifetime = Random.Range(1.8f, 2.8f),
                startSize = Random.Range(0.06f, 0.15f),
                startColor = c
            };
            _spores.Emit(ep, 1);
        }

        // ---------------------------------------------------------------
        // Горн/депо: точки тления и языки пламени
        // ---------------------------------------------------------------

        private void SetupEmberPoints()
        {
            _emberPointCount = 0;
            if (EmberAnchors != null)
            {
                for (int i = 0; i < EmberAnchors.Length && _emberPointCount < _emberPoints.Length; i++)
                {
                    if (EmberAnchors[i] == null) continue;
                    _emberPoints[_emberPointCount++] = EmberAnchors[i].position;
                }
            }
            if (_emberPointCount == 0 && _boss != null)
            {
                // Фолбэк: две тлеющие точки по бокам арены у дальнего края.
                float z = _boss.World != null ? _boss.World.SpawnZ + 6f : -10f;
                _emberPoints[_emberPointCount++] = new Vector3(-4.6f, 0.25f, z);
                _emberPoints[_emberPointCount++] = new Vector3(4.6f, 0.25f, z);
            }
        }

        private void SetupFlames()
        {
            for (int i = 0; i < FlameCap; i++)
            {
                bool on = _fireArenaActive && i < _emberPointCount;
                _flames[i].Active = on;
                if (!on)
                {
                    if (_flames[i].Root != null) _flames[i].Root.SetActive(false);
                    continue;
                }
                _flames[i].Pos = _emberPoints[i] + new Vector3(0f, 0.35f, 0f);
                _flames[i].BaseScale = i == 0 ? 1.05f : 0.75f;
                _flames[i].Phase = Random.Range(0f, 10f);
                _flames[i].Root.transform.position = _flames[i].Pos;
                _flames[i].Root.SetActive(true);
            }
        }

        private void EmitEmber(Vector3 origin)
        {
            if (_embers == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = origin + new Vector3(Random.Range(-0.3f, 0.3f), 0f, Random.Range(-0.3f, 0.3f)),
                velocity = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(0.35f, 0.7f), Random.Range(-0.08f, 0.08f)),
                startLifetime = Random.Range(1.4f, 2.6f),
                startSize = Random.Range(0.03f, 0.06f),
                startColor = Random.value < 0.6f
                    ? new Color(1f, 0.72f, 0.3f, 0.9f)    // #FFB84D
                    : new Color(0.85f, 0.37f, 0.15f, 0.9f) // #D95F26
            };
            _embers.Emit(ep, 1);
        }

        // ---------------------------------------------------------------
        // Единое обновление всех подсистем
        // ---------------------------------------------------------------

        private void Update()
        {
            if (!_built) return;
            float dt = Time.deltaTime;
            float now = Time.time;
            if (_camera == null) _camera = Camera.main;

            TickPending();

            // Конусы прожекторов.
            for (int i = 0; i < ConeCap; i++)
            {
                if (!_cones[i].Active) continue;
                if (_cones[i].Mode == 2 && now >= _cones[i].StrikeUntil)
                {
                    DeactivateCone(i);
                    continue;
                }
                if (_boss == null || !_boss.IsAlive) { DeactivateCone(i); continue; }
                ApplyConeVisual(i, now);
                // Пыль в луче: 30 эмиссий/с на конус при QualityScale 1.
                float rate = 30f * QualityScale;
                if (Random.value < rate * dt) EmitBeamDust(i);
                if (Random.value < rate * dt * 0.5f) EmitBeamDust(i);
            }

            // Дуги.
            for (int i = 0; i < ArcCap; i++)
            {
                if (!_arcs[i].Active) continue;
                if (now >= _arcs[i].Until)
                {
                    _arcs[i].Active = false;
                    _arcs[i].Line.gameObject.SetActive(false);
                    continue;
                }
                if (now >= _arcs[i].NextJitterAt)
                {
                    _arcs[i].NextJitterAt = now + 0.032f;
                    JitterArc(i);
                }
            }

            // Блинки по земле.
            for (int i = 0; i < GlintCap; i++)
            {
                if (!_glints[i].Active) continue;
                _glints[i].Age += dt;
                float t = _glints[i].Age / _glints[i].Life;
                if (t >= 1f)
                {
                    _glints[i].Active = false;
                    _glints[i].Root.SetActive(false);
                    continue;
                }
                // rgb хранится в материале от спавна; по жизни меняем только альфу.
                Color c = _glints[i].Mat.HasProperty("_BaseColor") ? _glints[i].Mat.GetColor("_BaseColor") : Color.white;
                c.a = _glints[i].PeakAlpha * (1f - t);
                SetMaterialColor(_glints[i].Mat, c);
            }

            // Облака спор: эмиссия по живым слотам + пульс диска зоны.
            for (int i = 0; i < CloudCap; i++)
            {
                if (!_clouds[i].Active) continue;
                if (now >= _clouds[i].Until)
                {
                    _clouds[i].Active = false;
                    _clouds[i].Disc.SetActive(false);
                    continue;
                }
                _clouds[i].EmitAcc += dt * 16f * QualityScale;
                while (_clouds[i].EmitAcc >= 1f)
                {
                    _clouds[i].EmitAcc -= 1f;
                    EmitSporeParticle(_clouds[i].Pos, _clouds[i].Radius);
                }
                Color dc = SporeDiscColor;
                dc.a = 0.26f + 0.06f * Mathf.Sin(now * 1.7f + _clouds[i].Seed);
                SetMaterialColor(_clouds[i].DiscMat, dc);
            }

            // Пламя горна: фликер масштаба/альфы двумя несоизмеримыми синусами.
            for (int i = 0; i < FlameCap; i++)
            {
                if (!_flames[i].Active) continue;
                float f = 0.88f + 0.10f * Mathf.Sin(now * 11f + _flames[i].Phase)
                               + 0.06f * Mathf.Sin(now * 23f + _flames[i].Phase * 2f);
                var tr = _flames[i].Root.transform;
                float s = _flames[i].BaseScale;
                tr.localScale = new Vector3(s * (2f - f) * 0.62f, s * f * 1.25f, 1f);
                if (_camera != null) tr.rotation = _camera.transform.rotation;
                Color fc = new Color(1f, 0.62f, 0.24f, 0.55f + 0.25f * (f - 0.82f));
                SetMaterialColor(_flames[i].Mat, fc);
            }

            // Тление арен Молотобойца/Комбата: угольки с якорей + редкий дымок горна.
            if (_fireArenaActive && _emberPointCount > 0)
            {
                _emberAcc += dt * 7f * QualityScale;
                while (_emberAcc >= 1f)
                {
                    _emberAcc -= 1f;
                    EmitEmber(_emberPoints[Random.Range(0, _emberPointCount)]);
                }
                _forgeSmokeAcc += dt * 1.6f * QualityScale;
                while (_forgeSmokeAcc >= 1f)
                {
                    _forgeSmokeAcc -= 1f;
                    EmitArenaSmoke(_emberPoints[0] + new Vector3(0f, 0.8f, 0f), 1,
                        new Color(0.32f, 0.33f, 0.35f, 0.30f), 1.2f);
                }
            }

            // Дымовая завеса Комбата: плотный дым вокруг босса, позиция — живая.
            if (_veilActive)
            {
                if (now >= _veilUntil || _boss == null || !_boss.IsAlive) _veilActive = false;
                else
                {
                    _veilAcc += dt * 42f * QualityScale;
                    while (_veilAcc >= 1f)
                    {
                        _veilAcc -= 1f;
                        Vector3 bp = _boss.transform.position;
                        float ang = Random.Range(0f, Mathf.PI * 2f);
                        float rr = Random.Range(0.2f, 1.15f);
                        EmitArenaSmoke(bp + new Vector3(Mathf.Cos(ang) * rr, Random.Range(0.15f, 1.5f), Mathf.Sin(ang) * rr),
                            1, new Color(VeilColor.r, VeilColor.g, VeilColor.b, 0.5f), 1.35f);
                    }
                }
            }

            // Струя пара из сорванного баллона.
            if (_steamActive)
            {
                if (now >= _steamUntil) _steamActive = false;
                else if (_arenaSmoke != null)
                {
                    _steamAcc += dt * 60f;
                    while (_steamAcc >= 1f)
                    {
                        _steamAcc -= 1f;
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = _steamPos,
                            velocity = new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(1.4f, 2.4f), Random.Range(-1.8f, -1.0f)),
                            startLifetime = Random.Range(0.5f, 0.9f),
                            startSize = Random.Range(0.22f, 0.4f),
                            startColor = new Color(0.85f, 0.86f, 0.87f, 0.55f)
                        };
                        _arenaSmoke.Emit(ep, 1);
                    }
                }
            }

            // Искры телеграфов Фазана (КЗ/подпитка) — на груди/клещах босса.
            if (now < _chargeSparksUntil && _boss != null && _boss.IsAlive)
            {
                _chargeAcc += dt * 26f * QualityScale;
                while (_chargeAcc >= 1f)
                {
                    _chargeAcc -= 1f;
                    EmitSparks(_boss.transform.position + new Vector3(Random.Range(-0.15f, 0.15f), 1.35f, 0.25f), 1, 0.9f);
                }
            }

            // Живые лужи Фазана: потрескивание в ритме, близком к тикам урона (1 с).
            if (_fazan != null && _fazan.Puddles != null && _boss != null && _boss.IsAlive)
            {
                _puddleTimer -= dt;
                if (_puddleTimer <= 0f)
                {
                    _puddleTimer = 0.3f;
                    for (int i = 0; i < _fazan.Puddles.Length; i++)
                    {
                        var p = _fazan.Puddles[i];
                        if (p == null || !p.IsLive) continue;
                        EmitSparks(p.transform.position + new Vector3(0f, 0.12f, 0f), 2, 1.1f);
                        if (Random.value < 0.3f)
                            SpawnGlint(p.transform.position, 2.0f, 0.25f, ArcColor, 0.3f);
                    }
                }
            }
        }

        // ---------------------------------------------------------------
        // Сборка: ресурсы, эмиттеры, пулы (всё кодом, ноль ассетов)
        // ---------------------------------------------------------------

        private void BuildResources()
        {
            _beamTex = CreateBeamTexture();
            _radialTex = CreateRadialTexture(128, 2.0f, "Arena radial (procedural)");
            _smokeTex = CreateSmokeTexture(128);
            _sparkTex = CreateSparkTexture();
            _sporeTex = CreateRadialTexture(64, 1.3f, "Spore dot (procedural)");
            _coneMesh = CreateConeMesh();
            _groundQuad = CreateGroundQuadMesh();
            _billboardQuad = CreateBillboardQuadMesh();
        }

        private void BuildEmitters()
        {
            _beamDust = CreateEmitter("FxBeamDust", BeamDustMaxParticles, _sporeTex, false,
                gravity: 0.04f, sizeGrow: false);
            _embers = CreateEmitter("FxEmbers", EmbersMaxParticles, _sparkTex, true,
                gravity: -0.22f, sizeGrow: false);
            _sparks = CreateEmitter("FxSparks", SparksMaxParticles, _sparkTex, true,
                gravity: 0.85f, sizeGrow: false);
            _arenaSmoke = CreateEmitter("FxArenaSmoke", ArenaSmokeMaxParticles, _smokeTex, false,
                gravity: -0.08f, sizeGrow: true);
            _spores = CreateEmitter("FxSpores", SporesMaxParticles, _sporeTex, false,
                gravity: -0.02f, sizeGrow: false);
        }

        private ParticleSystem CreateEmitter(string emitterName, int maxParticles, Texture2D tex,
            bool additive, float gravity, bool sizeGrow)
        {
            var go = new GameObject(emitterName);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;              // система живёт; эмиссия — только вручную
            main.playOnAwake = false;
            main.startLifetime = 1f;       // перекрывается EmitParams
            main.startSpeed = 0f;
            main.startSize = 1f;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;    // ноль фоновой эмиссии: только Emit()

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            // Lights module ВЫКЛЮЧЕН везде — в системе нет ни одного Light (канон).
            var lights = ps.lights;
            lights.enabled = false;

            var trails = ps.trails;
            trails.enabled = false;

            var collision = ps.collision;
            collision.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = false;
            var curve = sizeGrow
                ? new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 2.3f))
                : new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.4f));
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = MakeParticleMaterial(tex, additive);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Play();
            return ps;
        }

        private void BuildConePool()
        {
            for (int i = 0; i < ConeCap; i++)
            {
                var root = new GameObject("SpotCone_" + i);
                root.transform.SetParent(transform, false);

                var coneMat = MakeUnlitMaterial(_beamTex, true, 3006);
                if (coneMat.HasProperty("_Cull")) coneMat.SetFloat("_Cull", 0f); // DoubleSide: луч виден и изнутри
                var coneGo = new GameObject("Cone");
                coneGo.transform.SetParent(root.transform, false);
                var mf = coneGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _coneMesh;
                var coneMr = coneGo.AddComponent<MeshRenderer>();
                coneMr.sharedMaterial = coneMat;
                coneMr.shadowCastingMode = ShadowCastingMode.Off;
                coneMr.receiveShadows = false;

                var spotMat = MakeUnlitMaterial(_radialTex, true, 3003);
                var spot = CreateQuadObject(null, "SpotPool_" + i, _groundQuad, spotMat);

                var glowMat = MakeUnlitMaterial(_radialTex, true, 3007);
                var glow = CreateQuadObject(null, "FixtureGlow_" + i, _billboardQuad, glowMat);

                root.SetActive(false);
                spot.gameObject.SetActive(false);
                glow.gameObject.SetActive(false);

                _cones[i].Root = root;
                _cones[i].Cone = coneMr;
                _cones[i].ConeMat = coneMat;
                _cones[i].Spot = spot.gameObject;
                _cones[i].SpotRenderer = spot;
                _cones[i].SpotMat = spotMat;
                _cones[i].Glow = glow.gameObject;
                _cones[i].GlowRenderer = glow;
                _cones[i].GlowMat = glowMat;
                _cones[i].Active = false;
                _cones[i].Lane = -1;
            }
        }

        private void BuildArcPool()
        {
            for (int i = 0; i < ArcCap; i++)
            {
                var mat = MakeUnlitMaterial(null, true, 3008);
                var go = new GameObject("FxArc_" + i);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = mat;
                lr.positionCount = 16;
                lr.startWidth = 0.05f;
                lr.endWidth = 0.03f;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.numCapVertices = 0;
                go.SetActive(false);

                _arcs[i].Line = lr;
                _arcs[i].Mat = mat;
                _arcs[i].Points = new Vector3[16];
                _arcs[i].Active = false;
            }
        }

        private void BuildGlintPool()
        {
            for (int i = 0; i < GlintCap; i++)
            {
                var mat = MakeUnlitMaterial(_radialTex, true, 3002);
                var quad = CreateQuadObject(null, "ArenaGlint_" + i, _groundQuad, mat);
                quad.gameObject.SetActive(false);
                _glints[i].Root = quad.gameObject;
                _glints[i].Mat = mat;
                _glints[i].Active = false;
            }
        }

        private void BuildCloudPool()
        {
            for (int i = 0; i < CloudCap; i++)
            {
                // Диск зоны: renderQueue 2992 — выше гари (2990), ниже подсветки
                // линии (2998) и телеграфов (3000): зона спор не спорит с телеграфами.
                var mat = MakeUnlitMaterial(_radialTex, false, 2992);
                var quad = CreateQuadObject(null, "SporeDisc_" + i, _groundQuad, mat);
                quad.gameObject.SetActive(false);
                _clouds[i].Disc = quad.gameObject;
                _clouds[i].DiscMat = mat;
                _clouds[i].Active = false;
            }
        }

        private void BuildFlamePool()
        {
            for (int i = 0; i < FlameCap; i++)
            {
                var mat = MakeUnlitMaterial(_radialTex, true, 3005);
                var quad = CreateQuadObject(null, "ForgeFlame_" + i, _billboardQuad, mat);
                quad.gameObject.SetActive(false);
                _flames[i].Root = quad.gameObject;
                _flames[i].Renderer = quad;
                _flames[i].Mat = mat;
                _flames[i].Active = false;
            }
        }

        private MeshRenderer CreateQuadObject(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            else go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        // ---------------------------------------------------------------
        // Материалы и процедурные текстуры (плейсхолдеры текстурных агентов)
        // ---------------------------------------------------------------

        private static Material MakeUnlitMaterial(Texture2D tex, bool additive, int renderQueue)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.mainTexture = tex;
            }
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // Transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend",
                additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = renderQueue;
            return m;
        }

        private static Material MakeParticleMaterial(Texture2D tex, bool additive)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.mainTexture = tex;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f); // URP Particles: 0=Alpha, 2=Additive
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend",
                additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = additive ? 3006 : 3004;
            return m;
        }

        private static void SetMaterialColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        /// <summary>Радиальный градиент: плотное ядро → прозрачный край.</summary>
        private static Texture2D CreateRadialTexture(int size, float power, string texName)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = texName };
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Pow(1f - r, power));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        /// <summary>Мягкий клуб дыма: радиальный спад + пятна шума.</summary>
        private static Texture2D CreateSmokeTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Arena smoke (procedural)" };
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float baseA = Mathf.Pow(Mathf.Clamp01(1f - r), 1.4f);
                    float blotch = 0.7f
                        + 0.18f * Mathf.Sin(x * 0.21f + y * 0.13f)
                        + 0.12f * Mathf.Sin(x * 0.07f - y * 0.19f + 2.1f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(baseA * blotch));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        /// <summary>
        /// Текстура луча: альфа сильна у корпуса (v=0) и растворяется к земле (v=1),
        /// по окружности — мягкие полосы-потёки целыми гармониками (бесшовно по u).
        /// </summary>
        private static Texture2D CreateBeamTexture()
        {
            const int w = 128, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Spot beam (procedural)" };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1); // 0 = у корпуса, 1 = у земли
                float along = Mathf.Pow(1f - v, 1.5f) * 0.85f + 0.15f * (1f - v);
                for (int x = 0; x < w; x++)
                {
                    float ang = (x / (float)w) * Mathf.PI * 2f;
                    float streak = 0.78f
                        + 0.12f * Mathf.Sin(ang * 3f + 0.7f)
                        + 0.10f * Mathf.Sin(ang * 7f + 2.9f);
                    pixels[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(along * streak));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
        }

        /// <summary>Искра: вытянутое яркое ядро с мягким ореолом (частица тянется вращением/скоростью).</summary>
        private static Texture2D CreateSparkTexture()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Spark (procedural)" };
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx * 0.35f + dy * dy));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Pow(1f - r, 1.8f));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        // ---------------------------------------------------------------
        // Процедурная геометрия
        // ---------------------------------------------------------------

        /// <summary>
        /// Открытый конус луча: вершина (r=0.09) в начале координат, ось +Y,
        /// основание (r=1) на y=1. Масштаб/поворот слота превращают его в луч
        /// корпус→зона. UV: v=0 у корпуса, v=1 у земли (градиент текстуры луча).
        /// </summary>
        private static Mesh CreateConeMesh()
        {
            const int segments = 20;
            var verts = new Vector3[segments * 2];
            var uvs = new Vector2[segments * 2];
            var tris = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                verts[i * 2] = new Vector3(ca * 0.09f, 0f, sa * 0.09f);
                verts[i * 2 + 1] = new Vector3(ca, 1f, sa);
                uvs[i * 2] = new Vector2(i / (float)segments, 0f);
                uvs[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
                int next = (i + 1) % segments;
                int t = i * 6;
                tris[t] = i * 2;
                tris[t + 1] = next * 2 + 1;
                tris[t + 2] = next * 2;
                tris[t + 3] = i * 2;
                tris[t + 4] = i * 2 + 1;
                tris[t + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = "SpotCone" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>Квад 1×1 в плоскости XZ (пятна/диски/блики по земле).</summary>
        private static Mesh CreateGroundQuadMesh()
        {
            var mesh = new Mesh { name = "ArenaGroundQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f)
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>Квад 1×1 в плоскости XY (билборды: пламя, вспышка корпуса).</summary>
        private static Mesh CreateBillboardQuadMesh()
        {
            var mesh = new Mesh { name = "ArenaBillboardQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
