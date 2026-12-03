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
            if (playButton != null)
            {
                var img = playButton.image;
                if (img != null) img.color = UiTokens.Gold;
                playButton.onClick.AddListener(Play);
            }
            Show(true);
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
