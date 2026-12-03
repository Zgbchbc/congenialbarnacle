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

        private void Awake()
        {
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
        }

        private void OnDisable()
        {
            GameUiEvents.HealthChanged -= OnHealth;
            GameUiEvents.WeaponChanged -= OnWeapon;
            GameUiEvents.CollectionChanged -= OnCollection;
            GameUiEvents.BtsChanged -= OnBts;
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
