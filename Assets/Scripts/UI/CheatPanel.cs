using LastFrontier.Weapons;
using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Панель выдачи 🎁 (ux-spec §7): нижний лист ≤78% экрана, затемнение фона alpha 0.35, игра на паузе.
    /// Сетка стволов 3 колонки (ячейка ≥96×84: силуэт 56 + подпись 12), текущий ствол — золотая рамка,
    /// собранные в цвете, несобранные серые, но выдача разрешена всем.
    /// Полоса усилений липкая снизу: +100 HP, +1/+2 помощника, +25% темп, +25% урон, сброс усилений.
    /// Тап по стволу: выдать → закрыть лист → снять паузу (цикл ≤3 с). Тап по усилению: применить, лист НЕ закрывать.
    /// </summary>
    public class CheatPanel : MonoBehaviour
    {
        public static ICheatGranter Granter { get; set; } // ставит геймплей
        public const int TotalWeapons = 21;               // TOTAL_WEAPONS из базы знаний §2

        [Header("Лист")]
        [SerializeField] private GameObject root;         // затемнение + лист
        [SerializeField] private Button closeButton;      // ✕ 48×48
        [SerializeField] private Button backdropButton;   // тап по затемнению закрывает
        [SerializeField] private WeaponIconSet weaponIconSet; // v3 §3.4: единый источник силуэтов; null = фолбэк на массив ниже
        [SerializeField] private Sprite[] weaponIcons;    // 21 силуэт, порядок — таблица баланса (A→B→C)
        [SerializeField] private string[] weaponNames;    // 21 название (подписи допустимы только здесь)

        [Header("Сетка стволов (ScrollRect + GridLayoutGroup 3 колонки — в префабе)")]
        [SerializeField] private RectTransform gridRoot;
        [SerializeField] private Button weaponCellPrefab;

        [Header("Полоса усилений (sticky, не прокручивается)")]
        [SerializeField] private Button boostHealth;      // ♥+100
        [SerializeField] private Button boostHelper1;     // +1 помощник
        [SerializeField] private Button boostHelper2;     // +2 помощника
        [SerializeField] private Button boostSpeed;       // +25% темп
        [SerializeField] private Button boostDamage;      // +25% урон
        [SerializeField] private Button boostReset;       // сброс усилений

        private Button[] _cells = new Button[0];
        private bool _open;

        private void Awake()
        {
            if (root != null) root.SetActive(false);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (backdropButton != null) backdropButton.onClick.AddListener(Close);
            BuildGrid();
            WireBoost(boostHealth, () => Granter?.GrantHealth100());
            WireBoost(boostHelper1, () => Granter?.GrantHelpers(1));
            WireBoost(boostHelper2, () => Granter?.GrantHelpers(2));
            WireBoost(boostSpeed, () => Granter?.GrantAttackSpeed25());
            WireBoost(boostDamage, () => Granter?.GrantDamage25());
            WireBoost(boostReset, () => Granter?.ResetBoosts());
        }

        private void BuildGrid()
        {
            if (gridRoot == null || weaponCellPrefab == null) return;
            _cells = new Button[TotalWeapons];
            for (int i = 0; i < TotalWeapons; i++)
            {
                int idx = i;
                var cell = Instantiate(weaponCellPrefab, gridRoot);
                cell.gameObject.SetActive(true);
                var icon = cell.transform.Find("Icon")?.GetComponent<Image>();
                if (icon != null)
                {
                    var s = ResolveIcon(idx);
                    if (s != null) icon.sprite = s;
                }
                var label = cell.transform.Find("Name")?.GetComponent<Text>();
                if (label != null && weaponNames != null && idx < weaponNames.Length) label.text = weaponNames[idx];
                cell.onClick.AddListener(() => OnWeaponCell(idx));
                _cells[i] = cell;
            }
        }

        /// <summary>Силуэт ячейки: приоритет — WeaponIconSet (WeaponId = индекс+1, порядок таблиц баланса), фолбэк — сериализованный массив сцены.</summary>
        private Sprite ResolveIcon(int idx)
        {
            if (weaponIconSet != null)
            {
                var s = weaponIconSet.Get((WeaponId)(idx + 1));
                if (s != null) return s;
            }
            return weaponIcons != null && idx < weaponIcons.Length ? weaponIcons[idx] : null;
        }

        private void WireBoost(Button b, System.Action action)
        {
            if (b == null) return;
            b.onClick.AddListener(() =>
            {
                action?.Invoke();
                FlashGreen(b); // усиление применено: вспышка 150 мс, лист остаётся открытым
            });
        }

        private void FlashGreen(Button b)
        {
            var img = b.image;
            if (img == null) return;
            img.color = UiTokens.HpOk;
            StartCoroutine(ResetColor(img, 0.15f));
        }

        private System.Collections.IEnumerator ResetColor(Image img, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (img != null) img.color = UiTokens.PanelSecondary;
        }

        private void OnWeaponCell(int idx)
        {
            if (Granter == null) return;
            if (idx == Granter.CurrentWeaponIndex) return; // текущий ствол — тап без эффекта
            Granter.GrantWeapon(idx);
            Close(); // выдача закрывает лист и снимает паузу — цикл «открыл → выбрал → играю» ≤3 с
        }

        public void Open()
        {
            if (_open) return;
            _open = true;
            if (root != null) root.SetActive(true);
            if (PauseManager.Instance != null) PauseManager.Instance.RequestPause(this);
            RefreshCells();
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            if (root != null) root.SetActive(false);
            if (PauseManager.Instance != null) PauseManager.Instance.ReleasePause(this);
        }

        private void RefreshCells()
        {
            if (Granter == null) return;
            for (int i = 0; i < _cells.Length; i++)
            {
                var cell = _cells[i];
                if (cell == null) continue;
                var outline = cell.GetComponent<Outline>();
                bool current = i == Granter.CurrentWeaponIndex;
                if (outline != null)
                {
                    outline.enabled = current; // текущий ствол — золотая рамка 2.5 px
                    outline.effectColor = UiTokens.Gold;
                    outline.effectDistance = new Vector2(2.5f, 2.5f);
                }
                var icon = cell.transform.Find("Icon")?.GetComponent<Image>();
                if (icon != null)
                    icon.color = Granter.IsWeaponCollected(i) ? Color.white : UiTokens.Unavailable;
            }
        }

        private void Update()
        {
            // Закрытие свайпом вниз по листу — упрощённо: клавиша Esc/Back на Android.
            if (_open && Input.GetKeyDown(KeyCode.Escape)) Close();
        }
    }
}
