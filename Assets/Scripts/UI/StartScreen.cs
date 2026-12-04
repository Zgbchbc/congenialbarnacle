using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Стартовый экран (ux-spec §8.1): живая светлая сцена города без затемнения, название игры
    /// и одна кнопка «Играть» ≥200×64 в нижней трети — один тап до забега.
    /// HUD и нижний блок до старта скрыты (кроме 🎁, если геймплей сохраняет предстартовую выдачу pendingCheat).
    /// </summary>
    public class StartScreen : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Button playButton;    // «Играть», акцент #C9A44A
        [SerializeField] private GameObject hudRoot;   // верхняя полоса HUD
        [SerializeField] private GameObject bottomBar; // нижний блок кнопок

        /// <summary>Ставит геймплей: собственно старт забега.</summary>
        public static System.Action OnPlayRequested;

        private void Awake()
        {
            if (playButton == null) BuildFallbackButton();
            if (playButton != null)
            {
                var img = playButton.image;
                if (img != null) img.color = UiTokens.Gold;
                playButton.onClick.AddListener(Play);
            }
            Show(true);
        }

        // ---------- Фолбэк кнопки (паттерн HudController.BuildFallbackVisuals) ----------
        // Сценовое дерево в приоритете: путь работает только при пустом
        // playButton и ничего не дублирует. В построенной сцене Game кнопки
        // как объекта нет — строим её кодом: «Играть» 280×76 (норма ux-spec
        // ≥200×64) в нижней трети экрана, акцент Gold ставит Awake выше.

        private void BuildFallbackButton()
        {
            var parent = root != null ? root.transform : transform;

            var go = new GameObject("PlayButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.24f);
            rt.anchorMax = new Vector2(0.5f, 0.24f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(280f, 76f);
            rt.anchoredPosition = Vector2.zero;

            var button = go.GetComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            var label = labelGo.GetComponent<Text>();
            label.text = "Играть";
            label.font = FallbackFont();
            label.fontSize = 30;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = UiTokens.TextDark;

            playButton = button;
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

        private void Play()
        {
            Show(false);
            OnPlayRequested?.Invoke();
        }

        public void Show(bool show)
        {
            if (root != null) root.SetActive(show);
            if (hudRoot != null) hudRoot.SetActive(!show);
            if (bottomBar != null) bottomBar.SetActive(!show);
        }
    }
}
