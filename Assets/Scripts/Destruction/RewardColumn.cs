using System;
using System.Collections;
using LastFrontier.Entities;
using LastFrontier.Gameplay;
using UnityEngine;

namespace LastFrontier.Destruction
{
    /// <summary>
    /// Колонна награды v3 (римская колонна ряда справа): HP, стадии S0–S3 и
    /// финал-развал. Слияние двух v2-объектов: HP/стадии — паттерн
    /// GateDestruction (пороги — вызов GateDestruction.StageFor, не копия),
    /// финал — паттерн ColumnCollapse.CollapseRoutine (фазы крен → масса →
    /// уборка) на общем DebrisPool.
    ///
    /// Урон — ТОЛЬКО канонический IDamageable.ApplyDamage (физический снаряд
    /// баллистики бьёт колонну так же, как зомби); событийного пути урона нет.
    /// Цифр прочности на колонне НЕТ (Q1 решён Wright): состояние читается
    /// только стадиями Stage / событием StageChanged.
    /// Силуэт награды компонент НЕ рисует — это зона UI; контракт для неё:
    /// публичные Offer и StageChanged.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class RewardColumn : MonoBehaviour, IDamageable
    {
        [Header("Визуал и развал (назначает сцена/префаб)")]
        [SerializeField] private GameObject columnStatic;   // собранная колонна; скрывается в финале
        [SerializeField] private Transform columnGroup;     // группа крена финала и подъёма ряда
        [SerializeField] private DebrisPool debrisPool;
        [SerializeField] private GameObject drumPrefab;     // барабаны ствола — средние
        [SerializeField] private GameObject capitalPrefab;  // капитель — средняя
        [SerializeField] private GameObject basePrefab;     // база/постамент — тяжёлые
        [SerializeField] private GameObject shardPrefab;    // мелкие ширды — лёгкие
        [SerializeField] private Transform[] fragmentPoints; // точки фрагментов в собранной колонне

        /// <summary>Награда этой колонны (контракт для UI-силуэта).</summary>
        public RewardOffer Offer { get; private set; }
        /// <summary>Текущая стадия разрушения S0–S3.</summary>
        public GateDamageStage Stage { get; private set; } = GateDamageStage.S0;

        /// <summary>Финал завершён и фрагменты убраны: ряд продвигается, геймплей выдаёт награду.</summary>
        public event Action<RewardColumn> Destroyed;
        /// <summary>Стадия сменилась (визуал стадий + UI).</summary>
        public event Action<GateDamageStage> StageChanged;
        /// <summary>Попадание по колонне (звук/пыль): точка, текущая стадия — как у ворот.</summary>
        public event Action<Vector3, GateDamageStage> HitFeedback;
        /// <summary>Старт финала для оружейной награды: аналог WeaponLaunchStarted
        /// колонны v2 — ствол взлетает к герою ДО падения фрагментов.</summary>
        public event Action<RewardColumn> LaunchStarted;

        // ---- IDamageable ----
        public float MaxHp { get; private set; }
        public float CurrentHp { get; private set; }
        public bool IsAlive { get; private set; }
        public Transform AimPoint { get { return transform; } }

        private Collider _collider;
        private bool _finaleRunning;
        private Vector3 _groupHome;
        private bool _homeCached;

        private void Awake()
        {
            _collider = GetComponent<Collider>();
            // Префаб не может ссылаться на объект сцены: пул ставит ряд
            // инъекцией (SetDebrisPool); фолбэк — поиск по сцене для колонн,
            // расставленных вручную.
            if (debrisPool == null) debrisPool = FindObjectOfType<DebrisPool>();
            CacheHome();
        }

        /// <summary>Инъекция общего пула обломков сцены (ряд при Instantiate).</summary>
        public void SetDebrisPool(DebrisPool pool) { debrisPool = pool; }

        // Префабы фрагментов финала — для Prewarm пула рядом/bootstrap-ом:
        // DebrisPool.Take ищет свободный фрагмент по имени именно этих префабов.
        public GameObject DrumFragmentPrefab { get { return drumPrefab; } }
        public GameObject CapitalFragmentPrefab { get { return capitalPrefab; } }
        public GameObject BaseFragmentPrefab { get { return basePrefab; } }
        public GameObject ShardFragmentPrefab { get { return shardPrefab; } }

        private void CacheHome()
        {
            if (_homeCached || columnGroup == null) return;
            _groupHome = columnGroup.localPosition;
            _homeCached = true;
        }

        /// <summary>Полная инициализация слота ряда: награда, прочность, визуал S0.</summary>
        public void Setup(RewardOffer offer, float maxHp)
        {
            Offer = offer;
            MaxHp = maxHp;
            CurrentHp = maxHp;
            IsAlive = true;
            _finaleRunning = false;
            Stage = GateDamageStage.S0;
            CacheHome();
            if (columnGroup != null)
            {
                columnGroup.localPosition = _groupHome;
                columnGroup.localRotation = Quaternion.identity;
            }
            if (columnStatic != null) columnStatic.SetActive(true);
            gameObject.SetActive(true);
        }

        /// <summary>
        /// Пропорционально изменить прочность (резиновая лента балансировщика,
        /// v3-column-balance §3.7): MaxHp и CurrentHp умножаются на factor —
        /// доля повреждений и стадия S0–S3 сохраняются. Ряд применяет при
        /// активации слота 0 к ещё не бившейся колонне; по мёртвой или
        /// финальной колонне — no-op.
        /// </summary>
        public void ScaleHp(float factor)
        {
            if (!IsAlive || _finaleRunning || factor <= 0f) return;
            if (Mathf.Approximately(factor, 1f)) return;
            MaxHp *= factor;
            CurrentHp *= factor;
        }

        /// <summary>Только активная колонна ряда принимает урон (коллайдер включён).</summary>
        public void SetTargetable(bool targetable)
        {
            if (_collider == null) _collider = GetComponent<Collider>();
            if (_collider != null) _collider.enabled = targetable && IsAlive;
        }

        // ------------------------------------------------------------------
        // Урон: один вход — ApplyDamage (DamageInfo и короткая форма ведут сюда)
        // ------------------------------------------------------------------
        public float ApplyDamage(float amount, DamageInfo info)
        {
            return ApplyDamageInternal(amount, transform.position + Vector3.up * 1.5f);
        }

        /// <summary>Короткая форма (зоны/взрывы) — тот же внутренний путь.</summary>
        public void TakeDamage(float amount, DamageKind kind, GameObject source)
        {
            ApplyDamageInternal(amount, transform.position + Vector3.up * 1.5f);
        }

        private float ApplyDamageInternal(float amount, Vector3 point)
        {
            if (!IsAlive || _finaleRunning || amount <= 0f) return 0f;
            float absorbed = Mathf.Min(amount, CurrentHp);
            CurrentHp -= amount;

            if (CurrentHp <= 0f)
            {
                CurrentHp = 0f;
                StartFinale();
                return absorbed;
            }

            GateDamageStage newStage = GateDestruction.StageFor(CurrentHp / MaxHp);
            if (newStage != Stage)
            {
                Stage = newStage;
                Action<GateDamageStage> sc = StageChanged;
                if (sc != null) sc(Stage);
            }
            Action<Vector3, GateDamageStage> hf = HitFeedback;
            if (hf != null) hf(point, Stage);
            return absorbed;
        }

        // ------------------------------------------------------------------
        // Финал: паттерн ColumnCollapse.CollapseRoutine (крен → масса → уборка)
        // ------------------------------------------------------------------
        private void StartFinale()
        {
            _finaleRunning = true;
            IsAlive = false;
            SetTargetable(false);
            // Ствол взлетает ДО падения фрагментов (как фаза B ColumnCollapse).
            if (Offer.Kind == RewardKind.Weapon)
            {
                Action<RewardColumn> ls = LaunchStarted;
                if (ls != null) ls(this);
            }
            StartCoroutine(CollapseRoutine());
        }

        private IEnumerator CollapseRoutine()
        {
            Vector3 center = columnGroup != null ? columnGroup.position : transform.position;
            float dirX = 1f; // ряд справа: крен от игрока — в сторону +x (от зоны зомби)

            // --- Фаза A (0,00–0,18): крен каркаса, первые ширды.
            SpawnShards(2, center);
            float t = 0f;
            while (t < 0.18f)
            {
                t += Time.deltaTime;
                if (columnGroup != null)
                    columnGroup.localRotation = Quaternion.Euler(0f, 0f, -dirX * 6f * Mathf.Clamp01(t / 0.18f));
                yield return null;
            }

            // --- Фаза B (0,18–0,85): основная масса — барабаны, капитель, база.
            if (columnStatic != null) columnStatic.SetActive(false);
            SpawnFragments(dirX);
            SpawnShards(3, center);
            yield return new WaitForSeconds(0.65f);

            // --- Фаза C (0,85–1,60): покой и уборка, сигнал ряду.
            yield return new WaitForSeconds(0.75f);
            if (debrisPool != null) debrisPool.ReturnAll();
            Action<RewardColumn> d = Destroyed;
            if (d != null) d(this);
        }

        private void SpawnFragments(float dirX)
        {
            if (debrisPool == null || fragmentPoints == null) return;
            for (int i = 0; i < fragmentPoints.Length; i++)
            {
                Transform p = fragmentPoints[i];
                if (p == null) continue;
                // Состав римской колонны: нижние точки — база (тяжёлая), верхняя —
                // капитель (средняя), середина — барабаны ствола (средние).
                GameObject prefab;
                FragmentMassClass mass;
                if (i == fragmentPoints.Length - 1 && capitalPrefab != null)
                {
                    prefab = capitalPrefab; mass = FragmentMassClass.Medium;
                }
                else if (i == 0 && basePrefab != null)
                {
                    prefab = basePrefab; mass = FragmentMassClass.Heavy;
                }
                else if (drumPrefab != null)
                {
                    prefab = drumPrefab; mass = FragmentMassClass.Medium;
                }
                else
                {
                    continue;
                }
                debrisPool.Take(prefab, p.position, p.rotation, mass, 0.15f,
                    new Vector3(dirX * 0.25f, 0f, 0.1f), new Vector3(0f, 0f, -dirX * 55f), 1.5f);
            }
        }

        private void SpawnShards(int count, Vector3 center)
        {
            if (debrisPool == null || shardPrefab == null) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = center + new Vector3(
                    UnityEngine.Random.Range(-0.4f, 0.4f),
                    UnityEngine.Random.Range(0.3f, 1.8f),
                    UnityEngine.Random.Range(-0.3f, 0.3f));
                debrisPool.Take(shardPrefab, pos, Quaternion.identity, FragmentMassClass.Light,
                    0.05f,
                    new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), 0.1f, UnityEngine.Random.Range(-0.3f, 0.5f)),
                    new Vector3(120f, 80f, 60f), 1.4f);
            }
        }
    }
}
