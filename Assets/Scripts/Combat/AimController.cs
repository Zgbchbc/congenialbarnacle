using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Прицеливание одним пальцем (железное правило №3): игрок только ведёт
    /// палец, огонь автоматический — его ведёт Shooter. Никаких кнопок в бою.
    ///
    /// Раскладка как в HTML-версии: крайняя левая зона экрана — колонна,
    /// крайняя правая — ворота, между ними три линии. ASSUMPTION: пороги
    /// 0.2/0.8 ширины экрана повторяют HTML-раскладку «far-left = column,
    /// far-right = gates»; точные пороги сверит UX-модуль.
    /// </summary>
    public sealed class AimController : MonoBehaviour
    {
        [Tooltip("Доля ширины экрана под колонну слева и ворота справа")]
        public float EdgeFraction = 0.2f;

        public AimTarget Current { get; private set; } = AimTarget.ForLane(1);
        /// <summary>Палец на экране (бой идёт); без касания огонь не ведётся — как в HTML (игрок «только двигает палец и стреляет»).</summary>
        public bool IsTouching { get; private set; }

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

            if (fractionX < EdgeFraction) Current = AimTarget.Column;
            else if (fractionX > 1f - EdgeFraction) Current = AimTarget.Gates;
            else
            {
                float laneSpan = (fractionX - EdgeFraction) / (1f - 2f * EdgeFraction);
                int lane = Mathf.Clamp(Mathf.FloorToInt(laneSpan * CombatConfig.LaneCount), 0, CombatConfig.LaneCount - 1);
                Current = AimTarget.ForLane(lane);
            }
        }
    }
}
