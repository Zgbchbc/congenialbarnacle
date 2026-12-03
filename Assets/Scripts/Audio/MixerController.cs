using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace LastFrontier.Audio
{
    /// <summary>Фазы игры для снапшотов (unity-sound.md §2.3). Арена задаётся отдельным снапшотом поверх фазы.</summary>
    public enum AudioPhase
    {
        City,        // Base_City
        BtsApproach, // Base_BTS_Approach
        BtsWindow,   // Base_BTS_Window
        BossFight,   // Boss_Low поверх арены
        Paused,      // Paused
        Death        // Death (программные рампы, не TransitionTo)
    }

    /// <summary>
    /// Снапшоты и экспонированные параметры AudioMixer. Снапшоты переключает только
    /// AudioDirector (через этот контроллер); смерть и mute — программными рампами
    /// (у TransitionTo одна длительность на вызов, а смерти нужны две разные — §2.3).
    /// Все методы null-safe: без назначенного микшера звук играет «всухую» группами по умолчанию.
    /// </summary>
    public sealed class MixerController : MonoBehaviour
    {
        [SerializeField] AudioMixer _mixer;

        readonly Dictionary<string, AudioMixerSnapshot> _snapshots = new Dictionary<string, AudioMixerSnapshot>();

        sealed class Ramp
        {
            public string Param;
            public float FromDb, ToDb, Duration, T;
        }

        readonly List<Ramp> _ramps = new List<Ramp>();

        public AudioMixer Mixer { get { return _mixer; } }
        public bool HasMixer { get { return _mixer != null; } }

        public void SetMixer(AudioMixer mixer) { _mixer = mixer; _snapshots.Clear(); }

        AudioMixerSnapshot Snapshot(string name)
        {
            if (_mixer == null || string.IsNullOrEmpty(name)) return null;
            AudioMixerSnapshot snap;
            if (!_snapshots.TryGetValue(name, out snap))
            {
                snap = _mixer.FindSnapshot(name);
                _snapshots[name] = snap;
            }
            return snap;
        }

        /// <summary>Переход к именованному снапшоту за seconds (арены 1.5 с, фазы БТС 2.0 с, пауза 0.15 с).</summary>
        public void TransitionTo(string snapshotName, float seconds)
        {
            var snap = Snapshot(snapshotName);
            if (snap != null) snap.TransitionTo(Mathf.Max(0.01f, seconds));
        }

        /// <summary>Фаза игры → снапшот фазы; арена — отдельным вызовом TransitionTo(ArenaSnapshotName).</summary>
        public void SetPhase(AudioPhase phase, float seconds = 2f)
        {
            switch (phase)
            {
                case AudioPhase.City: TransitionTo("Base_City", seconds); break;
                case AudioPhase.BtsApproach: TransitionTo("Base_BTS_Approach", seconds); break;
                case AudioPhase.BtsWindow: TransitionTo("Base_BTS_Window", seconds); break;
                case AudioPhase.BossFight: TransitionTo("Boss_Low", 1.5f); break;
                case AudioPhase.Paused: TransitionTo("Paused", 0.15f); break;
                case AudioPhase.Death: StartDeathRamps(); break;
            }
        }

        /// <summary>Имя снапшота арены по боссу (Bosses.BossId / Core.BossKind — строковый маппинг у директора).</summary>
        public static string ArenaSnapshotName(string bossKey)
        {
            switch (bossKey)
            {
                case "Dancer": return "Arena_Dancer";
                case "Hammer": return "Arena_Hammer";
                case "Sower": return "Arena_Sower";
                case "Kombat":
                case "Combat": return "Arena_Kombat";
                case "Razdelshchik":
                case "Butcher": return "Arena_Razdelshchik";
                case "Fazan":
                case "Electrician": return "Arena_Fazan";
                case "Glavvrach":
                case "Surgeon": return "Arena_Glavvrach";
                default: return null;
            }
        }

        // ---------------------------------------------------------------
        // Экспонированные параметры и рампы
        // ---------------------------------------------------------------

        public static float VolToDb(float v01)
        {
            return v01 <= 0.001f ? -80f : Mathf.Max(-80f, 20f * Mathf.Log10(v01));
        }

        /// <summary>Громкость группы из настроек игрока (volMaster/volSFX/volCreature/volUI/volAmb), 0..1.</summary>
        public void SetGroupVolume(string exposedParam, float v01)
        {
            if (_mixer == null || string.IsNullOrEmpty(exposedParam)) return;
            CancelRamp(exposedParam);
            _mixer.SetFloat(exposedParam, VolToDb(Mathf.Clamp01(v01)));
        }

        public float GetGroupVolume(string exposedParam, float fallback)
        {
            float db;
            if (_mixer != null && _mixer.GetFloat(exposedParam, out db))
                return db <= -79f ? 0f : Mathf.Clamp01(Mathf.Pow(10f, db / 20f));
            return fallback;
        }

        /// <summary>Mute: программная рампа volMaster к −80 дБ и обратно за 0.03 с (§2.2).</summary>
        public void SetMuted(bool muted, float unmutedVol01)
        {
            if (_mixer == null) return;
            float from;
            if (!_mixer.GetFloat("volMaster", out from)) from = VolToDb(unmutedVol01);
            StartRamp("volMaster", from, muted ? -80f : VolToDb(unmutedVol01), 0.03f);
        }

        /// <summary>Смерть героя: duckAll → 0.3 за 0.4 с и Amb → 0 за 1.5 с — двумя рампами (§2.3).</summary>
        public void StartDeathRamps()
        {
            if (_mixer == null) return;
            float from;
            if (!_mixer.GetFloat("duckAll", out from)) from = 0f;
            StartRamp("duckAll", from, VolToDb(0.3f), 0.4f);
            if (!_mixer.GetFloat("duckAmb", out from)) from = 0f;
            StartRamp("duckAmb", from, -80f, 1.5f);
        }

        /// <summary>Откат рамп смерти (новый забег): duckAll/duckAmb обратно к 0 дБ.</summary>
        public void ClearDeathRamps(float seconds = 0.5f)
        {
            if (_mixer == null) return;
            float from;
            if (_mixer.GetFloat("duckAll", out from)) StartRamp("duckAll", from, 0f, seconds);
            if (_mixer.GetFloat("duckAmb", out from)) StartRamp("duckAmb", from, 0f, seconds);
        }

        void StartRamp(string param, float fromDb, float toDb, float duration)
        {
            CancelRamp(param);
            _ramps.Add(new Ramp { Param = param, FromDb = fromDb, ToDb = toDb, Duration = Mathf.Max(0.01f, duration), T = 0f });
        }

        void CancelRamp(string param)
        {
            for (int i = _ramps.Count - 1; i >= 0; i--)
                if (_ramps[i].Param == param) _ramps.RemoveAt(i);
        }

        void Update()
        {
            if (_mixer == null || _ramps.Count == 0) return;
            for (int i = _ramps.Count - 1; i >= 0; i--)
            {
                var r = _ramps[i];
                r.T += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(r.T / r.Duration);
                _mixer.SetFloat(r.Param, Mathf.Lerp(r.FromDb, r.ToDb, k));
                if (k >= 1f) _ramps.RemoveAt(i);
            }
        }
    }
}
