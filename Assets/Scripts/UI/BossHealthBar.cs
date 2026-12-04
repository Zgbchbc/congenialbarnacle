using LastFrontier.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Полоса HP босса в HUD (v3-ui-tech §2): тонкая плашка по центру сразу под верхней
    /// плашкой HUD, существует только в бою с боссом. Состав 1:1 с референсами:
    /// череп 💀, красная полоса (UiTokens.Danger), белое число текущего HP по центру.
    /// Показ/скрытие — по фазам BtsChanged (BossActive → показать), числа — по
    /// BossHealthChanged. Ghost-хвост догоняет за 300 мс; при HP &lt;25% — пульсация 2 Гц;
    /// появление fade+scale 200 мс, смерть босса — вспышка + fade 300 мс.
    /// Все анимации на unscaledTime. Префаба нет: компонент сам строит Canvas-детей
    /// в Awake, если сериализованные ссылки не назначены в сцене.
    /// </summary>
    public class BossHealthBar : MonoBehaviour
    {
        [Header("Элементы (пусто = построить в Awake)")]
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image plate;
        [SerializeField] private Text skullIcon;
        [SerializeField] private Image barBack;
        [SerializeField] private Image ghostFill;
        [SerializeField] private Image fill;
        [SerializeField] private Text hpNumber;

        private float _frac = 1f, _ghostFrac = 1f;
        private float _visibility;          // 0 = скрыта, 1 = полностью видна
        private bool _wantVisible;
        private bool _dying;                // смерть босса: вспышка + fade 300 мс
        private float _dieT;
        private RectTransform _rect;

        private void Awake()
        {
            _rect = transform as RectTransform;
            BuildIfNeeded();
            _visibility = 0f;
            ApplyVisibility();
            gameObject.SetActive(true); // видимостью управляет CanvasGroup, объект жив для подписок
        }

        private void BuildIfNeeded()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            if (_rect != null && plate == null && skullIcon == null && fill == null)
            {
                // Полностью пустой объект — ставим плашку сами: ~230×30 по центру,
                // сразу под верхней плашкой HUD (56 px + зазор). Если сцена/префаб
                // уже разметили элементы — их геометрию не трогаем.
                _rect.anchorMin = new Vector2(0.5f, 1f);
                _rect.anchorMax = new Vector2(0.5f, 1f);
                _rect.pivot = new Vector2(0.5f, 1f);
                _rect.anchoredPosition = new Vector2(0f, -60f);
                _rect.sizeDelta = new Vector2(230f, 30f);
            }

            if (plate == null)
            {
                plate = MakeImage("Plate", transform, UiTokens.PanelMain, UiSprites.Rounded);
                Stretch(plate.rectTransform, 0f, 0f, 0f, 0f);
            }
            if (skullIcon == null)
            {
                skullIcon = MakeText("Skull", transform, "💀", 20);
                var rt = skullIcon.rectTransform;
                rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(17f, 0f);
                rt.sizeDelta = new Vector2(26f, 26f);
            }
            if (barBack == null)
            {
                barBack = MakeImage("BarBack", transform, UiTokens.TextDark, UiSprites.Rounded);
                var rt = barBack.rectTransform;
                rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(14f, 0f);
                rt.sizeDelta = new Vector2(-62f, 18f);
            }
            if (ghostFill == null)
            {
                ghostFill = MakeImage("Ghost", barBack.transform, Color.white, UiSprites.Rounded);
                SetupFill(ghostFill);
            }
            if (fill == null)
            {
                fill = MakeImage("Fill", barBack.transform, UiTokens.Danger, UiSprites.Rounded);
                SetupFill(fill);
            }
            if (hpNumber == null)
            {
                hpNumber = MakeText("HpNumber", barBack.transform, "", 16);
                hpNumber.color = Color.white;
                hpNumber.fontStyle = FontStyle.Bold;
                Stretch(hpNumber.rectTransform, 0f, 0f, 0f, 0f);
            }
        }

        private static Image MakeImage(string name, Transform parent, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Text MakeText(string name, Transform parent, string content, int size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = content;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = UiTokens.TextDark;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.raycastTarget = false;
            return t;
        }

        private static void Stretch(RectTransform rt, float l, float b, float r, float t)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }

        private static void SetupFill(Image img)
        {
            Stretch(img.rectTransform, 0f, 0f, 0f, 0f);
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.fillAmount = 1f;
        }

        private void OnEnable()
        {
            GameUiEvents.BtsChanged += OnBts;
            GameUiEvents.BossHealthChanged += OnBossHealth;
        }

        private void OnDisable()
        {
            GameUiEvents.BtsChanged -= OnBts;
            GameUiEvents.BossHealthChanged -= OnBossHealth;
        }

        private void OnBts(BtsPhase phase, float progress)
        {
            bool active = phase == BtsPhase.BossActive;
            if (active && !_wantVisible)
            {
                _frac = 1f; _ghostFrac = 1f; _dying = false;
            }
            if (!active && _wantVisible && _frac <= 0f)
                BeginDeathFade(); // фаза ушла, а HP уже 0 — это смерть, а не деспавн
            _wantVisible = active;
        }

        private void OnBossHealth(string bossId, float current, float max)
        {
            _frac = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (hpNumber != null)
                hpNumber.text = Mathf.CeilToInt(Mathf.Max(0f, current)).ToString();
            if (current <= 0f && _wantVisible) BeginDeathFade();
        }

        private void BeginDeathFade()
        {
            if (_dying) return;
            _dying = true;
            _dieT = 0f;
            _wantVisible = false;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_dying)
            {
                _dieT += dt;
                float k = Mathf.Clamp01(_dieT / 0.3f);
                _visibility = 1f - k;
                // Вспышка: полоса и число белеют на первой половине гашения.
                if (fill != null)
                    fill.color = Color.Lerp(Color.white, UiTokens.Danger, k * 2f);
                if (k >= 1f) { _dying = false; _visibility = 0f; }
                ApplyVisibility();
                return;
            }

            float target = _wantVisible ? 1f : 0f;
            if (!Mathf.Approximately(_visibility, target))
            {
                _visibility = Mathf.MoveTowards(_visibility, target, dt / 0.2f);
                ApplyVisibility();
            }
            if (_visibility <= 0f) return;

            _ghostFrac = Mathf.MoveTowards(_ghostFrac, _frac, dt / 0.3f);
            if (fill != null)
            {
                fill.fillAmount = _frac;
                Color c = UiTokens.Danger;
                if (_frac < 0.25f && _frac > 0f) // пульсация 2 Гц при критическом HP босса
                    c.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 4f));
                fill.color = c;
            }
            if (ghostFill != null)
            {
                ghostFill.fillAmount = _ghostFrac;
                ghostFill.color = new Color(1f, 1f, 1f, 0.65f);
            }
        }

        private void ApplyVisibility()
        {
            if (group != null) group.alpha = _visibility;
            if (_rect != null)
            {
                float s = 0.9f + 0.1f * _visibility; // fade+scale появления
                _rect.localScale = new Vector3(s, s, 1f);
            }
        }
    }
}
