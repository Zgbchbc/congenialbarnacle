using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LastFrontier.UI
{
    /// <summary>
    /// Пауза и автопауза (ux-spec §8.2). Единая точка: кнопка ⏸, панель 🎁, панель 👹 и системные
    /// сворачивания приложения — всё идёт через счётчик запросов паузы; игра замерзает (timeScale=0)
    /// пока хотя бы один запрос активен. Все таймеры (фазы БТС, перезарядки, телеграфы) обязаны
    /// идти от Time.deltaTime — при timeScale=0 они замирают вместе с игрой автоматически.
    /// </summary>
    public class PauseManager : MonoBehaviour
    {
        public static PauseManager Instance { get; private set; }

        [Header("Оверлей паузы (ux-spec §8.2)")]
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private Button resumeButton;   // ▶ Продолжить, ≥180×56
        [SerializeField] private Button restartButton;  // ↻ Заново
        [SerializeField] private Button menuButton;     // 🏠 В меню

        /// <summary>Реализацию ставит геймплей (сброс забега / выход в меню).</summary>
        public static IRunState RunState { get; set; }

        private readonly HashSet<object> _requests = new HashSet<object>();
        private bool _systemPaused; // сворачивание/потеря фокуса — снимается только возвратом фокуса

        public bool IsPaused => _requests.Count > 0 || _systemPaused;

        private void Awake()
        {
            Instance = this;
            if (overlayRoot != null) overlayRoot.SetActive(false);
            if (resumeButton != null) resumeButton.onClick.AddListener(HideOverlayAndResume);
            if (restartButton != null) restartButton.onClick.AddListener(() =>
            {
                ClearAll();
                RunState?.RestartRun();
            });
            if (menuButton != null) menuButton.onClick.AddListener(() =>
            {
                ClearAll();
                RunState?.QuitToMenu();
            });
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        // ---------- Запросы паузы от панелей и кнопки ----------
        public void RequestPause(object owner)
        {
            _requests.Add(owner);
            Apply();
        }

        public void ReleasePause(object owner)
        {
            _requests.Remove(owner);
            Apply();
        }

        /// <summary>Кнопка ⏸ в нижнем блоке: открывает оверлей (оверлей — отдельный запрос паузы).</summary>
        public void ToggleOverlay()
        {
            if (overlayRoot != null && overlayRoot.activeSelf) HideOverlayAndResume();
            else
            {
                RequestPause(this);
                if (overlayRoot != null) overlayRoot.SetActive(true);
            }
        }

        private void HideOverlayAndResume()
        {
            if (overlayRoot != null) overlayRoot.SetActive(false);
            ReleasePause(this);
        }

        private void ClearAll()
        {
            _requests.Clear();
            _systemPaused = false;
            if (overlayRoot != null) overlayRoot.SetActive(false);
            Apply();
        }

        private void Apply()
        {
            Time.timeScale = IsPaused ? 0f : 1f;
        }

        // ---------- Автопауза: сворачивание, звонок, потеря фокуса ----------
        private void OnApplicationPause(bool paused)
        {
            if (paused) { _systemPaused = true; Apply(); }
            else { _systemPaused = false; Apply(); }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) { _systemPaused = true; Apply(); }
            else { _systemPaused = false; Apply(); }
        }
    }
}
