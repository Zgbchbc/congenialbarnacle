using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Единый «прибор оружия» в HUD (ux-spec §2.2, §4, §5): ячейка 52×52 с силуэтом ствола,
    /// кольцо перезарядки вокруг неё, сегменты магазина под ней, шкала перегрева «Иглы» вместо сегментов.
    /// Геймплей кормит виджет через SetState каждый кадр (или по изменениям) — виджет только рисует.
    /// </summary>
    public class WeaponWidget : MonoBehaviour
    {
        [Header("Ячейка оружия 52×52")]
        [SerializeField] private Image cellBackground;
        [SerializeField] private Image weaponIcon;
        [SerializeField] private Image swapFlash;      // золотая вспышка смены ствола 200 мс

        [Header("Кольцо перезарядки (ux-spec §4.1)")]
        [SerializeField] private Image reloadRing;     // Image: Filled, Radial360, по часовой стрелке
        [SerializeField] private Image reloadDoneFlash; // зелёная вспышка конца перезарядки 120 мс

        [Header("Сегменты магазина (ux-spec §4.2)")]
        [SerializeField] private RectTransform segmentsRoot;
        [SerializeField] private Image segmentPrefab;
        private const int MaxVisibleSegments = 12;

        [Header("Шкала перегрева «Иглы» (ux-spec §5)")]
        [SerializeField] private GameObject heatRoot;
        [SerializeField] private Image heatFill;
        [SerializeField] private Image overheatIcon;   // ❄/пар поверх ячейки на 200 мс в момент перегрева

        private Image[] _segments = new Image[0];
        private int _builtForMagSize = -1;
        private float _flashT = -1f;
        private float _doneFlashT = -1f;
        private float _overheatIconT = -1f;
        private bool _wasOverheated;

        private void Awake()
        {
            if (reloadRing != null)
            {
                reloadRing.sprite = UiSprites.Ring;
                reloadRing.type = Image.Type.Filled;
                reloadRing.fillMethod = Image.FillMethod.Radial360;
                reloadRing.fillClockwise = true;
                reloadRing.fillOrigin = (int)Image.Origin360.Top;
                reloadRing.color = UiTokens.ReloadAmber;
                reloadRing.fillAmount = 0f;
            }
            if (swapFlash != null) swapFlash.color = new Color(UiTokens.Gold.r, UiTokens.Gold.g, UiTokens.Gold.b, 0f);
            if (reloadDoneFlash != null) reloadDoneFlash.color = new Color(UiTokens.HpOk.r, UiTokens.HpOk.g, UiTokens.HpOk.b, 0f);
            if (overheatIcon != null) overheatIcon.gameObject.SetActive(false);
            if (heatRoot != null) heatRoot.SetActive(false);
        }

        /// <summary>Полная смена ствола: золотая вспышка 200 мс + иконка scale 0.8→1.0 (ux-spec §2.2).</summary>
        public void OnWeaponSwapped(WeaponViewState s)
        {
            _flashT = 0f;
            if (weaponIcon != null)
            {
                weaponIcon.sprite = s.Icon;
                weaponIcon.transform.localScale = Vector3.one * 0.8f;
            }
            _builtForMagSize = -1; // сегменты перестроить под новый магазин
            SetState(s);
        }

        public void SetState(WeaponViewState s)
        {
            // --- Кольцо перезарядки: заполняется ровно за время перезарядки ствола ---
            if (reloadRing != null)
            {
                reloadRing.fillAmount = s.IsReloading ? Mathf.Clamp01(s.ReloadProgress) : 0f;
                if (!s.IsReloading && _doneFlashT < 0f && reloadRing.fillAmount == 0f && _wasReloading)
                {
                    _doneFlashT = 0f; // конец перезарядки — зелёная вспышка 120 мс
                }
            }
            _wasReloading = s.IsReloading;

            // --- Тепло против сегментов: взаимоисключающие режимы (ux-spec §5) ---
            bool heat = s.IsHeatMode;
            if (heatRoot != null) heatRoot.SetActive(heat);
            if (segmentsRoot != null) segmentsRoot.gameObject.SetActive(!heat);

            if (heat)
            {
                if (heatFill != null)
                {
                    heatFill.fillAmount = Mathf.Clamp01(s.Heat);
                    Color c = UiTokens.HeatColor(s.Heat);
                    // Пульсация 2 Гц выше 80% — предупреждение «скоро перегрев»
                    if (s.Heat > 0.8f && !s.Overheated)
                        c.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * 2f));
                    heatFill.color = c;
                }
                if (s.Overheated && !_wasOverheated && overheatIcon != null)
                {
                    overheatIcon.gameObject.SetActive(true);
                    _overheatIconT = 0f;
                }
            }
            else
            {
                UpdateSegments(s.AmmoInMag, s.MagSize);
            }
            _wasOverheated = s.Overheated;
        }

        private bool _wasReloading;

        /// <summary>Сегменты: не более 12 видимых; магазин >12 группируется (1 сегмент = ceil(маг/12)). Пустеют справа налево.</summary>
        private void UpdateSegments(int ammo, int magSize)
        {
            if (segmentsRoot == null || segmentPrefab == null || magSize <= 0) return;
            int visible = Mathf.Min(magSize, MaxVisibleSegments);
            if (_builtForMagSize != magSize)
            {
                foreach (var seg in _segments) if (seg != null) Destroy(seg.gameObject);
                _segments = new Image[visible];
                for (int i = 0; i < visible; i++)
                {
                    _segments[i] = Instantiate(segmentPrefab, segmentsRoot);
                    _segments[i].gameObject.SetActive(true);
                }
                _builtForMagSize = magSize;
            }
            int perSegment = Mathf.CeilToInt((float)magSize / visible);
            for (int i = 0; i < _segments.Length; i++)
            {
                int segAmmo = Mathf.Clamp(ammo - i * perSegment, 0, perSegment);
                var img = _segments[i];
                // Полный сегмент — заливка #5A646E; пустой — только контур (alpha ниже, цвет вторичный)
                img.color = segAmmo > 0 ? UiTokens.TextSecondary : new Color(UiTokens.TextSecondary.r, UiTokens.TextSecondary.g, UiTokens.TextSecondary.b, 0.25f);
                img.fillAmount = perSegment > 1 ? (float)segAmmo / perSegment : (segAmmo > 0 ? 1f : 0f);
            }
        }

        private void Update()
        {
            float dt = Time.unscaledTime; // UI-анимации не зависят от паузы (ux-spec §8)
            if (_flashT >= 0f)
            {
                _flashT += Time.unscaledDeltaTime;
                float k = _flashT / 0.2f;
                if (swapFlash != null) swapFlash.color = new Color(UiTokens.Gold.r, UiTokens.Gold.g, UiTokens.Gold.b, 1f - k);
                if (weaponIcon != null) weaponIcon.transform.localScale = Vector3.one * Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(k));
                if (k >= 1f) _flashT = -1f;
            }
            if (_doneFlashT >= 0f)
            {
                _doneFlashT += Time.unscaledDeltaTime;
                float k = _doneFlashT / 0.12f;
                if (reloadDoneFlash != null) reloadDoneFlash.color = new Color(UiTokens.HpOk.r, UiTokens.HpOk.g, UiTokens.HpOk.b, 1f - k);
                if (k >= 1f) _doneFlashT = -1f;
            }
            if (_overheatIconT >= 0f)
            {
                _overheatIconT += Time.unscaledDeltaTime;
                if (_overheatIconT >= 0.2f && overheatIcon != null)
                {
                    overheatIcon.gameObject.SetActive(false);
                    _overheatIconT = -1f;
                }
            }
            _ = dt;
        }
    }
}
