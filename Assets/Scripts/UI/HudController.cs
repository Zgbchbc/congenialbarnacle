using LastFrontier.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Верхняя полоса HUD (ux-spec §2): одна светлая плашка 56 px во всю ширину safe-area.
    /// Слева направо: HP → оружие (WeaponWidget) → таймер БТС → коллекция. Только индикаторы, ни одной кнопки.
    /// </summary>
    public class HudController : MonoBehaviour
    {
        [Header("HP (ux-spec §2.1)")]
        [SerializeField] private Image hpFill;
        [SerializeField] private Image hpGhost;        // белый «призрачный» хвост: догоняет значение за 300 мс
        [SerializeField] private Image heartIcon;
        [SerializeField] private Text hpNumbers;       // опционально; скрывается на экранах <380 px
        [SerializeField] private Image critVignette;   // красная виньетка alpha 0.12 при HP <25%
        private float _hpFrac = 1f, _ghostFrac = 1f;

        [Header("Таймер фаз БТС (ux-spec §2.3)")]
        [SerializeField] private Image btsRing;        // кольцевая дуга прогресса фазы 44×44
        [SerializeField] private Text btsIcon;         // 🌊 волна / ⚠ предупреждение / 💀 босс
        [SerializeField] private Image btsFlash;       // золотой блик по кольцу при смене фазы 200 мс
        private BtsPhase _btsPhase;
        private float _btsFlashT = -1f;

        [Header("Коллекция x/21 (ux-spec §2.4)")]
        [SerializeField] private Image collectionPlate;
        [SerializeField] private Text collectionText;  // «7/21» — единственный обязательный счётчик забега
        [SerializeField] private Image collectionIcon; // сундук/колонна; при 21/21 — золотой ✔
        [SerializeField] private Outline collectionOutline;
        private int _lastCollected = -1;
        private float _collectFlashT = -1f;

        [Header("Оружие")]
        [SerializeField] private WeaponWidget weaponWidget;

        [Header("Отряд: микро-пипсы под полосой HP (v3-ui-tech §4)")]
        private const int MaxPips = 20;
        private Image[] _squadPips;            // строятся в Awake внутрь HP-блока, новых плашек нет
        private int _squadCount = -1, _squadMax = MaxPips;
        private int _pipFlashIndex = -1;
        private float _pipFlashT = -1f;
        private bool _pipFlashGain;            // true = +помощник (зелёная вспышка), false = −помощник (красный импульс)

        private void Awake()
        {
            if (hpFill == null) BuildFallbackVisuals();
            BuildSquadPips();
            if (btsRing != null)
            {
                btsRing.sprite = UiSprites.Ring;
                btsRing.type = Image.Type.Filled;
                btsRing.fillMethod = Image.FillMethod.Radial360;
                btsRing.fillOrigin = (int)Image.Origin360.Top;
            }
            if (critVignette != null) critVignette.color = new Color(UiTokens.Danger.r, UiTokens.Danger.g, UiTokens.Danger.b, 0f);
            // Цифры HP скрываем на узких экранах (ux-spec §2.1)
            if (hpNumbers != null && Screen.width < 380) hpNumbers.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            GameUiEvents.HealthChanged += OnHealth;
            GameUiEvents.WeaponChanged += OnWeapon;
            GameUiEvents.CollectionChanged += OnCollection;
            GameUiEvents.BtsChanged += OnBts;
            GameUiEvents.SquadChanged += OnSquad;
        }

        private void OnDisable()
        {
            GameUiEvents.HealthChanged -= OnHealth;
            GameUiEvents.WeaponChanged -= OnWeapon;
            GameUiEvents.CollectionChanged -= OnCollection;
            GameUiEvents.BtsChanged -= OnBts;
            GameUiEvents.SquadChanged -= OnSquad;
        }

        // ---------- Фолбэк визуального дерева (остаток UI-волны) ----------
        // Сценовые поля HUD пусты (отчёт сборщика сцены §4.7): пипсы отряда и
        // счётчик коллекции мертвы без hpFill/collectionText. Если сцена не
        // задала свои визуалы — строим минимальную верхнюю плашку кодом:
        // HP (fill+ghost+сердце+цифры), кольцо БТС, плашку коллекции и
        // виньетку крита. Сценовое дерево всегда в приоритете: путь работает
        // только при hpFill == null и ничего не дублирует.
        private void BuildFallbackVisuals()
        {
            Font font = FallbackFont();

            critVignette = MakeImage("CritVignette", transform,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            critVignette.color = new Color(UiTokens.Danger.r, UiTokens.Danger.g, UiTokens.Danger.b, 0f);

            var plate = MakeImage("HudPlate", transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, 56f));
            plate.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            plate.color = UiTokens.PanelMain;

            heartIcon = MakeImage("HeartIcon", plate.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(22f, 22f));
            heartIcon.sprite = UiSprites.Disc;

            hpGhost = MakeBar("HpGhost", plate.transform);
            hpGhost.color = new Color(1f, 1f, 1f, 0.65f);
            hpFill = MakeBar("HpFill", plate.transform);
            hpFill.type = Image.Type.Filled;
            hpFill.fillMethod = Image.FillMethod.Horizontal;
            hpFill.fillOrigin = (int)Image.OriginHorizontal.Left;

            if (font != null)
            {
                hpNumbers = MakeText("HpNumbers", plate.transform, font,
                    new Vector2(0.44f, 0f), new Vector2(0.56f, 1f), TextAnchor.MiddleLeft, 16);
                btsIcon = MakeText("BtsIcon", plate.transform, font,
                    new Vector2(0.60f, 0.5f), new Vector2(0.60f, 0.5f), TextAnchor.MiddleCenter, 18);
                btsIcon.GetComponent<RectTransform>().sizeDelta = new Vector2(44f, 44f);
            }

            btsRing = MakeImage("BtsRing", plate.transform,
                new Vector2(0.60f, 0.5f), new Vector2(0.60f, 0.5f), Vector2.zero, new Vector2(44f, 44f));
            // Спрайт/тип кольца выставит Awake ниже (общий путь).

            collectionPlate = MakeImage("CollectionPlate", plate.transform,
                new Vector2(0.76f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero);
            collectionPlate.color = UiTokens.PanelMain;
            collectionIcon = MakeImage("CollectionIcon", collectionPlate.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(16f, 16f));
            collectionIcon.sprite = UiSprites.Disc;
            collectionIcon.color = UiTokens.TextSecondary;
            if (font != null)
            {
                collectionText = MakeText("CollectionText", collectionPlate.transform, font,
                    Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, 16);
                collectionText.text = "0/" + WeaponCollectionTotal;
            }
        }

        private const int WeaponCollectionTotal = 21; // канон коллекции (WeaponCollection.TotalWeapons)

        private Image MakeBar(string name, Transform parent)
        {
            var img = MakeImage(name, parent,
                new Vector2(0f, 0.5f), new Vector2(0.42f, 0.5f), Vector2.zero, Vector2.zero);
            var rt = img.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 0.5f);
            rt.offsetMin = new Vector2(38f, -7f);
            rt.offsetMax = new Vector2(-4f, 7f);
            return img;
        }

        private Image MakeImage(string name, Transform parent,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            return img;
        }

        private Text MakeText(string name, Transform parent, Font font,
            Vector2 anchorMin, Vector2 anchorMax, TextAnchor align, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = fontSize;
            t.alignment = align;
            t.color = UiTokens.TextSecondary;
            t.raycastTarget = false;
            return t;
        }

        private static Font FallbackFont()
        {
            try
            {
                var f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (f != null) return f;
            }
            catch { /* старше 2022.2 имя другое — пробуем ниже */ }
            try { return Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            catch { return null; }
        }

        // ---------- Отряд: пипсы под полосой HP (v3 §4) ----------
        private void BuildSquadPips()
        {
            if (hpFill == null) return; // нет HP-блока — пипсам негде жить, HUD не ломаем
            _squadPips = new Image[MaxPips];
            for (int i = 0; i < MaxPips; i++)
            {
                var go = new GameObject("SquadPip" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(hpFill.transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(0f, 0f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(4f, 4f);              // пипс 4 px, шаг 5 px → 20 пипсов = 100 px
                rt.anchoredPosition = new Vector2(2f + i * 5f, -5f);
                var img = go.GetComponent<Image>();
                img.sprite = UiSprites.Disc;
                img.color = UiTokens.Outline;
                img.raycastTarget = false;
                _squadPips[i] = img;
            }
        }

        private void OnSquad(int count, int max)
        {
            int clamped = Mathf.Clamp(count, 0, MaxPips);
            if (_squadCount >= 0 && clamped != _squadCount)
            {
                _pipFlashGain = clamped > _squadCount;
                _pipFlashIndex = _pipFlashGain ? clamped - 1 : clamped; // новый пипс / только что опустевший
                _pipFlashT = 0f;
            }
            _squadCount = clamped;
            _squadMax = Mathf.Max(1, max);
            RefreshPips();
        }

        private void RefreshPips()
        {
            if (_squadPips == null) return;
            bool full = _squadCount >= MaxPips;
            for (int i = 0; i < MaxPips; i++)
            {
                if (_squadPips[i] == null) continue;
                _squadPips[i].color = i < _squadCount
                    ? (full ? UiTokens.Gold : UiTokens.TextSecondary) // 20/20 — золотые
                    : UiTokens.Outline;
            }
        }

        // ---------- HP ----------
        private void OnHealth(float current, float max)
        {
            _hpFrac = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (hpNumbers != null && hpNumbers.gameObject.activeSelf)
                hpNumbers.text = Mathf.CeilToInt(current).ToString();
        }

        // ---------- Оружие ----------
        private void OnWeapon(WeaponViewState s)
        {
            if (weaponWidget != null) weaponWidget.OnWeaponSwapped(s);
        }

        /// <summary>Геймплей зовёт каждый кадр: кольцо перезарядки/сегменты/тепло — непрерывные состояния.</summary>
        public void TickWeapon(WeaponViewState s)
        {
            if (weaponWidget != null) weaponWidget.SetState(s);
        }

        // ---------- БТС ----------
        private void OnBts(BtsPhase phase, float progress)
        {
            if (phase != _btsPhase)
            {
                _btsPhase = phase;
                _btsFlashT = 0f; // смена фазы — золотой блик по кольцу
                if (btsIcon != null)
                    btsIcon.text = phase == BtsPhase.BossActive ? "💀" : phase == BtsPhase.BossWarning ? "⚠" : "🌊";
            }
            if (btsRing != null)
            {
                btsRing.fillAmount = Mathf.Clamp01(progress);
                Color c = phase == BtsPhase.BossActive ? UiTokens.Danger
                        : phase == BtsPhase.BossWarning ? UiTokens.ReloadAmber
                        : UiTokens.TextSecondary;
                if (phase == BtsPhase.BossWarning) // пульсация 2 Гц в последние 5 с
                    c.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 4f));
                btsRing.color = c;
            }
        }

        // ---------- Коллекция ----------
        private void OnCollection(int collected, int total)
        {
            if (collectionText != null) collectionText.text = collected + "/" + total;
            if (_lastCollected >= 0 && collected > _lastCollected)
            {
                _collectFlashT = 0f; // новый ствол: зелёная вспышка 300 мс + «подпрыгивание»
                if (collectionPlate != null) collectionPlate.transform.localScale = Vector3.one * 1.15f;
            }
            _lastCollected = collected;

            if (collectionOutline != null)
            {
                if (collected >= total) // 21/21 EXHAUSTED: золотая обводка, иконка ✔
                {
                    collectionOutline.enabled = true;
                    collectionOutline.effectColor = UiTokens.Gold;
                    if (collectionIcon != null) collectionIcon.color = UiTokens.Gold;
                }
                else if (collected == total - 1) // 20/21 pity: янтарная обводка — «остался один ствол»
                {
                    collectionOutline.enabled = true;
                    collectionOutline.effectColor = UiTokens.ReloadAmber;
                }
                else collectionOutline.enabled = false;
            }
        }

        private void Update()
        {
            // HP: основная полоса мгновенно, ghost догоняет за ~300 мс (ux-spec §2.1)
            if (hpFill != null)
            {
                hpFill.fillAmount = _hpFrac;
                hpFill.color = UiTokens.HpColor(_hpFrac);
            }
            if (heartIcon != null) heartIcon.color = UiTokens.HpColor(_hpFrac);
            _ghostFrac = Mathf.MoveTowards(_ghostFrac, _hpFrac, Time.unscaledDeltaTime / 0.3f);
            if (hpGhost != null)
            {
                hpGhost.fillAmount = _ghostFrac;
                hpGhost.color = new Color(1f, 1f, 1f, 0.65f);
            }
            // Критичное HP: пульсация полосы 2 Гц + виньетка alpha 0.12
            bool crit = _hpFrac < 0.25f && _hpFrac > 0f;
            if (hpFill != null && crit)
            {
                Color c = hpFill.color;
                c.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 4f));
                hpFill.color = c;
            }
            if (critVignette != null)
                critVignette.color = new Color(UiTokens.Danger.r, UiTokens.Danger.g, UiTokens.Danger.b, crit ? 0.12f : 0f);

            if (_btsFlashT >= 0f && btsFlash != null)
            {
                _btsFlashT += Time.unscaledDeltaTime;
                float k = _btsFlashT / 0.2f;
                btsFlash.color = new Color(UiTokens.Gold.r, UiTokens.Gold.g, UiTokens.Gold.b, 1f - k);
                if (k >= 1f) _btsFlashT = -1f;
            }
            if (_pipFlashT >= 0f && _squadPips != null)
            {
                _pipFlashT += Time.unscaledDeltaTime;
                float k = _pipFlashT / 0.3f; // транзиент пипса 300 мс (v3 §4)
                if (_pipFlashIndex >= 0 && _pipFlashIndex < MaxPips && _squadPips[_pipFlashIndex] != null)
                {
                    Color flash = _pipFlashGain ? UiTokens.HpOk : UiTokens.Danger;
                    Color baseCol = _pipFlashIndex < _squadCount
                        ? (_squadCount >= MaxPips ? UiTokens.Gold : UiTokens.TextSecondary)
                        : UiTokens.Outline;
                    _squadPips[_pipFlashIndex].color = Color.Lerp(flash, baseCol, Mathf.Clamp01(k));
                }
                if (k >= 1f) { _pipFlashT = -1f; _pipFlashIndex = -1; RefreshPips(); }
            }
            if (_collectFlashT >= 0f && collectionPlate != null)
            {
                _collectFlashT += Time.unscaledDeltaTime;
                float k = _collectFlashT / 0.3f;
                collectionPlate.color = Color.Lerp(UiTokens.HpOk, UiTokens.PanelMain, Mathf.Clamp01(k));
                collectionPlate.transform.localScale = Vector3.one * Mathf.Lerp(1.15f, 1f, Mathf.Clamp01(k));
                if (k >= 1f) { _collectFlashT = -1f; collectionPlate.color = UiTokens.PanelMain; }
            }
        }
    }
}
