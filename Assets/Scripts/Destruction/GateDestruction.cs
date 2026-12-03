using System;
using System.Collections;
using LastFrontier.Audio;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Destruction
{
    /// <summary>Стадии постепенного урона ворот по остатку HP (models-props-rebuild §2.4).</summary>
    public enum GateDamageStage { S0 = 0, S1 = 1, S2 = 2, S3 = 3 }

    /// <summary>
    /// Ворота: стадии урона S0–S3 + финал разрушения по §6.2 спеки пропсов.
    /// Стадии — в ПРОЦЕНТАХ остатка HP (прочность растёт +15% за поколение, проценты не плывут).
    /// Реализация стадий без роста draw calls: предгенерированные материалы створок S0/S1/S2S3,
    /// предсозданная «погнутая» геометрия на S3, перекос — поворот пивота на петлях,
    /// «дыхание» — одна пружина на группу, считается только в S3.
    /// Финал §6.2: створки+стойки+балка теряют жёсткость ОДНОВРЕМЕННО и падают вместе;
    /// замок едет вниз целым на своей створке и раскалывается ПОСЛЕДНИМ при ударе о землю.
    ///
    /// Цель оружейного стека (фикс блокера v2): реализует IWeaponTarget —
    /// снаряды/луч/потоки живого стека Weapons находят ворота через
    /// GetComponentInParent и бьют в ReceiveHit → ApplyHit. Раньше ApplyHit
    /// не вызывал НИКТО: выстрелы по воротам просто гасли о коллайдеры мира.
    /// IHeroOnlyTarget: по воротам работает только герой (дизайн v2).
    /// В TargetRegistry ворота не входят (сеть/«Ступа»/взрывы по радиусу их
    /// не трогают), для потоков регистрируются в DestructibleRegistry.
    /// </summary>
    public class GateDestruction : MonoBehaviour, IWeaponTarget, IHeroOnlyTarget
    {
        [Header("Конструкция (§2.2 спеки): пивоты на петлях, балка — отдельный узел")]
        [SerializeField] private Transform gateGroup;      // вся группа: подъём из земли / «дыхание»
        [SerializeField] private Transform postLeftPivot;  // пивот у основания стойки
        [SerializeField] private Transform postRightPivot;
        [SerializeField] private Transform beamNode;       // балка отдельным узлом на время финала
        [SerializeField] private Transform doorLeftPivot;  // пивоты створок — на петлях
        [SerializeField] private Transform doorRightPivot;
        [SerializeField] private MeshRenderer doorLeftMesh;
        [SerializeField] private MeshRenderer doorRightMesh;
        [SerializeField] private Transform lockBody;       // замок целым едет на створке
        [SerializeField] private MeshRenderer lockCore;    // латунное ядро: emissive-вспышки искр S2
        [SerializeField] private GameObject lockHalfA;     // предсозданные половинки корпуса (§2.4 п.3)
        [SerializeField] private GameObject lockHalfB;
        [SerializeField] private Light gateGlow;           // прежний точечный свет замка; новых не добавлять
        [SerializeField] private ParticleSystem goldenSparks; // золотые осколки ядра из пула частиц

        [Header("Предгенерированные стадии (§2.4 п.1–2)")]
        [SerializeField] private Material doorMatS0;       // целая белая сталь #E9EDF0
        [SerializeField] private Material doorMatS1;       // вмятины + 2 тонкие трещины
        [SerializeField] private Material doorMatS2S3;     // трещины шире, потёки ржавчины, сколы по низу
        [SerializeField] private Mesh doorStraightGeo;
        [SerializeField] private Mesh doorBentGeo;         // излом 7° по ребру жёсткости на высоте 0,9

        [Header("Пул обломков")]
        [SerializeField] private DebrisPool debrisPool;
        [SerializeField] private GameObject shardPrefab;   // белые ширды 0,10–0,25

        /// <summary>Ворота разрушены: геймплей выдаёт бонус и зовёт RaiseNewGate, когда готов.</summary>
        public event Action Destroyed;
        /// <summary>Попадание по воротам (для звука/эффектов): точка, текущая стадия.</summary>
        public event Action<Vector3, GateDamageStage> HitFeedback;

        public float MaxHp { get; private set; }
        public float Hp { get; private set; }
        public GateDamageStage Stage { get; private set; } = GateDamageStage.S0;
        public bool IsDestroyed { get; private set; }

        private int _hitsLeft, _hitsRight;      // какая створка получила больше попаданий (перекос S2)
        private float _shardCooldown;           // отваливающиеся детали S3: не чаще 1 раза в 0,15 с
        private float _springZ, _springVel, _springTilt; // «дыхание» S3: пружина на группу
        private bool _lockSparkFlash;
        private float _lockSparkT;
        private float _beamHomeY = float.NaN; // исходная высота балки (2,48), восстанавливается при подъёме новых ворот

        private static Material StageMaterial(GateDamageStage s, Material s0, Material s1, Material s2s3)
        {
            // Текстурных стадий три, а не четыре: S3 текстуально = S2, отличается геометрией (спека §2.4 п.1)
            return s == GateDamageStage.S0 ? s0 : s == GateDamageStage.S1 ? s1 : s2s3;
        }

        public void Setup(float maxHp)
        {
            MaxHp = maxHp;
            Hp = maxHp;
            ResetVisualState();
        }

        // ================= Цель оружейного стека (IWeaponTarget) =================

        public Vector3 Position => transform.position;
        public bool IsAlive => !IsDestroyed && Hp > 0f;
        bool IWeaponTarget.IsBoss => false;
        bool IWeaponTarget.IsGiant => false;
        bool IWeaponTarget.IsFatty => false;
        bool IWeaponTarget.IsAirborne => false;

        /// <summary>Попадание оружейного стека: только прямой урон контекста;
        /// замедление/заморозка/ДоТ по конструкции не действуют. HitContext точки
        /// попадания не несёт — ApplyHit получает центр ворот (перекос створок
        /// при этом считается по одной стороне; косметика, не баланс).</summary>
        public void ReceiveHit(in HitContext hit)
        {
            if (hit.Damage <= 0f) return;
            ApplyHit(hit.Damage, transform.position.x, transform.position);
        }

        private void Awake()
        {
            EnsureHitCollider();
            DestructibleRegistry.Register(this);
        }

        private void OnEnable() => DestructibleRegistry.Register(this);
        private void OnDisable() => DestructibleRegistry.Unregister(this);
        private void OnDestroy() => DestructibleRegistry.Unregister(this);

        /// <summary>Снарядам нужен коллайдер на объекте: визуальные боксы ворот
        /// коллайдеров не имеют (MaterialIntegration их сносит), поэтому хитбокс
        /// ставит сам компонент — по габаритам конструкции §2.2 (2,9 × 2,6).</summary>
        private void EnsureHitCollider()
        {
            if (GetComponent<Collider>() != null) return;
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.3f, 0f);
            box.size = new Vector3(2.9f, 2.6f, 0.4f);
        }

        private void ResetVisualState()
        {
            IsDestroyed = false;
            Stage = GateDamageStage.S0;
            _hitsLeft = _hitsRight = 0;
            _springZ = _springVel = _springTilt = 0f;
            ApplyStageVisuals(animateSkew: false);
            if (lockBody != null) lockBody.gameObject.SetActive(true);
            if (lockHalfA != null) lockHalfA.SetActive(false);
            if (lockHalfB != null) lockHalfB.SetActive(false);
            if (gateGlow != null) gateGlow.enabled = true;
        }

        /// <summary>Попадание снаряда по воротам. hitX — мировая x попадания (какая створка), point — точка.</summary>
        public void ApplyHit(float damage, float hitX, Vector3 point)
        {
            if (IsDestroyed || Hp <= 0f) return;
            Hp -= damage;

            // Счётчик попаданий по створкам: на S2 перекашивается та, что получила больше (при равенстве — левая)
            var local = gateGroup != null ? gateGroup.InverseTransformPoint(point) : point;
            if (local.x < 0f) _hitsLeft++; else _hitsRight++;

            if (Hp <= 0f)
            {
                Hp = 0f;
                StartCoroutine(FinaleRoutine());
                return;
            }

            var newStage = StageFor(Hp / MaxHp);
            if (newStage != Stage)
            {
                Stage = newStage;
                ApplyStageVisuals(animateSkew: true);
            }

            if (Stage == GateDamageStage.S2 || Stage == GateDamageStage.S3)
                SparkLock(); // замок искрит при попаданиях на S2+ (§2.4)
            if (Stage == GateDamageStage.S3)
            {
                KickBreathingSpring();      // «дыхание»: упругий откат группы от удара
                ShedShard(point);           // отваливающиеся детали с кулдауном 0,15 с
            }
            // Звук попадания по замку/воротам (ревью AV §1.6: PlayLockHit существовал без вызывающих).
            if (AudioDirector.I != null) AudioDirector.I.PlayLockHit(point);
            HitFeedback?.Invoke(point, Stage);
        }

        public static GateDamageStage StageFor(float hpFrac)
        {
            if (hpFrac > 0.75f) return GateDamageStage.S0;
            if (hpFrac > 0.50f) return GateDamageStage.S1;
            if (hpFrac > 0.25f) return GateDamageStage.S2;
            return GateDamageStage.S3;
        }

        private void ApplyStageVisuals(bool animateSkew)
        {
            var mat = StageMaterial(Stage, doorMatS0, doorMatS1, doorMatS2S3);
            if (doorLeftMesh != null) doorLeftMesh.sharedMaterial = mat;
            if (doorRightMesh != null) doorRightMesh.sharedMaterial = mat;

            bool bent = Stage == GateDamageStage.S3;
            var geo = bent ? doorBentGeo : doorStraightGeo;
            if (geo != null)
            {
                if (doorLeftMesh != null) doorLeftMesh.GetComponent<MeshFilter>().sharedMesh = geo;
                if (doorRightMesh != null) doorRightMesh.GetComponent<MeshFilter>().sharedMesh = geo;
            }

            // Перекос: S2 — одна створка 4–6° + щель; S3 — обе (8–11° и 4–6°), щель до 0,16
            bool leftWorse = _hitsLeft >= _hitsRight;
            float skewMain = Stage == GateDamageStage.S3 ? 9.5f : Stage == GateDamageStage.S2 ? 5f : 0f;
            float skewOther = Stage == GateDamageStage.S3 ? 5f : 0f;
            SetDoorSkew(doorLeftPivot, leftWorse ? skewMain : skewOther, animateSkew);
            SetDoorSkew(doorRightPivot, leftWorse ? skewOther : skewMain, animateSkew);
        }

        private void SetDoorSkew(Transform pivot, float degrees, bool animate)
        {
            if (pivot == null) return;
            var rot = pivot.localRotation.eulerAngles;
            rot.y = degrees; // поворот на петлях + приоткрытая щель у стыка
            pivot.localRotation = Quaternion.Euler(rot);
        }

        private void SparkLock()
        {
            if (lockCore == null) return;
            var m = lockCore.sharedMaterial;
            if (m != null && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(1f, 0.7f, 0.37f) * 1.6f); // вспышка ядра 0,06 с, без света
            }
            _lockSparkFlash = true;
            _lockSparkT = 0f;
        }

        private void KickBreathingSpring()
        {
            _springVel += 2.2f; // импульс отката 0,01–0,02 м по z и крен 0,5–1° (амплитуда — в Update)
        }

        private void ShedShard(Vector3 point)
        {
            if (Time.time < _shardCooldown || debrisPool == null || shardPrefab == null) return;
            _shardCooldown = Time.time + 0.15f;
            debrisPool.Take(shardPrefab, point, Quaternion.identity, FragmentMassClass.Light,
                0.06f, new Vector3(UnityEngine.Random.Range(-0.4f, 0.4f), 0.2f, UnityEngine.Random.Range(0.2f, 0.6f)),
                new Vector3(90f, 40f, 0f));
        }

        private void Update()
        {
            // «Дыхание» S3: пружина считается только в S3 и пока амплитуда > ε (спека §2.4 п.4)
            if (Stage == GateDamageStage.S3 && !IsDestroyed && gateGroup != null)
            {
                const float stiffness = 90f, damping = 8f;
                float accel = -stiffness * _springZ - damping * _springVel;
                _springVel += accel * Time.deltaTime;
                _springZ += _springVel * Time.deltaTime;
                _springZ = Mathf.Clamp(_springZ, -0.02f, 0.02f);
                _springTilt = _springZ * 40f; // 0,02 м ↔ ~0,8°
                var p = gateGroup.localPosition; p.z = _springZ; gateGroup.localPosition = p;
                var r = gateGroup.localRotation.eulerAngles; r.z = _springTilt; gateGroup.localRotation = Quaternion.Euler(r);
            }
            if (_lockSparkFlash && lockCore != null)
            {
                _lockSparkT += Time.deltaTime;
                if (_lockSparkT >= 0.06f)
                {
                    _lockSparkFlash = false;
                    var m = lockCore.sharedMaterial;
                    if (m != null && m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                }
            }
        }

        // ================= ФИНАЛ (§6.2) =================
        /// <summary>
        /// 0,00 отказ всех креплений одновременно → 0,00–0,20 единое проседание →
        /// 0,20–0,60 падение по физике §6.0 → 0,55–0,80 замок раскалывается о землю →
        /// 0,80–1,10 окно бонуса. Новые ворота поднимаются следом (RaiseNewGate).
        /// </summary>
        private IEnumerator FinaleRoutine()
        {
            IsDestroyed = true;
            Destroyed?.Invoke();
            // Звук финала: замок раскалывается + падение конструкции (ревью AV §1.6).
            if (AudioDirector.I != null)
                AudioDirector.I.PlayGateFall(gateGroup != null ? gateGroup.position : transform.position);
            if (beamNode != null && float.IsNaN(_beamHomeY)) _beamHomeY = beamNode.localPosition.y;

            // Все узлы начинают падение в одном кадре: включаем кинематику падения на пивотах.
            var fall = new FallState(this);
            float t = 0f;
            bool lockSplit = false;
            while (t < 1.1f)
            {
                t += Time.deltaTime;
                fall.Step(t);
                // Замок едет целым на створке; при ударе створок о землю (t≈0,55–0,80) — отрыв и раскол о землю
                if (!lockSplit && t >= 0.6f)
                {
                    lockSplit = true;
                    SplitLockOnGround();
                }
                yield return null;
            }
        }

        /// <summary>Кинематика финала: проседание → разгон по g=14 → покой. Отскок — классом детали по §6.0.</summary>
        private class FallState
        {
            private readonly GateDestruction _g;
            private float _postL, _postR, _beam, _doorL, _doorR; // углы/прогресс падения узлов
            private float _beamY;
            public FallState(GateDestruction g) { _g = g; _beamY = g.beamNode != null ? g.beamNode.localPosition.y : 2.48f; }

            public void Step(float t)
            {
                // 0,00–0,20: единое проседание — все повороты стартуют одновременно, медленно
                // 0,20–0,60: разгон; углы растут по квадрату времени (ускорение, не линейно)
                float k = t < 0.2f ? (t / 0.2f) * 0.08f : 0.08f + Mathf.Pow((t - 0.2f) / 0.4f, 2f) * 0.92f;
                k = Mathf.Clamp01(k);
                _postL = _postR = 82f * k;          // стойки подламываются у оснований
                _doorL = _doorR = 88f * k;          // створки заваливаются вместе со стойками
                _beam = 4f * k;                     // балка почти вертикально вниз, лёгкий крен
                if (_g.postLeftPivot != null) _g.postLeftPivot.localRotation = Quaternion.Euler(0f, 0f, _postL);
                if (_g.postRightPivot != null) _g.postRightPivot.localRotation = Quaternion.Euler(0f, 0f, -_postR);
                if (_g.doorLeftPivot != null) _g.doorLeftPivot.localRotation = Quaternion.Euler(_doorL, _g.doorLeftPivot.localRotation.eulerAngles.y, 0f);
                if (_g.doorRightPivot != null) _g.doorRightPivot.localRotation = Quaternion.Euler(_doorR, _g.doorRightPivot.localRotation.eulerAngles.y, 0f);
                if (_g.beamNode != null)
                {
                    var p = _g.beamNode.localPosition;
                    p.y = Mathf.Lerp(_beamY, 0.12f, k); // балка теряет обе опоры и падает с высоты 2,48
                    _g.beamNode.localPosition = p;
                    _g.beamNode.localRotation = Quaternion.Euler(0f, 0f, _beam);
                }
            }
        }

        private void SplitLockOnGround()
        {
            if (gateGlow != null) gateGlow.enabled = false; // гаснет в момент отрыва замка от створки
            if (lockBody != null) lockBody.gameObject.SetActive(false);
            // Половинки разлетаются как лёгкие фрагменты; ядро — золотые осколки ИМЕННО в момент удара о землю
            Vector3 groundPoint = lockBody != null ? lockBody.position : transform.position;
            groundPoint.y = 0.05f;
            if (goldenSparks != null)
            {
                var emit = new ParticleSystem.EmitParams { position = groundPoint };
                goldenSparks.Emit(emit, 14);
            }
            if (lockHalfA != null) { lockHalfA.SetActive(true); ScatterHalf(lockHalfA, -1f); }
            if (lockHalfB != null) { lockHalfB.SetActive(true); ScatterHalf(lockHalfB, 1f); }
        }

        private void ScatterHalf(GameObject half, float dir)
        {
            // Половинки замка — лёгкий класс: отскок 0,30–0,40 с быстрым затуханием даёт DebrisFragment,
            // если на половинке висит компонент пула; иначе — статичная поза на земле рядом со створкой.
            var frag = half.GetComponent<DebrisFragment>();
            if (frag != null && debrisPool != null)
            {
                frag.Activate(half.transform.position, half.transform.rotation, FragmentMassClass.Light,
                    0.05f, new Vector3(dir * 0.8f, 0.4f, 0.5f), new Vector3(120f, 60f, 0f), 1.4f);
            }
        }

        /// <summary>Новые ворота поднимаются из земли: y от −2,75 до 0, ease-out ~0,95 с, стадия S0,
        /// прочность +15% задаёт геймплей (передаёт сюда новый MaxHp).</summary>
        public IEnumerator RaiseNewGate(float newMaxHp)
        {
            if (AudioDirector.I != null)
                AudioDirector.I.PlayGateRise(gateGroup != null ? gateGroup.position : transform.position);
            // Сброс узлов финала
            if (postLeftPivot != null) postLeftPivot.localRotation = Quaternion.identity;
            if (postRightPivot != null) postRightPivot.localRotation = Quaternion.identity;
            if (doorLeftPivot != null) doorLeftPivot.localRotation = Quaternion.identity;
            if (doorRightPivot != null) doorRightPivot.localRotation = Quaternion.identity;
            if (beamNode != null)
            {
                beamNode.localRotation = Quaternion.identity;
                if (!float.IsNaN(_beamHomeY))
                {
                    var bp = beamNode.localPosition; bp.y = _beamHomeY; beamNode.localPosition = bp;
                }
            }
            Setup(newMaxHp);

            if (gateGroup == null) yield break;
            float t = 0f;
            const float dur = 0.95f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f); // ease-out
                var p = gateGroup.localPosition;
                p.y = Mathf.Lerp(-2.75f, 0f, k);
                p.z = 0f;
                gateGroup.localPosition = p;
                yield return null;
            }
            var final = gateGroup.localPosition; final.y = 0f; gateGroup.localPosition = final;
        }
    }
}
