using System;
using System.Collections;
using System.Collections.Generic;
using LastFrontier.Config;
using LastFrontier.Core;
using LastFrontier.Destruction;
using LastFrontier.Entities;
using LastFrontier.UI;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Gameplay
{
    /// <summary>
    /// Ряд колонн наград v3 (справа, x = GameConfig.RewardColumnX): видимое окно
    /// из GameConfig.RewardVisibleSlots слотов по GameConfig.RewardSlotZ.
    /// Только слот 0 — активная колонна: только у неё включён коллайдер и она
    /// принимает урон (Q2 в плане построен на «только ближняя»).
    ///
    /// Жизненный цикл: StartRun заполняет все слоты из RewardQueue;
    /// Destroyed активной → событие ColumnDestroyed (выдача — RewardGranter) →
    /// Advance: сдвиг tween ~0,45 с к герою (паттерн RaiseNewGate), на дальнем
    /// слоте разрушенная колонна переиспользуется из пула ряда и поднимается
    /// из земли ~0,95 с со следующим предложением очереди.
    /// На время Advance коллайдеры всех колонн выключены.
    /// </summary>
    public sealed class RewardColumnRow : MonoBehaviour
    {
        [Header("Ссылки (назначает сцена)")]
        [Tooltip("Префаб колонны награды (RewardColumn + визуал римской колонны)")]
        public RewardColumn ColumnPrefab;
        [Tooltip("Конфиг поля: слоты ряда и X ряда")]
        public GameConfig Config;
        [Tooltip("Очередь наград; если не задана в сцене — ставится через SetQueue до StartRun")]
        public RewardQueue Queue;

        [Header("Bootstrap забега (пустые добираются поиском по сцене)")]
        [Tooltip("Коллекция забега: Database для колоды и ResetRun на старте забега")]
        public WeaponCollection Collection;
        [Tooltip("Отряд: провайдеры текущего ствола героя и размера отряда для очереди")]
        public SquadCoordinator Squad;
        [Tooltip("Ядро игры: источник события OnRunStarted")]
        public GameManager Game;

        private readonly List<RewardColumn> _columns = new List<RewardColumn>();
        private readonly Dictionary<RewardColumn, ColumnRewardSign> _signs =
            new Dictionary<RewardColumn, ColumnRewardSign>();
        private DebrisPool _debrisPool;
        private bool _debrisPrewarmed;
        private bool _subscribed;
        private bool _advancing;
        private float _activeSince; // момент, когда активная колонна стала активной (фокус для резиновой ленты)

        /// <summary>Активная (ближняя, слот 0) колонна ряда.</summary>
        public RewardColumn ActiveColumn
        {
            get { return _columns.Count > 0 ? _columns[0] : null; }
        }

        /// <summary>Активная колонна сменилась: прицел и подсветка переезжают.</summary>
        public event Action<RewardColumn> ActiveColumnChanged;
        /// <summary>Активная колонна разрушена (финал завершён): точка выдачи награды для не-оружия.</summary>
        public event Action<RewardColumn> ColumnDestroyed;
        /// <summary>Старт финала активной колонны с оружием: ствол взлетает к герою.</summary>
        public event Action<RewardColumn> ColumnLaunchStarted;

        public void SetQueue(RewardQueue queue) { Queue = queue; }

        // ------------------------------------------------------------------
        // Bootstrap забега. Единственным конструктором колоды/очереди был
        // ColumnGateLink (связка v2) — компонент удалён из сцены сборщиком,
        // и ряд остался без StartRun. Здесь — та же роль в архитектуре v3:
        // подписка на GameManager.OnRunStarted, как у остальных систем
        // забега (EntitySpawner), без воскрешения ColumnGateLink.
        // ------------------------------------------------------------------
        private void Awake()
        {
            if (Collection == null) Collection = FindObjectOfType<WeaponCollection>();
            if (Squad == null) Squad = FindObjectOfType<SquadCoordinator>();
            if (Game == null) Game = FindObjectOfType<GameManager>();
            if (_debrisPool == null) _debrisPool = FindObjectOfType<DebrisPool>();
        }

        private void OnEnable() { Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        private void Start()
        {
            // GameManager — DontDestroyOnLoad из сцены Boot: если в Awake его
            // ещё не было видно, добираем и подписываемся здесь.
            if (Game == null)
            {
                Game = FindObjectOfType<GameManager>();
                Subscribe();
            }
        }

        private void Subscribe()
        {
            if (_subscribed || Game == null) return;
            _subscribed = true;
            Game.OnRunStarted += HandleRunStarted;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || Game == null) return;
            _subscribed = false;
            Game.OnRunStarted -= HandleRunStarted;
        }

        /// <summary>Старт забега: сброс коллекции (путь ColumnGateLink в v2 —
        /// его больше никто не звал), свежая колода под сброшенную коллекцию,
        /// очередь с провайдерами ствола героя и размера отряда, StartRun ряда.</summary>
        private void HandleRunStarted()
        {
            if (Collection != null) Collection.ResetRun();
            WeaponDeck deck = Collection != null && Collection.Database != null
                ? new WeaponDeck(Collection.Database, Collection)
                : null;
            SetQueue(new RewardQueue(deck, CurrentWeaponId, SquadSize, SquadCoordinator.MaxHelpers));
            StartRun();
        }

        private WeaponId CurrentWeaponId()
        {
            if (Squad != null && Squad.Hero != null && Squad.Hero.Weapon != null
                && Squad.Hero.Weapon.CurrentWeapon != null)
                return Squad.Hero.Weapon.CurrentWeapon.Id;
            return WeaponId.None;
        }

        private int SquadSize()
        {
            return Squad != null ? Squad.HelperCount : 0;
        }

        private float SlotZ(int slot)
        {
            if (Config != null && Config.RewardSlotZ != null && slot < Config.RewardSlotZ.Length)
                return Config.RewardSlotZ[slot];
            return 4.6f - 3.4f * slot; // fallback = значения GameConfig по умолчанию
        }

        private float RowX
        {
            get { return Config != null ? Config.RewardColumnX : 4.35f; }
        }

        private int VisibleSlots
        {
            get { return Config != null ? Config.RewardVisibleSlots : 6; }
        }

        /// <summary>Старт забега: заполнить все видимые слоты из очереди.</summary>
        public void StartRun()
        {
            StopAllCoroutines();
            _advancing = false;
            for (int i = 0; i < _columns.Count; i++)
            {
                _columns[i].Destroyed -= HandleColumnDestroyed;
                _columns[i].LaunchStarted -= HandleColumnLaunchStarted;
                Destroy(_columns[i].gameObject);
            }
            _columns.Clear();
            _signs.Clear();

            if (ColumnPrefab == null || Queue == null)
            {
                Debug.LogError("[RewardColumnRow] Не заданы ColumnPrefab или Queue — ряд не построен.");
                return;
            }

            ResolveDebrisPool();

            for (int slot = 0; slot < VisibleSlots; slot++)
            {
                RewardColumn col = Instantiate(ColumnPrefab, transform);
                col.transform.position = new Vector3(RowX, 0f, SlotZ(slot));
                col.SetDebrisPool(_debrisPool); // префаб не может ссылаться на пул сцены
                col.Destroyed += HandleColumnDestroyed;
                col.LaunchStarted += HandleColumnLaunchStarted;
                FillColumn(col);
                _columns.Add(col);
                BindSign(col); // Offer уже выставлен FillColumn → Setup
            }
            RefreshTargetable();
            RefreshSignCurrent();
            _activeSince = Time.time;
            ApplyRubberBandToActive(); // скидка, вооружённая до рестарта, — на слот 0
            // Интеграция v3 (координатор): баллистика получает активную колонну
            // только через статический провайдер HelperAimBrain — прямых ссылок
            // на геймплей у неё нет. Лямбда читает ActiveColumn лениво, поэтому
            // Advance ряда подхватывается без переустановки провайдера.
            LastFrontier.Entities.HelperAimBrain.ActiveColumnProvider =
                () => ActiveColumn != null ? ActiveColumn.transform : null;
            Action<RewardColumn> h = ActiveColumnChanged;
            if (h != null) h(ActiveColumn);
        }

        private void FillColumn(RewardColumn col)
        {
            RewardOffer offer = Queue.Next();
            int issuedIndex = Queue.IssuedCount - 1; // 0-based индекс только что выданного
            col.Setup(offer, Queue.HpFor(offer, issuedIndex));
        }

        // ------------------------------------------------------------------
        // Пул обломков: префаб колонны не может ссылаться на объект сцены,
        // поэтому ряд находит DebrisPool, инъектит его в колонны и один раз
        // за сессию превармит фрагментами префаба колонны (без Prewarm
        // DebrisPool.Take всегда возвращал null — финалов с осколками не
        // было вообще). Числа — предложение сборщика сцены (§4.3 его
        // отчёта): барабан ×6, капитель ×2, база ×2, ширды ×8; суммарно 18
        // при капе активных фрагментов 24 (DestructionPhysics).
        // ------------------------------------------------------------------
        private void ResolveDebrisPool()
        {
            if (_debrisPool == null) _debrisPool = FindObjectOfType<DebrisPool>();
            if (_debrisPool == null || _debrisPrewarmed || ColumnPrefab == null) return;

            var prefabs = new List<GameObject>();
            var counts = new List<int>();
            AddPrewarm(prefabs, counts, ColumnPrefab.DrumFragmentPrefab, 6);
            AddPrewarm(prefabs, counts, ColumnPrefab.CapitalFragmentPrefab, 2);
            AddPrewarm(prefabs, counts, ColumnPrefab.BaseFragmentPrefab, 2);
            AddPrewarm(prefabs, counts, ColumnPrefab.ShardFragmentPrefab, 8);
            if (prefabs.Count == 0) return;

            _debrisPool.Prewarm(prefabs.ToArray(), counts.ToArray());
            _debrisPrewarmed = true;
        }

        private static void AddPrewarm(List<GameObject> prefabs, List<int> counts, GameObject prefab, int count)
        {
            if (prefab == null || count <= 0) return;
            prefabs.Add(prefab);
            counts.Add(count);
        }

        // ------------------------------------------------------------------
        // Знаки наград: Bind знака-ребёнка колонны (содержимое + подписка на
        // стадии/финал) и менеджмент «текущести»: знаки видны у ВСЕХ колонн
        // (v3-ui-tech §3.1), SetCurrent(0 == slot) только подсвечивает нимб
        // активной. Переиспользованная колонна перебиндивается в конце
        // Advance — после подъёма, чтобы вспышка финала успела отыграть.
        // ------------------------------------------------------------------
        private void BindSign(RewardColumn col)
        {
            ColumnRewardSign sign = col.GetComponentInChildren<ColumnRewardSign>(true);
            if (sign == null) return;
            sign.Bind(col);
            _signs[col] = sign;
        }

        private void RefreshSignCurrent()
        {
            for (int i = 0; i < _columns.Count; i++)
            {
                ColumnRewardSign sign;
                if (_signs.TryGetValue(_columns[i], out sign) && sign != null)
                    sign.SetCurrent(i == 0);
            }
        }

        /// <summary>
        /// Резиновая лента (баланс колонн §3.7): скидка −20% HP применяется к
        /// колонне в момент, когда она СТАНОВИТСЯ активной (слот 0), — а не
        /// при заполнении дальнего слота в FillColumn, иначе помощь игроку
        /// «всплывала» бы только через 6 колонн (аудит v3 §3.1).
        /// </summary>
        private void ApplyRubberBandToActive()
        {
            RewardColumn col = ActiveColumn;
            if (col == null || Queue == null) return;
            if (Queue.TryConsumeRubberBand())
                col.ScaleHp(RewardQueue.RubberBandFactor);
        }

        private void RefreshTargetable()
        {
            for (int i = 0; i < _columns.Count; i++)
                _columns[i].SetTargetable(i == 0 && !_advancing);
        }

        private void HandleColumnLaunchStarted(RewardColumn col)
        {
            if (col != ActiveColumn) return;
            Action<RewardColumn> h = ColumnLaunchStarted;
            if (h != null) h(col);
        }

        private void HandleColumnDestroyed(RewardColumn col)
        {
            if (col != ActiveColumn || _advancing) return;
            // Резиновая лента балансировщика: время фокуса по этой колонне.
            if (Queue != null) Queue.NotifyColumnDestroyed(Time.time - _activeSince);
            Action<RewardColumn> h = ColumnDestroyed;
            if (h != null) h(col);
            StartCoroutine(AdvanceRoutine(col));
        }

        /// <summary>
        /// Продвижение ряда: все колонны tween-ом сдвигаются на один слот к герою
        /// (~0,45 с, ease-out — паттерн RaiseNewGate); разрушенная колонна уходит
        /// на дальний слот и поднимается из земли (~0,95 с) со следующим offer.
        /// </summary>
        private IEnumerator AdvanceRoutine(RewardColumn destroyed)
        {
            _advancing = true;
            RefreshTargetable(); // на время сдвига попадания не принимаются

            _columns.RemoveAt(0);
            _columns.Add(destroyed);

            int count = _columns.Count;
            Vector3[] from = new Vector3[count];
            Vector3[] to = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                from[i] = _columns[i].transform.position;
                to[i] = new Vector3(RowX, 0f, SlotZ(i));
            }
            // Разрушенная стартует с дальнего слота из-под земли (подъём — вторая фаза).
            destroyed.transform.position = new Vector3(RowX, -3.2f, SlotZ(count - 1));
            from[count - 1] = destroyed.transform.position;
            to[count - 1] = new Vector3(RowX, -3.2f, SlotZ(count - 1));
            FillColumn(destroyed);

            float t = 0f;
            const float shiftDur = 0.45f;
            while (t < shiftDur)
            {
                t += Time.deltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / shiftDur), 3f); // ease-out
                for (int i = 0; i < count; i++)
                    _columns[i].transform.position = Vector3.Lerp(from[i], to[i], k);
                yield return null;
            }

            // Подъём новой дальней колонны из земли (~0,95 с, паттерн RaiseNewGate).
            t = 0f;
            const float raiseDur = 0.95f;
            while (t < raiseDur)
            {
                t += Time.deltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / raiseDur), 3f);
                Vector3 p = destroyed.transform.position;
                p.y = Mathf.Lerp(-3.2f, 0f, k);
                destroyed.transform.position = p;
                yield return null;
            }
            Vector3 finalPos = destroyed.transform.position;
            finalPos.y = 0f;
            destroyed.transform.position = finalPos;

            // Знак поднявшейся колонны: новый Offer выставлен FillColumn в
            // начале корутины, но Bind — только сейчас: вспышка финала по
            // Destroyed (0,3 с) успела отыграть за время сдвига и подъёма.
            BindSign(destroyed);

            _advancing = false;
            _activeSince = Time.time;
            // Бывший слот 1 только что стал активной боевой колонной — именно
            // ей принадлежит скидка резиновой ленты, а не дальней колонне,
            // заполненной в начале этой корутины.
            ApplyRubberBandToActive();
            RefreshTargetable();
            RefreshSignCurrent();
            Action<RewardColumn> h = ActiveColumnChanged;
            if (h != null) h(ActiveColumn);
        }
    }
}
