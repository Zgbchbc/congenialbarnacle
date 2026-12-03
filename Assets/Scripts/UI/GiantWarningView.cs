using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Трёхфазный UI-сигнал Гиганта (ux-spec §6). Зона броска живёт в мире (геймплей);
    /// здесь — только HUD: красная виньетка-импульс и иконка при появлении, кольцо обратного
    /// отсчёта телеграфа 1,2 с, смена иконки после броска. Зона в мире фиксируется в момент
    /// release — UI её к герою НЕ приклеивает.
    /// </summary>
    public class GiantWarningView : MonoBehaviour
    {
        [Header("Фаза 1: появление")]
        [SerializeField] private Image topVignette;     // красная виньетка по верхней кромке, импульс 600 мс
        [SerializeField] private GameObject iconPlate;  // плашка 44×44 рядом с таймером БТС, обводка #C0392B
        [SerializeField] private Text iconGlyph;        // 🏋 силуэт с машиной / без машины после броска
        [SerializeField] private Outline iconOutline;

        [Header("Фаза 3: телеграф")]
        [SerializeField] private Image telegraphRing;   // кольцо обратного отсчёта 1,2 с вокруг иконки

        [Header("Фаза 2: Гигант вне кадра сбоку")]
        [SerializeField] private Image edgeArrowLeft;
        [SerializeField] private Image edgeArrowRight;

        private GiantPhase _phase = GiantPhase.None;
        private float _vignetteT = -1f;
        private float _iconT = -1f; // иконка фазы 1 гаснет через 2 с / когда Гигант полностью в кадре

        private void Awake()
        {
            if (telegraphRing != null)
            {
                telegraphRing.sprite = UiSprites.Ring;
                telegraphRing.type = Image.Type.Filled;
                telegraphRing.fillMethod = Image.FillMethod.Radial360;
                telegraphRing.fillOrigin = (int)Image.Origin360.Top;
                telegraphRing.color = UiTokens.Danger;
                telegraphRing.fillAmount = 0f;
            }
            if (iconPlate != null) iconPlate.SetActive(false);
            SetArrows(false, false);
        }

        private void OnEnable()
        {
            GameUiEvents.GiantPhaseChanged += OnPhase;
            GameUiEvents.GiantTelegraphTick += OnTelegraphTick;
        }

        private void OnDisable()
        {
            GameUiEvents.GiantPhaseChanged -= OnPhase;
            GameUiEvents.GiantTelegraphTick -= OnTelegraphTick;
        }

        private void OnPhase(GiantPhase phase)
        {
            _phase = phase;
            switch (phase)
            {
                case GiantPhase.Appeared:
                    _vignetteT = 0f;                       // импульс виньетки 600 мс
                    ShowIcon(withCar: true);
                    _iconT = 0f;                           // иконка на 2 с
                    break;
                case GiantPhase.Carrying:
                    break;                                 // постоянного сигнала нет — HUD не засоряем
                case GiantPhase.Telegraph:
                    ShowIcon(withCar: true);               // иконка возвращается на время телеграфа
                    _iconT = -1f;
                    break;
                case GiantPhase.Thrown:
                    ShowIcon(withCar: false);              // силуэт без машины, обводка серая
                    if (iconOutline != null) iconOutline.effectColor = UiTokens.TextSecondary;
                    if (telegraphRing != null) telegraphRing.fillAmount = 0f;
                    _iconT = 0f;
                    break;
                case GiantPhase.None:
                    if (iconPlate != null) iconPlate.SetActive(false);
                    SetArrows(false, false);
                    break;
            }
        }

        private void ShowIcon(bool withCar)
        {
            if (iconPlate != null) iconPlate.SetActive(true);
            if (iconGlyph != null) iconGlyph.text = withCar ? "🏋" : "🚶";
            if (iconOutline != null)
            {
                iconOutline.enabled = true;
                iconOutline.effectColor = UiTokens.Danger;
            }
        }

        private void OnTelegraphTick(float remain01)
        {
            // Кольцо доходит до нуля ровно в момент release; дальше UI молчит.
            if (telegraphRing != null) telegraphRing.fillAmount = Mathf.Clamp01(remain01);
        }

        /// <summary>Стрелки у края экрана, пока Гигант с машиной вне кадра сбоку (фаза 2). Зовёт геймплей.</summary>
        public void SetOffscreenDirection(int dir) // -1 слева, +1 справа, 0 в кадре
        {
            bool carrying = _phase == GiantPhase.Carrying || _phase == GiantPhase.Appeared;
            SetArrows(carrying && dir < 0, carrying && dir > 0);
        }

        private void SetArrows(bool left, bool right)
        {
            if (edgeArrowLeft != null) { edgeArrowLeft.gameObject.SetActive(left); edgeArrowLeft.color = UiTokens.Danger; }
            if (edgeArrowRight != null) { edgeArrowRight.gameObject.SetActive(right); edgeArrowRight.color = UiTokens.Danger; }
        }

        private void Update()
        {
            if (_vignetteT >= 0f && topVignette != null)
            {
                _vignetteT += Time.unscaledDeltaTime;
                float k = _vignetteT / 0.6f;
                float a = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * 0.18f; // 0 → 0.18 → 0
                topVignette.color = new Color(UiTokens.Danger.r, UiTokens.Danger.g, UiTokens.Danger.b, a);
                if (k >= 1f) _vignetteT = -1f;
            }
            if (_iconT >= 0f)
            {
                _iconT += Time.unscaledDeltaTime;
                if (_iconT >= 2f && _phase != GiantPhase.Telegraph)
                {
                    _iconT = -1f;
                    if (iconPlate != null) iconPlate.SetActive(false);
                }
            }
        }
    }
}
