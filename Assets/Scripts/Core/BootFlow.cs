using UnityEngine;
using UnityEngine.SceneManagement;
using LastFrontier.UI;

namespace LastFrontier.Core
{
    /// <summary>
    /// Загрузочный флоу — ЕДИНСТВЕННЫЙ путь запуска игры (до этого класса
    /// перехода Boot → Game в рантайме не существовало: ни одного LoadScene
    /// в проекте не было, а GameManager.StartRun никто не вызывал).
    ///
    /// Устройство флоу:
    /// 1. Сцена Boot — чистая инициализация ядра: GameManager.Awake собирает
    ///    конфиг/пулы/сейв и ставит State = MainMenu (DontDestroyOnLoad).
    /// 2. BootFlow.Start проверяет готовность ядра и грузит сцену Game
    ///    (Single: камера Boot умирает, у Game своя; GameManager переживает).
    /// 3. В сцене Game живёт стартовый экран (UI.StartScreen, ux-spec §8.1):
    ///    живой город без затемнения и одна кнопка «Играть». Кто стартует
    ///    забег, StartScreen не знает — он лишь публикует статику
    ///    OnPlayRequested («ставит геймплей»). Ставит её BootFlow в Awake:
    ///    OnPlayRequested → GameManager.StartRun. Обработчик — статический
    ///    метод: статика StartScreen переживает загрузку сцены, время жизни
    ///    самого BootFlow роли не играет.
    /// 4. StartRun публикует OnRunStarted — на него подписаны системы сцены
    ///    Game (EntitySpawner, RewardColumnRow, AudioDirector), их Start/
    ///    OnEnable при загрузке сцены гарантированно предшествуют тапу.
    ///
    /// Точка входа — сцена Boot (первая в Build Settings, проверяет
    /// ProjectBootstrap). Открытие Game.unity напрямую в редакторе флоу не
    /// запускает: GameManager.Instance там нет by design.
    /// </summary>
    public sealed class BootFlow : MonoBehaviour
    {
        [SerializeField] private string _gameSceneName = "Game";

        private bool _loadRequested;

        private void Awake()
        {
            StartScreen.OnPlayRequested = HandlePlayRequested;
        }

        private void Start()
        {
            if (_loadRequested) return;
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.MainMenu)
            {
                Debug.LogError("[BootFlow] GameManager не готов (Instance пуст или State != MainMenu) — сцена Game не загружается.");
                return;
            }
            _loadRequested = true;
            SceneManager.LoadScene(_gameSceneName);
        }

        private static void HandlePlayRequested()
        {
            var gm = GameManager.Instance;
            if (gm != null) gm.StartRun();
        }
    }
}
