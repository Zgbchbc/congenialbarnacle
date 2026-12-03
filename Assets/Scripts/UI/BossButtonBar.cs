using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Нижний блок (ux-spec §3): панель 128 px + safe-area. Слева широкая 🎁 72×112,
    /// справа сетка 4×2: 7 боссов по 56×56 в порядке сложности, последняя ячейка — ⏸ пауза.
    /// На экранах &lt;344 px сетка сжимается до 52×52 (минимум касания 44 не нарушается).
    /// Раскладка задаётся в префабе; этот класс — только состояния и поведение кнопок.
    /// </summary>
    public class BossButtonBar : MonoBehaviour
    {
        [Header("Данные и геймплей")]
        [SerializeField] private BossCatalog catalog;
        public static IBossSummoner Summoner { get; set; } // ставит геймплей при старте сцены

        [Header("Кнопки (порядок = порядок каталога)")]
        [SerializeField] private Button cheatButton;      // 🎁 72×112, акцент золота
        [SerializeField] private Button[] bossButtons;    // 7 шт., 56×56
        [SerializeField] private Image[] bossCooldownRings; // кольцевой прогресс перехода арены ~1,3 с
        [SerializeField] private Button pauseButton;      // ⏸ — последняя ячейка сетки

        [Header("Панели")]
        [SerializeField] private CheatPanel cheatPanel;
        [SerializeField] private BossPanel bossPanel;

        private void Awake()
        {
            if (cheatButton != null) cheatButton.onClick.AddListener(() =>
            {
                if (cheatPanel != null) cheatPanel.Open();
            });
            if (pauseButton != null) pauseButton.onClick.AddListener(() =>
            {
                if (PauseManager.Instance != null) PauseManager.Instance.ToggleOverlay();
            });
            if (bossButtons != null)
            {
                for (int i = 0; i < bossButtons.Length; i++)
                {
                    int idx = i;
                    bossButtons[i].onClick.AddListener(() => OnBossButton(idx));
                }
            }
            foreach (var ring in SafeRings())
            {
                ring.sprite = UiSprites.Ring;
                ring.type = Image.Type.Filled;
                ring.fillMethod = Image.FillMethod.Radial360;
                ring.fillOrigin = (int)Image.Origin360.Top;
                ring.fillAmount = 0f;
            }
        }

        private System.Collections.Generic.IEnumerable<Image> SafeRings()
        {
            if (bossCooldownRings == null) yield break;
            foreach (var r in bossCooldownRings) if (r != null) yield return r;
        }

        private void OnBossButton(int idx)
        {
            if (Summoner == null || catalog == null || idx >= catalog.Bosses.Length) return;
            var id = catalog.Bosses[idx].Id;
            if (Summoner.GetButtonState(id) == BossButtonState.Available)
                Summoner.SummonBoss(id);
        }

        private void Update()
        {
            // Состояния кнопок — опрос каждый кадр: дёшево (9 кнопок), зато без рассинхрона с геймплеем.
            if (Summoner == null || catalog == null || bossButtons == null) return;
            for (int i = 0; i < bossButtons.Length && i < catalog.Bosses.Length; i++)
            {
                var id = catalog.Bosses[i].Id;
                var state = Summoner.GetButtonState(id);
                var btn = bossButtons[i];
                btn.interactable = state == BossButtonState.Available;
                var img = btn.image;
                if (img != null)
                {
                    img.color = state == BossButtonState.Unavailable ? UiTokens.Unavailable
                              : UiTokens.PanelSecondary;
                }
                // Активный босс — золотая обводка 2 px (Outline на кнопке)
                var outline = btn.GetComponent<Outline>();
                if (outline != null)
                {
                    outline.enabled = state == BossButtonState.ActiveBoss;
                    outline.effectColor = UiTokens.Gold;
                    outline.effectDistance = new Vector2(2f, 2f);
                }
                // Кулдаун перехода арены — кольцевой прогресс на кнопке
                if (bossCooldownRings != null && i < bossCooldownRings.Length && bossCooldownRings[i] != null)
                    bossCooldownRings[i].fillAmount = state == BossButtonState.Cooldown
                        ? Summoner.ArenaTransitionProgress : 0f;
            }
        }
    }
}
