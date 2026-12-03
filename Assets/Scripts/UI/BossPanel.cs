using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Панель боссов 👹: список всех боссов из BossCatalog (новые боссы попадают в панель автоматически),
    /// игра на паузе; выбор босса вызывает его обычным путём (summonBossById в HTML-версии) —
    /// с переходом арены и материализацией босса ~1,3 с. Стиль — как панель 🎁.
    /// Закрытие: крестик / тап по фону / Esc.
    /// </summary>
    public class BossPanel : MonoBehaviour
    {
        [SerializeField] private BossCatalog catalog;
        [SerializeField] private GameObject root;
        [SerializeField] private Button openButton;       // 👹 в нижнем блоке
        [SerializeField] private Button closeButton;      // ✕ 48×48
        [SerializeField] private Button backdropButton;
        [SerializeField] private RectTransform listRoot;  // вертикальный список
        [SerializeField] private Button rowPrefab;        // строка: иконка + имя + состояние

        private Button[] _rows = new Button[0];
        private bool _open;

        private void Awake()
        {
            if (root != null) root.SetActive(false);
            if (openButton != null) openButton.onClick.AddListener(Open);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (backdropButton != null) backdropButton.onClick.AddListener(Close);
            BuildList();
        }

        private void BuildList()
        {
            if (catalog == null || listRoot == null || rowPrefab == null) return;
            _rows = new Button[catalog.Bosses.Length];
            for (int i = 0; i < catalog.Bosses.Length; i++)
            {
                int idx = i;
                var entry = catalog.Bosses[i];
                var row = Instantiate(rowPrefab, listRoot);
                row.gameObject.SetActive(true);
                var icon = row.transform.Find("Icon")?.GetComponent<Image>();
                var glyph = row.transform.Find("IconGlyph")?.GetComponent<Text>();
                if (icon != null && entry.Icon != null) { icon.sprite = entry.Icon; icon.gameObject.SetActive(true); if (glyph != null) glyph.gameObject.SetActive(false); }
                else if (glyph != null) glyph.text = entry.IconGlyph;
                var label = row.transform.Find("Name")?.GetComponent<Text>();
                if (label != null) label.text = entry.DisplayName;
                row.onClick.AddListener(() => OnRow(idx));
                _rows[i] = row;
            }
        }

        private void OnRow(int idx)
        {
            var summoner = BossButtonBar.Summoner;
            if (summoner == null || catalog == null) return;
            var id = catalog.Bosses[idx].Id;
            if (summoner.GetButtonState(id) != BossButtonState.Available) return;
            Close();                    // сначала закрыть и снять паузу…
            summoner.SummonBoss(id);    // …потом обычный путь вызова с переходом арены
        }

        public void Open()
        {
            if (_open) return;
            _open = true;
            if (root != null) root.SetActive(true);
            if (PauseManager.Instance != null) PauseManager.Instance.RequestPause(this);
            RefreshStates();
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            if (root != null) root.SetActive(false);
            if (PauseManager.Instance != null) PauseManager.Instance.ReleasePause(this);
        }

        private void RefreshStates()
        {
            var summoner = BossButtonBar.Summoner;
            if (summoner == null || catalog == null) return;
            for (int i = 0; i < _rows.Length && i < catalog.Bosses.Length; i++)
            {
                var state = summoner.GetButtonState(catalog.Bosses[i].Id);
                _rows[i].interactable = state == BossButtonState.Available;
                var outline = _rows[i].GetComponent<Outline>();
                if (outline != null)
                {
                    outline.enabled = state == BossButtonState.ActiveBoss;
                    outline.effectColor = UiTokens.Gold;
                }
            }
        }

        private void Update()
        {
            if (_open && Input.GetKeyDown(KeyCode.Escape)) Close();
        }
    }
}
