using LastFrontier.Gameplay;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Прицеливание одним пальцем (железное правило №3): игрок только ведёт
    /// палец, огонь автоматический — его ведёт Shooter. Никаких кнопок в бою.
    ///
    /// ЗОНЫ ПРИЦЕЛА = ВИДИМЫЕ ОБЪЕКТЫ: граница зоны колонны считается каждый
    /// кадр из экранного прямоугольника самой активной колонны (проекция
    /// Renderer.bounds в viewport). Если объект/камера не назначены — честный
    /// fallback на EdgeFraction.
    ///
    /// v3: таргет награды ОДИН — активная (ближняя) колонна ряда справа.
    /// Контроллер подписан на RewardColumnRow.ActiveColumnChanged и сам
    /// переставляет ColumnTarget на новую активную колонну. Зона наград НЕ
    /// отключается никогда: при EXHAUSTED 21/21 ряд продолжает выдавать
    /// людей/усиления (прежняя логика отключения зоны при 21/21 удалена).
    /// </summary>
    public sealed class AimController : MonoBehaviour
    {
        [Tooltip("Fallback: доля ширины экрана под колонну справа, если объект не назначен")]
        public float EdgeFraction = 0.2f;

        [Header("Видимые объекты зон (назначает сцена)")]
        [Tooltip("Активная колонна наград: её экранный прямоугольник = зона прицела «колонна». " +
                 "Переставляется автоматически по RewardColumnRow.ActiveColumnChanged")]
        public Transform ColumnTarget;
        [Tooltip("УСТАРЕЛО в v3: ворот больше нет. Поле оставлено только для компиляции " +
                 "чужих ссылок (HeroAgent/LaneHighlight/ColumnGateLink) до их правки интегратором; логикой не используется")]
        public Transform GatesTarget;
        [Tooltip("Камера проекции; пусто = Camera.main")]
        public Camera CameraOverride;

        [Header("Ряд колонн наград v3")]
        [Tooltip("Ряд наград: источник активной колонны. Пусто = FindObjectOfType в Awake")]
        public RewardColumnRow RewardRow;

        [Header("Коллекция забега")]
        [Tooltip("Оставлено для совместимости сценовой связки ColumnGateLink; " +
                 "на зоны прицела в v3 НЕ влияет — зона наград не отключается при EXHAUSTED")]
        public WeaponCollection Collection;

        public AimTarget Current { get; private set; } = AimTarget.ForLane(1);
        /// <summary>Палец на экране (бой идёт); без касания огонь не ведётся — как в HTML (игрок «только двигает палец и стреляет»).</summary>
        public bool IsTouching { get; private set; }

        /// <summary>Левая граница зоны колонны в долях ширины экрана (для отладки/подсветки).</summary>
        public float ColumnLeftEdge { get; private set; }
        /// <summary>Совместимость: в v3 колонна справа, поэтому правая кромка её зоны — край экрана.</summary>
        public float ColumnRightEdge { get { return 1f; } }
        /// <summary>Совместимость со старой отладкой зон: то же, что ColumnLeftEdge.</summary>
        public float GatesLeftEdge { get { return ColumnLeftEdge; } }

        private Renderer _columnRenderer;
        private bool _rendererCached;
        private bool _subscribed;

        private void Awake()
        {
            if (RewardRow == null) RewardRow = FindObjectOfType<RewardColumnRow>();
            if (RewardRow != null && RewardRow.ActiveColumn != null)
                SetColumnTarget(RewardRow.ActiveColumn.transform);
        }

        private void OnEnable()
        {
            if (RewardRow != null && !_subscribed)
            {
                RewardRow.ActiveColumnChanged += HandleActiveColumnChanged;
                _subscribed = true;
            }
        }

        private void OnDisable()
        {
            if (RewardRow != null && _subscribed)
            {
                RewardRow.ActiveColumnChanged -= HandleActiveColumnChanged;
                _subscribed = false;
            }
        }

        private void HandleActiveColumnChanged(LastFrontier.Destruction.RewardColumn col)
        {
            if (col != null) SetColumnTarget(col.transform);
        }

        private void SetColumnTarget(Transform target)
        {
            ColumnTarget = target;
            _columnRenderer = target != null ? target.GetComponentInChildren<Renderer>() : null;
            _rendererCached = true;
        }

        private void CacheRenderer()
        {
            _columnRenderer = ColumnTarget != null ? ColumnTarget.GetComponentInChildren<Renderer>() : null;
            _rendererCached = true;
        }

        /// <summary>Экранный прямоугольник объекта в viewport-координатах (x: 0..1).</summary>
        private static bool TryViewportRect(Camera cam, Transform target, Renderer renderer,
                                            out float minX, out float maxX)
        {
            minX = 0f; maxX = 0f;
            if (cam == null || target == null) return false;
            if (renderer != null)
            {
                Bounds b = renderer.bounds;
                Vector3 c = b.center, e = b.extents;
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3(
                        c.x + ((i & 1) == 0 ? -e.x : e.x),
                        c.y + ((i & 2) == 0 ? -e.y : e.y),
                        c.z + ((i & 4) == 0 ? -e.z : e.z));
                    Vector3 v = cam.WorldToViewportPoint(corner);
                    if (v.z < 0f) return false; // объект за камерой — зоне не верим
                    lo = Mathf.Min(lo, v.x);
                    hi = Mathf.Max(hi, v.x);
                }
                minX = lo; maxX = hi;
                return hi > lo;
            }
            Vector3 p = cam.WorldToViewportPoint(target.position);
            if (p.z < 0f) return false;
            minX = p.x - 0.04f;
            maxX = p.x + 0.04f;
            return true;
        }

        private void ComputeEdges()
        {
            ColumnLeftEdge = 1f - EdgeFraction;
            if (!_rendererCached) CacheRenderer();
            Camera cam = CameraOverride != null ? CameraOverride : Camera.main;
            float lo, hi;
            if (TryViewportRect(cam, ColumnTarget, _columnRenderer, out lo, out hi))
                ColumnLeftEdge = Mathf.Clamp(lo, 0.55f, 0.95f);
        }

        void Update()
        {
            IsTouching = false;
            float fractionX = -1f;

            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                if (t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled)
                {
                    fractionX = t.position.x / Mathf.Max(1f, Screen.width);
                    IsTouching = true;
                }
            }
            else if (Input.GetMouseButton(0)) // редактор/десктоп для отладки
            {
                fractionX = Input.mousePosition.x / Mathf.Max(1f, Screen.width);
                IsTouching = true;
            }

            if (!IsTouching) return;

            ComputeEdges();
            if (fractionX > ColumnLeftEdge)
            {
                Current = AimTarget.Column;
            }
            else
            {
                float laneSpan = fractionX / Mathf.Max(0.01f, ColumnLeftEdge);
                int lane = Mathf.Clamp(Mathf.FloorToInt(laneSpan * CombatConfig.LaneCount), 0, CombatConfig.LaneCount - 1);
                Current = AimTarget.ForLane(lane);
            }
        }
    }
}
