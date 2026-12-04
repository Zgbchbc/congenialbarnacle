using System;
using LastFrontier.Core;
using LastFrontier.Gameplay;
using UnityEngine;

namespace LastFrontier.UI
{
    // ИНТЕГРАЦИЯ (аудит A-1): локальный enum BtsPhase УДАЛЁН. Канонический —
    // LastFrontier.Core.BtsPhase (Core/GameEnums.cs): Wave / BossWindow /
    // BossWarning (последние 5 с перед боссом, ux-spec §2.3) / BossActive
    // (босс на поле). Событие GameUiEvents.BtsChanged ниже несёт Core.BtsPhase.

    /// <summary>Состояние кнопки босса в нижнем блоке и в панели 👹 (ux-spec §3.2).</summary>
    public enum BossButtonState
    {
        Available,
        ActiveBoss,   // этот босс сейчас на поле — золотая обводка
        Unavailable,  // другой босс активен
        Cooldown      // переход арены ~1,3 с — кольцевой прогресс
    }

    /// <summary>Фазы предупреждения о Гиганте (ux-spec §6).</summary>
    public enum GiantPhase
    {
        None,
        Appeared,   // фаза 1: виньетка-импульс + иконка 2 с
        Carrying,   // фаза 2: несёт машину, постоянного сигнала нет
        Telegraph,  // фаза 3: телеграф броска 1,2 с — кольцо обратного отсчёта
        Thrown      // фаза 5: машина брошена, иконка без машины
    }

    /// <summary>Снимок состояния оружия для WeaponWidget. Заполняет геймплей каждый кадр/по событиям.</summary>
    public struct WeaponViewState
    {
        public Sprite Icon;            // силуэт текущего ствола
        public bool IsReloading;
        public float ReloadProgress;   // 0..1 за время перезарядки текущего ствола (с учётом бонуса темпа)
        public int AmmoInMag;
        public int MagSize;            // для «Иглы» не используется (IsHeatMode)
        public bool IsHeatMode;        // «Игла»: вместо сегментов — шкала перегрева
        public float Heat;             // 0..1; 6 с огня = 1,0
        public bool Overheated;        // остывание 2,0 с, огонь заблокирован до нуля шкалы
    }

    /// <summary>
    /// Интерфейсы, которые реализует ГЕЙМПЛЕЙНАЯ сторона. UI только вызывает их и слушает события —
    /// UI не знает правил игры (баланс, ротация, спавн), геймплей не знает пикселей (ux-spec — единый источник геометрии).
    /// </summary>
    public interface IBossSummoner
    {
        bool CanSummon(string bossId);
        BossButtonState GetButtonState(string bossId);
        float ArenaTransitionProgress { get; } // 0..1 во время подъёма арены (~1,3 с)
        void SummonBoss(string bossId);
        event Action<string> BossSummoned;
        event Action<string> BossDied;
    }

    public interface ICheatGranter
    {
        // Панель 🎁 (ux-spec §7): выдача ствола засчитывается в коллекцию забега.
        void GrantWeapon(int weaponIndex);
        int CurrentWeaponIndex { get; }
        bool IsWeaponCollected(int weaponIndex);
        void GrantHealth100();
        void GrantHelpers(int count);
        void GrantAttackSpeed25();
        void GrantDamage25();
        void ResetBoosts();
    }

    public interface IRunState
    {
        bool RunActive { get; }
        void RestartRun();
        void QuitToMenu();
    }

    /// <summary>
    /// Очередь наград колонн v3 (v3-ui-tech §5). Реализует ГЕЙМПЛЕЙНАЯ сторона
    /// (колонны/ротация), UI только читает дескрипторы RewardOffer и слушает события.
    /// Индекс — позиция колонны в ряду (0 = активная/ближняя).
    /// </summary>
    public interface IColumnRewardSource
    {
        RewardOffer CurrentReward { get; }
        RewardOffer RewardAt(int queueIndex);
        event Action<int, RewardOffer> RewardAssigned; // колонне queueIndex назначена награда
        event Action<int> RewardGranted;               // награда колонны queueIndex выдана игроку
    }

    /// <summary>
    /// Шина событий геймплей → UI. Геймплей вызывает Publish*, UI подписывается в OnEnable.
    /// Статика допустима: HUD в игре один.
    /// </summary>
    public static class GameUiEvents
    {
        public static event Action<float, float> HealthChanged;      // current, max
        public static event Action<WeaponViewState> WeaponChanged;   // полная смена ствола
        public static event Action<int, int> CollectionChanged;      // collected, total (21)
        public static event Action<BtsPhase, float> BtsChanged;      // фаза, прогресс фазы 0..1
        public static event Action<GiantPhase> GiantPhaseChanged;
        public static event Action<float> GiantTelegraphTick;        // остаток телеграфа 1..0 во время Telegraph
        public static event Action<string, float, float> BossHealthChanged; // v3 §5: bossId, current, max — публикует BossManager с троттлингом
        public static event Action<int, int> SquadChanged;                  // v3 §5: count, max (20) — публикует GameManager.SetHelperCount

        public static void PublishHealth(float current, float max) => HealthChanged?.Invoke(current, max);
        public static void PublishWeapon(WeaponViewState s) => WeaponChanged?.Invoke(s);
        public static void PublishCollection(int collected, int total) => CollectionChanged?.Invoke(collected, total);
        public static void PublishBts(BtsPhase phase, float progress) => BtsChanged?.Invoke(phase, progress);
        public static void PublishGiant(GiantPhase phase) => GiantPhaseChanged?.Invoke(phase);
        public static void PublishGiantTelegraph(float remain01) => GiantTelegraphTick?.Invoke(remain01);
        public static void PublishBossHealth(string bossId, float current, float max) => BossHealthChanged?.Invoke(bossId, current, max);
        public static void PublishSquad(int count, int max) => SquadChanged?.Invoke(count, max);
    }
}
