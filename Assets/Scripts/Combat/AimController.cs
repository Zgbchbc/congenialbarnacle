using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Прицеливание одним пальцем (железное правило №3): игрок только ведёт
    /// палец, огонь автоматический — его ведёт Shooter. Никаких кнопок в бою.
    ///
    /// ЗОНЫ ПРИЦЕЛА = ВИДИМЫЕ ОБЪЕКТЫ (интегратор, отчёт игрока §2.1 + ревью UI §2):
    /// раньше экран делился жёстко 20%/80% независимо от того, где колонна и
    /// ворота реально стоят в кадре, — палец по левому зомби у края уводил
    /// огонь в колонну. Теперь границы зон считаются каждый кадр из экранных
    /// прямоугольников самих объектов (ColumnTarget/GatesTarget: проекция
    /// Renderer.bounds в viewport). Середина между объектами делится на
    /// 3 линии пропорционально. Если объекты/камера не назначены — честный
    /// fallback на EdgeFraction (старая HTML-раскладка).
    ///
    /// EXHAUSTED 21/21: зона колонны отключена (колонны нет) — её полоса
    /// отдана линиям, прицел с левого края ведёт в линию 0.
    /// </summary>
    public sealed class AimController : MonoBehaviour
    {
        [Tooltip("Fallback: доля ширины экрана под колонну слева и ворота справа, если объекты не назначены")]
        public float EdgeFraction = 0.2f;

        [Header("Видимые объекты зон (назначает сцена)")]
        [Tooltip("Колонна-стенд: её экранный прямоугольник = зона прицела «колонна»")]
        public Transform ColumnTarget;
        [Tooltip("Ворота: их экранный прямоугольник = зона прицела «ворота»")]
        public Transform GatesTarget;
        [Tooltip("Камера проекции; пусто = Camera.main")]
        public Camera CameraOverride;

        [Header("Коллекция забега (EXHAUSTED отключает зону колонны)")]
        public WeaponCollection Collection;

        public AimTarget Current { get; private set; } = AimTarget.ForLane(1);
        /// <summary>Палец на экране (бой идёт); без касания огонь не ведётся — как в HTML (игрок «только двигает палец и стреляет»).</summary>
        public bool IsTouching { get; private set; }

        /// <summary>Текущие границы зон в долях ширины экрана (для отладки/подсветки).</summary>
        public float ColumnRightEdge { get; private set; }
        public float GatesLeftEdge { get; private set; }

        private Renderer _columnRenderer;
        private Renderer _gatesRenderer;
        private bool _renderersCached;

        private void CacheRenderers()
        {
            _columnRenderer = ColumnTarget != null ? ColumnTarget.GetComponentInChildren<Renderer>() : null;
            _gatesRenderer = GatesTarget != null ? GatesTarget.GetComponentInChildren<Renderer>() : null;
            _renderersCached = true;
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
            ColumnRightEdge = EdgeFraction;
            GatesLeftEdge = 1f - EdgeFraction;
            if (!_renderersCached) CacheRenderers();
            Camera cam = CameraOverride != null ? CameraOverride : Camera.main;
            float lo, hi;
            if (TryViewportRect(cam, ColumnTarget, _columnRenderer, out lo, out hi))
                ColumnRightEdge = Mathf.Clamp(hi, 0.05f, 0.45f);
            if (TryViewportRect(cam, GatesTarget, _gatesRenderer, out lo, out hi))
                GatesLeftEdge = Mathf.Clamp(lo, 0.55f, 0.95f);
            if (GatesLeftEdge <= ColumnRightEdge + 0.1f)
            {
                // Прямоугольники пересеклись/выродились — не ломаем управление.
                ColumnRightEdge = EdgeFraction;
                GatesLeftEdge = 1f - EdgeFraction;
            }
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
            bool columnGone = Collection != null && Collection.IsExhausted;
            float leftEdge = columnGone ? 0f : ColumnRightEdge;

            if (!columnGone && fractionX < ColumnRightEdge) Current = AimTarget.Column;
            else if (fractionX > GatesLeftEdge) Current = AimTarget.Gates;
            else
            {
                float laneSpan = (fractionX - leftEdge) / Mathf.Max(0.01f, GatesLeftEdge - leftEdge);
                int lane = Mathf.Clamp(Mathf.FloorToInt(laneSpan * CombatConfig.LaneCount), 0, CombatConfig.LaneCount - 1);
                Current = AimTarget.ForLane(lane);
            }
        }
    }
}
