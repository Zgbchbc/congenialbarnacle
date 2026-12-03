using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using LastFrontier.Bosses;
using LastFrontier.Combat;
using LastFrontier.Core;
using LastFrontier.Save;
using ZombieKind = LastFrontier.Core.ZombieKind; // канонический enum (Core/GameEnums.cs); копия в Combat удалена аудитом A-1, IZombieTarget.Kind — Core.ZombieKind

namespace LastFrontier.Audio
{
    /// <summary>
    /// Центр звука (unity-sound.md §7): выпечка клипов при загрузке, пул голосов,
    /// потоки непрерывных стволов, снапшоты фаз/арен, планировщики фона и стонов,
    /// настройки в SaveSystem. Аудио только озвучивает события других модулей и
    /// ничего не решает об игре; все публичные вызовы — fire-and-forget, null-safe
    /// до конца выпечки и без микшера.
    ///
    /// Сцена: один GameObject с этим компонентом; в инспекторе — AudioMixer и
    /// (необязательно) SoundBank + группы микшера по шинам. AudioListener — на камере.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        public static AudioDirector I { get; private set; }

        [Header("Миксер и каталог (unity-sound.md §2, §7)")]
        [SerializeField] AudioMixer _mixer;
        [SerializeField] SoundBank _bank;
        [SerializeField] AudioMixerGroup _groupSfxPlayer;
        [SerializeField] AudioMixerGroup _groupSfxWorld;
        [SerializeField] AudioMixerGroup _groupCreatureCrowd;
        [SerializeField] AudioMixerGroup _groupCreatureBoss;
        [SerializeField] AudioMixerGroup _groupUi;
        [SerializeField] AudioMixerGroup _groupAmb;

        /// <summary>Реестр живых зомби для планировщика стонов/гула толпы. Ставит модуль Enemies/Spawner.</summary>
        public static Func<IReadOnlyList<IZombieTarget>> ZombieProvider;

        public bool IsReady { get; private set; }
        /// <summary>Прогресс выпечки 0..1 — для экрана загрузки.</summary>
        public event Action<float> BakeProgress;

        VoiceManager _voices;
        MixerController _mixerCtl;
        StreamChannels _streams;
        SaveData _save;
        bool _muted;

        AudioSource _srcUi, _srcAmbA, _srcAmbB, _srcCrowd, _srcHeartbeat;

        // Состояние фаз для снапшотов и фона
        string _arenaKey;                 // ключ босса активной арены или null
        BtsPhase _uiPhase = BtsPhase.Wave;
        bool _runActive;
        float _heroHpFrac = 1f;

        struct Scheduled
        {
            public float At;
            public string Id;
            public Vector3 Pos;
            public float VolMul;
            public int Category;
        }

        readonly List<Scheduled> _scheduled = new List<Scheduled>(16);
        readonly Dictionary<string, float> _dedupe = new Dictionary<string, float>();
        readonly Dictionary<string, RecipeDef> _recipes = new Dictionary<string, RecipeDef>();

        float _moanTimer = 0.5f;
        float _windTimer = 1f;
        float _incidentalTimer = 8f;
        float _arenaFxTimer = 3f;
        float _heartbeatTimer;
        bool _ambFlip;

        // ---------------------------------------------------------------
        // Жизненный цикл
        // ---------------------------------------------------------------

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;

            _save = SaveSystem.Load();
            _muted = _save != null && _save.AudioMuted;

            var groups = new Dictionary<SoundBus, AudioMixerGroup>
            {
                { SoundBus.SfxPlayer, _groupSfxPlayer },
                { SoundBus.SfxWorld, _groupSfxWorld },
                { SoundBus.CreatureCrowd, _groupCreatureCrowd },
                { SoundBus.CreatureBoss, _groupCreatureBoss },
                { SoundBus.UI, _groupUi },
                { SoundBus.Amb, _groupAmb }
            };

            _mixerCtl = gameObject.AddComponent<MixerController>();
            if (_mixer != null) _mixerCtl.SetMixer(_mixer);

            var poolHolder = new GameObject("VoicePool");
            poolHolder.transform.SetParent(transform, false);
            _voices = new VoiceManager(poolHolder.transform, groups);
            _voices.ExternalVoiceCounter = CountExternalVoices;

            var streamHolder = new GameObject("Streams");
            streamHolder.transform.SetParent(transform, false);
            _streams = streamHolder.AddComponent<StreamChannels>();
            _streams.Init(groups);

            _srcUi = MakeDedicated("SrcUI", _groupUi);
            _srcAmbA = MakeDedicated("SrcAmbA", _groupAmb);
            _srcAmbB = MakeDedicated("SrcAmbB", _groupAmb);
            _srcCrowd = MakeDedicated("SrcCrowd", _groupCreatureCrowd);
            _srcCrowd.loop = true;
            _srcHeartbeat = MakeDedicated("SrcHeartbeat", _groupSfxPlayer);
            _srcHeartbeat.loop = true;

            if (_bank == null)
            {
                _bank = ScriptableObject.CreateInstance<SoundBank>();
                _bank.BuildDefault();
            }
            else if (_bank.Defs.Count == 0) _bank.BuildDefault();

            var all = SynthRecipes.All;
            for (int i = 0; i < all.Count; i++) _recipes[all[i].Id] = all[i];

            ApplySavedVolumes();
        }

        AudioSource MakeDedicated(string name, AudioMixerGroup group)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.outputAudioMixerGroup = group;
            return src;
        }

        int CountExternalVoices()
        {
            int n = _streams != null ? _streams.SoundingCount : 0;
            if (_srcCrowd != null && _srcCrowd.isPlaying) n++;
            if (_srcHeartbeat != null && _srcHeartbeat.isPlaying) n++;
            if (_srcAmbA != null && _srcAmbA.isPlaying) n++;
            if (_srcAmbB != null && _srcAmbB.isPlaying) n++;
            if (_srcUi != null && _srcUi.isPlaying) n++;
            return n;
        }

        void Start()
        {
            Subscribe();
            StartCoroutine(BakeRoutine());
        }

        void OnDestroy()
        {
            Unsubscribe();
            if (I == this) I = null;
        }

        // ---------------------------------------------------------------
        // Выпечка клипов (§1.2): ~45 с аудио, пакетами по кадрам загрузки
        // ---------------------------------------------------------------

        IEnumerator BakeRoutine()
        {
            var contexts = new Dictionary<int, SynthContext>();
            bool highQuality = _save != null && _save.AudioQuality == 1;
            var defs = _bank.Defs;
            int done = 0;
            for (int i = 0; i < defs.Count; i++)
            {
                var def = defs[i];
                RecipeDef recipe;
                if (_recipes.TryGetValue(def.Id, out recipe))
                {
                    int sr = def.HighRate || highQuality ? 44100 : 22050;
                    SynthContext ctx;
                    if (!contexts.TryGetValue(sr, out ctx))
                    {
                        ctx = new SynthContext(sr);
                        contexts[sr] = ctx;
                    }
                    float[] samples = recipe.Render(ctx);
                    Synth.SoftClip(samples);
                    var clip = AudioClip.Create(def.Id, samples.Length, 1, sr, false);
                    clip.SetData(samples, 0);
                    def.Clip = clip;
                }
                done++;
                if (done % 4 == 0)
                {
                    var handler = BakeProgress;
                    if (handler != null) handler(done / (float)defs.Count);
                    yield return null;
                }
            }
            var doneHandler = BakeProgress;
            if (doneHandler != null) doneHandler(1f);
            IsReady = true;
            var crowdDef = _bank.Get("amb_crowd");
            if (crowdDef != null && crowdDef.Clip != null) _srcCrowd.clip = crowdDef.Clip;
            var hbDef = _bank.Get("heartbeat");
            if (hbDef != null && hbDef.Clip != null) _srcHeartbeat.clip = hbDef.Clip;
        }

        // ---------------------------------------------------------------
        // Публичный API (unity-sound.md §7)
        // ---------------------------------------------------------------

        /// <summary>Играть звук каталога в точке мира. Приоритет/шина/громкость — из каталога.</summary>
        public bool Play(string id, Vector3 pos, float volMul = 1f)
        {
            if (!IsReady || _bank == null) return false;
            var def = _bank.Get(id);
            if (def == null || def.Clip == null) return false;
            if (def.ThrottleSec > 0f && !_voices.TryThrottle("id:" + id, def.ThrottleSec)) return false;
            return _voices.Play(def, pos, volMul, VoiceManager.CategoryGeneral);
        }

        /// <summary>Играть звук с явным приоритетом (редкие вызовы поверх каталога).</summary>
        public bool Play(string id, Vector3 pos, SoundPriority priority, float volMul = 1f)
        {
            if (!IsReady || _bank == null) return false;
            var def = _bank.Get(id);
            if (def == null || def.Clip == null) return false;
            if (def.Priority == priority) return Play(id, pos, volMul);
            var copy = new SoundDef
            {
                Id = def.Id, Priority = priority, Bus = def.Bus, BaseVol = def.BaseVol,
                SpatialBlend = def.SpatialBlend, ThrottleSec = 0f, Clip = def.Clip
            };
            return _voices.Play(copy, pos, volMul, VoiceManager.CategoryGeneral);
        }

        /// <summary>2D-звук: UI/БТС идут через выделенный srcUI (PlayOneShot — перекрытия допустимы).</summary>
        public bool Play2D(string id, float volMul = 1f)
        {
            if (!IsReady || _bank == null) return false;
            var def = _bank.Get(id);
            if (def == null || def.Clip == null) return false;
            if (def.Bus == SoundBus.UI)
            {
                _srcUi.PlayOneShot(def.Clip, def.BaseVol * volMul);
                return true;
            }
            return _voices.Play(def, ListenerPos(), volMul, VoiceManager.CategoryGeneral, flat: true);
        }

        /// <summary>Непрерывный звук (способ B): streamId — igla/fakel/rust/arc; ключ канала — свой на эмитента.</summary>
        public bool StartStream(string channelKey, string streamId, Transform anchor, float baseVol, float spatialBlend = 0.25f)
        {
            if (!IsReady || _streams == null) return false;
            return _streams.StartStream(channelKey, streamId, anchor, SoundBus.SfxPlayer, baseVol, spatialBlend);
        }

        public void SetStreamParam(string channelKey, float v)
        {
            if (_streams != null) _streams.SetParam(channelKey, v);
        }

        public void StopStream(string channelKey)
        {
            if (_streams != null) _streams.StopStream(channelKey);
        }

        Vector3 ListenerPos()
        {
            var listener = FindObjectOfType<AudioListener>();
            return listener != null ? listener.transform.position : transform.position;
        }

        // ---------------------------------------------------------------
        // Настройки и сейв (§6.1)
        // ---------------------------------------------------------------

        void ApplySavedVolumes()
        {
            if (_save == null) return;
            if (_mixerCtl.HasMixer)
            {
                _mixerCtl.SetGroupVolume("volSFX", _save.AudioVolSfx);
                _mixerCtl.SetGroupVolume("volCreature", _save.AudioVolCreature);
                _mixerCtl.SetGroupVolume("volUI", _save.AudioVolUi);
                _mixerCtl.SetGroupVolume("volAmb", _save.AudioVolAmb);
                _mixerCtl.SetGroupVolume("volMaster", _muted ? 0f : _save.AudioVolMaster);
            }
            else
            {
                AudioListener.volume = _muted ? 0f : _save.AudioVolMaster;
            }
        }

        void PersistSave()
        {
            if (_save != null) SaveSystem.Store(_save);
        }

        public bool Muted { get { return _muted; } }

        public void SetMuted(bool muted)
        {
            _muted = muted;
            if (_save != null)
            {
                _save.AudioMuted = muted;
                PersistSave();
            }
            if (_mixerCtl.HasMixer) _mixerCtl.SetMuted(muted, _save != null ? _save.AudioVolMaster : 0.9f);
            else AudioListener.volume = muted ? 0f : (_save != null ? _save.AudioVolMaster : 0.9f);
            if (!muted) Play2D("ui_click", 1f); // подтверждающий щелчок при снятии mute (§6)
        }

        /// <summary>Слайдер громкости: exposedParam — volMaster/volSFX/volCreature/volUI/volAmb.</summary>
        public void SetGroupVolume(string exposedParam, float v01)
        {
            v01 = Mathf.Clamp01(v01);
            if (_mixerCtl.HasMixer) _mixerCtl.SetGroupVolume(exposedParam, v01);
            else if (exposedParam == "volMaster") AudioListener.volume = _muted ? 0f : v01;
            if (_save == null) return;
            switch (exposedParam)
            {
                case "volMaster": _save.AudioVolMaster = v01; break;
                case "volSFX": _save.AudioVolSfx = v01; break;
                case "volCreature": _save.AudioVolCreature = v01; break;
                case "volUI": _save.AudioVolUi = v01; break;
                case "volAmb": _save.AudioVolAmb = v01; break;
                default: return;
            }
            PersistSave();
        }

        // ---------------------------------------------------------------
        // Подписки на события модулей
        // ---------------------------------------------------------------

        GameManager _gm;

        void Subscribe()
        {
            CombatEvents.ShotFired += OnShotFired;
            CombatEvents.ReloadStarted += OnReloadStarted;
            CombatEvents.ReloadFinished += OnReloadFinished;
            CombatEvents.Hit += OnHit;
            CombatEvents.NetDeployed += OnNetDeployed;
            CombatEvents.Explosion += OnExplosion;
            CombatEvents.HeroDamaged += OnHeroDamaged;
            CombatEvents.HelperDied += OnHelperDied;
            CombatEvents.HeroDied += OnHeroDied;
            LastFrontier.Weapons.ExplosionUtility.Exploded += OnUtilityExplosion;

            BossEvents.BossSummoned += OnBossSummoned;
            BossEvents.BossSpawned += OnBossSpawned;
            BossEvents.BossDefeated += OnBossDefeated;
            BossEvents.ArenaTransitionStarted += OnArenaTransitionStarted;
            BossEvents.ArenaReturnedToStreet += OnArenaReturned;
            BossEvents.WeakPointDestroyed += OnWeakPointDestroyed;
            BossEvents.GiantSpawned += OnGiantSpawned;
            BossEvents.GiantTelegraph += OnGiantTelegraph;
            BossEvents.GiantCarReleased += OnGiantCarReleased;
            BossEvents.GiantCarLanded += OnGiantCarLanded;
            BossEvents.CanisterLaunched += OnCanisterLaunched;
            BossEvents.CanisterExploded += OnCanisterExploded;

            LastFrontier.UI.GameUiEvents.HealthChanged += OnHealthChanged;
            LastFrontier.UI.GameUiEvents.BtsChanged += OnBtsChanged;
            LastFrontier.UI.GameUiEvents.WeaponChanged += OnWeaponChangedSound;

            _gm = GameManager.Instance;
            if (_gm != null)
            {
                _gm.OnRunStarted += OnRunStarted;
                _gm.OnRunEnded += OnRunEnded;
                _gm.OnPauseChanged += OnPauseChanged;
                // OnBossDue у GameManager БОЛЬШЕ НЕТ: цикл БТС — один, в BossManager;
                // bts_warning приходит через BtsChanged (переход в BossWarning).
            }
        }

        void Unsubscribe()
        {
            CombatEvents.ShotFired -= OnShotFired;
            CombatEvents.ReloadStarted -= OnReloadStarted;
            CombatEvents.ReloadFinished -= OnReloadFinished;
            CombatEvents.Hit -= OnHit;
            CombatEvents.NetDeployed -= OnNetDeployed;
            CombatEvents.Explosion -= OnExplosion;
            CombatEvents.HeroDamaged -= OnHeroDamaged;
            CombatEvents.HelperDied -= OnHelperDied;
            CombatEvents.HeroDied -= OnHeroDied;
            LastFrontier.Weapons.ExplosionUtility.Exploded -= OnUtilityExplosion;

            BossEvents.BossSummoned -= OnBossSummoned;
            BossEvents.BossSpawned -= OnBossSpawned;
            BossEvents.BossDefeated -= OnBossDefeated;
            BossEvents.ArenaTransitionStarted -= OnArenaTransitionStarted;
            BossEvents.ArenaReturnedToStreet -= OnArenaReturned;
            BossEvents.WeakPointDestroyed -= OnWeakPointDestroyed;
            BossEvents.GiantSpawned -= OnGiantSpawned;
            BossEvents.GiantTelegraph -= OnGiantTelegraph;
            BossEvents.GiantCarReleased -= OnGiantCarReleased;
            BossEvents.GiantCarLanded -= OnGiantCarLanded;
            BossEvents.CanisterLaunched -= OnCanisterLaunched;
            BossEvents.CanisterExploded -= OnCanisterExploded;

            LastFrontier.UI.GameUiEvents.HealthChanged -= OnHealthChanged;
            LastFrontier.UI.GameUiEvents.BtsChanged -= OnBtsChanged;
            LastFrontier.UI.GameUiEvents.WeaponChanged -= OnWeaponChangedSound;

            UnwireBossAudio();

            if (_gm != null)
            {
                _gm.OnRunStarted -= OnRunStarted;
                _gm.OnRunEnded -= OnRunEnded;
                _gm.OnPauseChanged -= OnPauseChanged;
                _gm = null;
            }
        }

        // ---------------------------------------------------------------
        // Боевые события → звуки
        // ---------------------------------------------------------------

        static string ShotSoundId(WeaponDef w)
        {
            switch (w.Id)
            {
                case 1: return "shot_pistol";
                case 2: return "shot_revolver";
                case 3: return "shot_zhalo";
                case 4: return "shot_grom";
                case 5: return "shot_barrier";
                case 6: return "shot_crossbow";
                case 8: return "shot_iskra";
                case 9: return "shot_kometa";
                case 10: return "shot_polaris";
                case 11: return "shot_prygun";
                case 12: return "shot_moroz";
                case 13: return "shot_circular";
                case 14: return "shot_shveyka";
                case 15: return "shot_stupa";
                case 18: return "shot_yakor";
                case 19: return "shot_teneta";
                case 20: return "shot_peklo";
                case 21: return "shot_klyuch";
                default: return null; // 7/16/17 — потоковые
            }
        }

        static string StreamIdFor(WeaponDef w)
        {
            switch (w.Id)
            {
                case 7: return "fakel";
                case 16: return "igla";
                case 17: return "rust";
                default: return null;
            }
        }

        static float StreamBaseVol(WeaponDef w)
        {
            switch (w.Id)
            {
                case 7: return 0.5f;
                case 16: return 0.5f;
                case 17: return 0.42f;
                default: return 0.45f;
            }
        }

        void OnShotFired(Shooter s, WeaponDef w)
        {
            if (!IsReady || s == null || w == null) return;
            _runActive = true;
            Vector3 pos = s.Muzzle != null ? s.Muzzle.position : s.transform.position;
            string streamId = StreamIdFor(w);
            if (streamId != null)
            {
                string key = "shooter_" + s.GetInstanceID();
                float vol = StreamBaseVol(w) * (s.IsHero ? 1f : 0.55f);
                _streams.StartStream(key, streamId, s.transform, SoundBus.SfxPlayer,
                                     vol, s.IsHero ? 0.25f : 0.6f);
                if (w.Id == 16)
                    _streams.SetParam(key, Mathf.Clamp01((s.LaserChargeMultiplier - 1f) / 0.30f));
                return;
            }
            string id = ShotSoundId(w);
            if (id == null) return;
            int category = s.IsHero ? VoiceManager.CategoryGeneral : VoiceManager.CategoryHelperShot;
            float volMul = s.IsHero ? 1f : 0.55f;
            var def = _bank.Get(id);
            if (def != null && def.Clip != null)
                _voices.Play(def, pos, volMul, category);

            // Сопутствующие слои по спекам §1–§2
            switch (w.Id)
            {
                case 4: // помпа «Грома» после выстрела
                    Schedule(0.18f, "rl_pump", pos, volMul, category);
                    break;
                case 6: // свист болта на дальней дистанции
                    Schedule(0.05f, "bolt_whistle", pos, 1f, VoiceManager.CategoryGeneral);
                    break;
                case 9: // полёт ракеты
                    Schedule(0.05f, "rocket_flight", pos, 1f, VoiceManager.CategoryGeneral);
                    break;
                case 15: // свист мины на излёте
                    Schedule(0.55f, "mina_whistle", pos, 1f, VoiceManager.CategoryGeneral);
                    break;
                case 18: // рывок троса «Якоря»
                    Schedule(0.25f, "harpoon_pull", pos, 1f, VoiceManager.CategoryGeneral);
                    break;
            }
        }

        void Schedule(float delay, string id, Vector3 pos, float volMul, int category)
        {
            _scheduled.Add(new Scheduled
            {
                At = Time.time + delay, Id = id, Pos = pos, VolMul = volMul, Category = category
            });
        }

        // --- Перезарядки по фазам (§5.2): расписание долей длительности ---

        static readonly Dictionary<int, (float Frac, string Id)[]> ReloadPhases =
            new Dictionary<int, (float, string)[]>
            {
                { 1,  new[] { (0f, "rl_mag_out"), (0.45f, "rl_mag_in"), (0.8f, "rl_mag_cock") } },
                { 2,  new[] { (0f, "rl_rev_open"), (0.2f, "rl_rev_extract"), (0.7f, "rl_rev_loader"), (0.95f, "rl_rev_close") } },
                { 3,  new[] { (0f, "rl_mag_out"), (0.45f, "rl_mag_in"), (0.8f, "rl_mag_cock") } },
                { 5,  new[] { (0f, "rl_mag_out"), (0.45f, "rl_mag_in"), (0.8f, "rl_mag_cock") } },
                { 21, new[] { (0f, "rl_mag_out"), (0.45f, "rl_mag_in"), (0.8f, "rl_mag_cock") } },
                { 6,  new[] { (0f, "rl_bow_creak"), (0.7f, "rl_bow_bolt") } },
                { 7,  new[] { (0f, "rl_fakel_tank"), (0.4f, "rl_fakel_thread"), (0.85f, "rl_fakel_test") } },
                { 8,  new[] { (0f, "rl_iskra_cart"), (0.3f, "rl_iskra_charge") } },
                { 9,  new[] { (0f, "rl_kometa_load"), (0.6f, "rl_kometa_latch") } },
                { 10, new[] { (0f, "rl_polaris_vent"), (0.55f, "rl_polaris_cell") } },
                { 11, new[] { (0f, "rl_prygun_breech"), (0.7f, "rl_prygun_close") } },
                { 12, new[] { (0f, "rl_moroz_can"), (0.6f, "rl_moroz_purge") } },
                { 13, new[] { (0f, "rl_circ_case"), (0.35f, "rl_circ_disc"), (0.7f, "rl_circ_spin") } },
                { 14, new[] { (0f, "rl_shv_tape"), (0.6f, "rl_shv_click") } },
                { 15, new[] { (0f, "rl_stupa_mine"), (0.4f, "rl_stupa_wipe") } },
                { 16, new[] { (0f, "rl_igla_cool") } },
                { 17, new[] { (0f, "rl_rust_tank"), (0.3f, "rl_rust_shake"), (0.6f, "rl_rust_pump") } },
                { 18, new[] { (0f, "rl_yakor_winch"), (0.7f, "rl_yakor_load") } },
                { 19, new[] { (0f, "rl_teneta_cap") } },
                { 20, new[] { (0f, "rl_peklo_charge"), (0.8f, "rl_peklo_safety") } },
            };

        void OnReloadStarted(Shooter s, WeaponDef w)
        {
            if (!IsReady || s == null || w == null) return;
            float duration = w.ReloadSeconds / Mathf.Max(0.1f, s.AttackSpeedMultiplier);
            Vector3 pos = s.transform.position;
            if (w.Id == 4)
            {
                // «Гром»: трубка заряжается по одному патрону (~0.3 с), финал — помпа
                int shells = Mathf.Max(1, w.Magazine);
                for (int i = 0; i < shells; i++)
                    Schedule(duration * (0.05f + 0.8f * i / shells), "rl_shell", pos,
                             s.IsHero ? 1f : 0.5f, VoiceManager.CategoryGeneral);
                Schedule(duration * 0.95f, "rl_pump", pos, s.IsHero ? 1f : 0.5f, VoiceManager.CategoryGeneral);
                return;
            }
            (float Frac, string Id)[] phases;
            if (!ReloadPhases.TryGetValue(w.Id, out phases)) return;
            for (int i = 0; i < phases.Length; i++)
            {
                float frac = phases[i].Frac;
                string clipId = phases[i].Id;
                // Задержка фазы 0 — немедленно через PlayReloadPhase (общий путь с анимационными событиями)
                if (frac <= 0f) PlayReloadPhase(w.Id, frac, s.IsHero, pos);
                else _scheduled.Add(new Scheduled
                {
                    At = Time.time + duration * frac, Id = clipId, Pos = pos,
                    VolMul = s.IsHero ? 1f : 0.5f, Category = VoiceManager.CategoryGeneral
                });
            }
        }

        /// <summary>
        /// Единая точка звука фазы перезарядки: сюда приходят и расписание
        /// OnReloadStarted, и Animation Events через FighterAudio. Дедупликация
        /// 50 мс по ключу (ствол+фаза) — §5.2.
        /// </summary>
        public void PlayReloadPhase(int weaponId, float phaseFrac, bool isHero, Vector3 pos)
        {
            if (!IsReady) return;
            string clipId = null;
            if (weaponId == 4)
            {
                clipId = phaseFrac > 0.9f ? "rl_pump" : "rl_shell";
            }
            else
            {
                (float Frac, string Id)[] phases;
                if (!ReloadPhases.TryGetValue(weaponId, out phases)) return;
                float best = float.MaxValue;
                for (int i = 0; i < phases.Length; i++)
                {
                    float d = Mathf.Abs(phases[i].Frac - phaseFrac);
                    if (d < best) { best = d; clipId = phases[i].Id; }
                }
                if (best > 0.08f || clipId == null) return;
            }
            string key = "rl:" + weaponId + ":" + clipId;
            float last;
            if (_dedupe.TryGetValue(key, out last) && Time.time - last < 0.05f) return;
            _dedupe[key] = Time.time;
            var def = _bank.Get(clipId);
            if (def == null || def.Clip == null) return;
            // Игрок — P2 из каталога; помощники — тот же звук P3 и vol×0.5 (копия определения)
            if (isHero)
            {
                _voices.Play(def, pos, 1f, VoiceManager.CategoryGeneral);
            }
            else
            {
                var copy = new SoundDef
                {
                    Id = def.Id, Priority = SoundPriority.P3, Bus = def.Bus, BaseVol = def.BaseVol,
                    SpatialBlend = def.SpatialBlend, Clip = def.Clip
                };
                _voices.Play(copy, pos, 0.5f, VoiceManager.CategoryGeneral);
            }
        }

        void OnReloadFinished(Shooter s, WeaponDef w)
        {
            if (!IsReady || s == null || w == null) return;
            if (w.Id == 16) Play("rl_igla_ready", s.transform.position, s.IsHero ? 1f : 0.5f);
        }

        void OnHit(Shooter s, IZombieTarget z, float dmg, bool crit, bool died)
        {
            if (!IsReady || z == null) return;
            Vector3 pos = z.Position;
            int targetKey = z.Transform != null ? z.Transform.GetInstanceID() : 0;
            if (_voices.TryThrottle("hit:" + targetKey, 0.06f))
            {
                string id = crit ? "hit_crit" : (z.IsBossLike ? "hit_boss" : "hit_flesh");
                Play(id, pos);
            }
            if (died)
            {
                if (z.Kind == ZombieKind.Giant) Play("giant_death", pos);
                else Play("zombie_death", pos);
            }
        }

        void OnNetDeployed(Shooter s, Vector3 center, IReadOnlyList<IZombieTarget> caught)
        {
            Play("net_open", center);
        }

        void OnHeroDamaged(float dmg, bool absorbedByClone)
        {
            if (!IsReady) return;
            if (absorbedByClone) Play("hit_flesh", ListenerPos(), SoundPriority.P1, 0.8f);
            else Play2D("hero_hurt");
        }

        void OnHelperDied()
        {
            Play2D("clone_death");
        }

        void OnHeroDied()
        {
            if (!IsReady) return;
            _runActive = false;
            _streams.StopAll();
            Play2D("hero_death");
            _mixerCtl.SetPhase(AudioPhase.Death);
            Schedule(1.2f, "defeat_sting", ListenerPos(), 1f, VoiceManager.CategoryGeneral);
        }

        // ---------------------------------------------------------------
        // Боссы, арены, БТС
        // ---------------------------------------------------------------

        static string BossAppearSound(BossId id)
        {
            switch (id)
            {
                case BossId.Dancer: return "dancer_appear";
                case BossId.Hammer: return "hammer_appear";
                case BossId.Sower: return "sower_appear";
                case BossId.Kombat: return "kombat_appear";
                case BossId.Razdelshchik: return "razdel_appear";
                case BossId.Fazan: return "fazan_appear";
                case BossId.Glavvrach: return "glavr_appear";
                default: return null;
            }
        }

        void OnBossSummoned(BossId id) { _arenaKey = id.ToString(); }

        void OnArenaTransitionStarted(BossId id)
        {
            _arenaKey = id.ToString();
            string snap = MixerController.ArenaSnapshotName(_arenaKey);
            if (snap != null) _mixerCtl.TransitionTo(snap, 1.5f);
            _arenaFxTimer = 1.5f;
        }

        void OnBossSpawned(BossBase boss)
        {
            WireBossAudio(boss); // телеграфы этого босса — сюда (подписка на инстанс)
            if (!IsReady) return;
            if (!_voices.TryThrottle("gong_in", 0.5f)) return;
            Play2D("boss_gong");
            if (boss != null)
            {
                var id = (BossId)boss.Id;
                string appear = BossAppearSound(id);
                if (appear != null) Play(appear, boss.transform.position);
            }
            _mixerCtl.SetPhase(AudioPhase.BossFight, 1.5f);
        }

        void OnBossDefeated(BossBase boss)
        {
            UnwireBossAudio();
            if (!IsReady) return;
            if (_voices.TryThrottle("gong_up", 0.5f))
            {
                Play2D("boss_gong_up");
                Play2D("victory_chord", 0.8f);
            }
        }

        void OnArenaReturned()
        {
            _arenaKey = null;
            _mixerCtl.SetPhase(AudioPhase.City, 1.5f);
        }

        void OnWeakPointDestroyed(WeakPoint wp)
        {
            if (!IsReady || wp == null) return;
            // Сумка с ампулами и баллон — стекло; трансформаторы/туши — металл/глухой удар
            string id = wp.name != null && wp.name.Contains("transformer") ? "weak_metal_break" : "weak_glass_break";
            Play(id, wp.transform.position);
        }

        void OnGiantSpawned()
        {
            if (!IsReady) return;
            Vector3 pos = ListenerPos() + new Vector3(0f, 0f, -25f);
            Play("moan_giant", pos, SoundPriority.P2, 1f);
        }

        void OnGiantCarReleased()
        {
            if (!IsReady) return;
            Play("car_flight", ListenerPos() + new Vector3(0f, 3f, -18f));
        }

        void OnGiantCarLanded()
        {
            if (!IsReady) return;
            Play("giant_land", ListenerPos() + new Vector3(0f, 0f, -6f), SoundPriority.P0, 1f);
        }

        // ---------------------------------------------------------------
        // Взрывы, телеграфы, получение оружия (подключено интегратором:
        // раньше клипы boom_*/ui_weapon_get и события телеграфов боссов
        // не имели ни одного подписчика — ревью AV §1.2/§1.5/§1.6)
        // ---------------------------------------------------------------

        static string BoomSoundId(int weaponId)
        {
            switch (weaponId)
            {
                case 15: return "boom_mortar";  // «Ступа»
                case 20: return "boom_peklo";   // «Пекло»
                default: return "boom_rocket";  // «Комета», граната «Прыгуна», прочее
            }
        }

        void OnExplosion(Vector3 pos, int weaponId)
        {
            if (!IsReady) return;
            Play(BoomSoundId(weaponId), pos, SoundPriority.P0, 1f);
        }

        void OnUtilityExplosion(Vector3 pos, LastFrontier.Weapons.WeaponId id)
        {
            if (!IsReady) return;
            Play(BoomSoundId((int)id), pos, SoundPriority.P0, 1f);
        }

        void OnGiantTelegraph()
        {
            if (!IsReady) return;
            // Подъём машины — главный телеграф Гиганта: P0, как и приземление.
            Play("giant_lift", ListenerPos() + new Vector3(0f, 2f, -18f), SoundPriority.P0, 1f);
        }

        void OnCanisterLaunched(Vector3 pos)
        {
            if (!IsReady) return;
            Play("kombat_canister", pos);
        }

        void OnCanisterExploded(Vector3 pos)
        {
            if (!IsReady) return;
            Play("boom_canister", pos, SoundPriority.P0, 1f);
        }

        void OnWeaponChangedSound(LastFrontier.UI.WeaponViewState state)
        {
            // Новое оружие в руках героя — «наградной» момент игры (ревью AV §1.6).
            if (!IsReady) return;
            Play2D("ui_weapon_get");
        }

        // --- Телеграфы боссов: подписка на инстанс активного босса ---

        BossBase _wiredBoss;
        string _fazanArcKey;

        void WireBossAudio(BossBase boss)
        {
            UnwireBossAudio();
            _wiredBoss = boss;
            if (boss == null) return;
            boss.TelegraphStarted += OnBossTelegraph;
            var hammer = boss as HammerBoss;
            if (hammer != null) hammer.SlamLanded += OnHammerSlam;
            var dancer = boss as DancerBoss;
            if (dancer != null)
            {
                dancer.TelegraphZone += OnDancerTelegraphZone;
                dancer.ZoneStrike += OnDancerZoneStrike;
            }
            var fazan = boss as FazanBoss;
            if (fazan != null)
            {
                fazan.CurtainTelegraph += OnFazanTelegraph;
                fazan.CurtainArcFlash += OnFazanArcFlash;
            }
        }

        void UnwireBossAudio()
        {
            if (_fazanArcKey != null)
            {
                StopStream(_fazanArcKey);
                _fazanArcKey = null;
            }
            var boss = _wiredBoss;
            _wiredBoss = null;
            if (boss == null) return;
            boss.TelegraphStarted -= OnBossTelegraph;
            var hammer = boss as HammerBoss;
            if (hammer != null) hammer.SlamLanded -= OnHammerSlam;
            var dancer = boss as DancerBoss;
            if (dancer != null)
            {
                dancer.TelegraphZone -= OnDancerTelegraphZone;
                dancer.ZoneStrike -= OnDancerZoneStrike;
            }
            var fazan = boss as FazanBoss;
            if (fazan != null)
            {
                fazan.CurtainTelegraph -= OnFazanTelegraph;
                fazan.CurtainArcFlash -= OnFazanArcFlash;
            }
        }

        void OnBossTelegraph(BossBase boss, string attack)
        {
            if (!IsReady || boss == null) return;
            string id = null;
            switch (attack)
            {
                case "HammerSlam": id = "hammer_telegraph"; break;
                case "HookPull": id = "razdel_hook"; break;      // единственная атака, двигающая героя
                case "MeatBait": id = "razdel_bait"; break;
                case "Reanimate": id = "glavr_revive"; break;    // «воскрешение» обязано звучать
                case "ScalpelDash": id = "glavr_dash"; break;
                case "SowSpores": id = "sower_exhale"; break;
                // Танцор и Фазан озвучиваются именными событиями ниже —
                // здесь их нет, чтобы не было дубля с TelegraphZone/CurtainTelegraph.
            }
            if (id != null) Play(id, boss.transform.position, SoundPriority.P0, 1f);
        }

        void OnHammerSlam(Vector3 pos)
        {
            if (!IsReady) return;
            Play("hammer_slam", pos, SoundPriority.P0, 1f);
        }

        void OnDancerTelegraphZone(int lane)
        {
            if (!IsReady) return;
            Play("dancer_ding", ListenerPos() + new Vector3(0f, 2f, -15f), SoundPriority.P0, 1f);
        }

        void OnDancerZoneStrike(int lane)
        {
            if (!IsReady) return;
            Play("dancer_light_hit", ListenerPos() + new Vector3(0f, 2f, -15f), SoundPriority.P0, 1f);
        }

        void OnFazanTelegraph(int boundary)
        {
            if (!IsReady) return;
            Vector3 pos = _wiredBoss != null ? _wiredBoss.transform.position : ListenerPos();
            Play("fazan_telegraph", pos, SoundPriority.P0, 1f);
        }

        void OnFazanArcFlash(int boundary)
        {
            if (!IsReady || _wiredBoss == null) return;
            if (_fazanArcKey == null)
            {
                _fazanArcKey = "fazan_arc_" + _wiredBoss.GetInstanceID();
                StartStream(_fazanArcKey, "arc", _wiredBoss.transform, 0.5f);
            }
        }

        void OnBtsChanged(BtsPhase phase, float progress)
        {
            var prev = _uiPhase;
            _uiPhase = phase;
            if (!IsReady) return;
            if (phase == BtsPhase.BossWarning && prev == BtsPhase.Wave)
            {
                if (_voices.TryThrottle("bts_warn", 1f)) Play2D("bts_warning");
                if (_arenaKey == null) _mixerCtl.SetPhase(AudioPhase.BtsApproach, 2f);
            }
            else if (phase == BtsPhase.Wave && prev == BtsPhase.BossWarning)
            {
                // Окно закрылось без босса — нейтральный маркер конца волны (§5.8)
                Play2D("bts_wave_end");
                if (_arenaKey == null) _mixerCtl.SetPhase(AudioPhase.City, 2f);
            }
        }

        void OnHealthChanged(float current, float max)
        {
            _heroHpFrac = max > 0f ? current / max : 1f;
        }

        void OnRunStarted()
        {
            _runActive = true;
            _heroHpFrac = 1f;
            _mixerCtl.ClearDeathRamps();
            _mixerCtl.SetPhase(AudioPhase.City, 1f);
        }

        void OnRunEnded(float seconds)
        {
            _runActive = false;
            _streams.StopAll();
        }

        void OnPauseChanged(bool paused)
        {
            if (paused)
            {
                _mixerCtl.SetPhase(AudioPhase.Paused);
                if (_streams != null) _streams.SetPaused(true);
                Play2D("ui_pause_on");
            }
            else
            {
                if (_streams != null) _streams.SetPaused(false);
                RefreshPhaseSnapshot();
                Play2D("ui_pause_off");
            }
        }

        void RefreshPhaseSnapshot()
        {
            if (_arenaKey != null)
            {
                string snap = MixerController.ArenaSnapshotName(_arenaKey);
                if (snap != null) { _mixerCtl.TransitionTo(snap, 0.3f); return; }
            }
            _mixerCtl.SetPhase(AudioPhase.City, 0.3f);
        }

        void OnApplicationPause(bool paused)
        {
            // §6.2: сворачивание — полная тишина и ноль CPU на DSP
            AudioListener.pause = paused;
            if (!paused) RefreshPhaseSnapshot();
        }

        // ---------------------------------------------------------------
        // Публичные хуки для анимаций и модуля разрушений
        // ---------------------------------------------------------------

        /// <summary>Шаг зомби из Animation Event на клипах ходьбы (троттлинг 90 мс суммарно).</summary>
        public void PlayStep(IZombieTarget z)
        {
            if (!IsReady || z == null) return;
            if (!_voices.TryThrottle("steps", 0.09f)) return;
            Play(StepSoundId(z.Kind), z.Position, 1f);
        }

        static string StepSoundId(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return "step_fatty";
                case ZombieKind.Crawler: return "step_crawler";
                case ZombieKind.Jumper: return "step_jumper";
                case ZombieKind.Giant: return "step_giant";
                default: return "step_normal";
            }
        }

        static string MoanSoundId(ZombieKind kind)
        {
            switch (kind)
            {
                case ZombieKind.Fatty: return "moan_fatty";
                case ZombieKind.Crawler: return "moan_crawler";
                case ZombieKind.Jumper: return "moan_jumper";
                case ZombieKind.Sleeper: return "moan_sleeper";
                case ZombieKind.Thrower: return "moan_thrower";
                case ZombieKind.Honker: return "moan_honker";
                case ZombieKind.Giant: return "moan_giant";
                default: return "moan_normal";
            }
        }

        // Разрушения (Destruction — инстансные события; сцена/модуль зовёт эти методы)
        public void PlayWeaponFly() { Play2D("ui_weapon_fly"); }
        public void PlayColumnHit(Vector3 pos) { Play("hit_column", pos); }
        public void PlayLockHit(Vector3 pos) { Play("hit_lock", pos); }
        public void PlayColumnCollapse(Vector3 pos) { Play("column_collapse", pos); }
        public void PlayGateFall(Vector3 pos) { Play("gate_lock_break", pos); Schedule(0.25f, "gate_fall", pos, 1f, VoiceManager.CategoryGeneral); }
        public void PlayGateRise(Vector3 pos) { Play("gate_rise", pos); }

        // ---------------------------------------------------------------
        // Кадровое обслуживание: расписание, планировщики, сердцебиение
        // ---------------------------------------------------------------

        void Update()
        {
            if (!IsReady) return;
            _voices.Tick();
            ProcessScheduled();
            if (!_runActive) return;
            MoanSchedulerTick();
            AmbientTick();
            HeartbeatTick();
        }

        void ProcessScheduled()
        {
            float now = Time.time;
            for (int i = _scheduled.Count - 1; i >= 0; i--)
            {
                if (_scheduled[i].At > now) continue;
                var sc = _scheduled[i];
                _scheduled.RemoveAt(i);
                var def = _bank.Get(sc.Id);
                if (def != null && def.Clip != null)
                    _voices.Play(def, sc.Pos, sc.VolMul, sc.Category);
            }
        }

        void MoanSchedulerTick()
        {
            _moanTimer -= Time.deltaTime;
            if (_moanTimer > 0f) return;
            _moanTimer = 0.7f;
            if (ZombieProvider == null) return;
            var alive = ZombieProvider();
            if (alive == null || alive.Count == 0) return;
            Vector3 lp = ListenerPos();
            // До 2 ближайших живых зомби без боссов/Гиганта (у них голоса событийные)
            IZombieTarget first = null, second = null;
            float d1 = float.MaxValue, d2 = float.MaxValue;
            for (int i = 0; i < alive.Count; i++)
            {
                var z = alive[i];
                if (z == null || !z.IsAlive || z.IsBossLike) continue;
                float d = (z.Position - lp).sqrMagnitude;
                if (d < d1) { second = first; d2 = d1; first = z; d1 = d; }
                else if (d < d2) { second = z; d2 = d; }
            }
            if (first != null) Play(MoanSoundId(first.Kind), first.Position);
            if (second != null) Play(MoanSoundId(second.Kind), second.Position);
        }

        void AmbientTick()
        {
            // Ветер: сегменты 3 с с кроссфейдом на двух источниках по очереди
            _windTimer -= Time.deltaTime;
            if (_windTimer <= 0f)
            {
                _windTimer = 2.8f + UnityEngine.Random.Range(0f, 0.8f);
                var def = _bank.Get("amb_wind");
                if (def != null && def.Clip != null)
                {
                    var src = _ambFlip ? _srcAmbA : _srcAmbB;
                    _ambFlip = !_ambFlip;
                    float phaseMul = _uiPhase == BtsPhase.BossWarning ? 0.6f
                        : _uiPhase == BtsPhase.BossActive ? 0.5f : 1f;
                    src.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
                    src.PlayOneShot(def.Clip, def.BaseVol * phaseMul);
                }
            }
            // Городские призвуки 6–14 с (только улица)
            _incidentalTimer -= Time.deltaTime;
            if (_incidentalTimer <= 0f)
            {
                _incidentalTimer = UnityEngine.Random.Range(6f, 14f);
                if (_arenaKey == null)
                {
                    string id = UnityEngine.Random.value < 0.5f ? "amb_rumble" : "amb_sign_creak";
                    Play(id, ListenerPos() + new Vector3(UnityEngine.Random.Range(-8f, 8f), 2f, -25f));
                }
            }
            // Гул толпы: громкость растёт с числом живых зомби (§7.1)
            if (_srcCrowd.clip != null)
            {
                int aliveCount = 0;
                if (ZombieProvider != null)
                {
                    var alive = ZombieProvider();
                    if (alive != null) aliveCount = alive.Count;
                }
                float mul = Mathf.Min(2f, 1f + 0.1f * Mathf.Max(0, aliveCount - 6));
                float target = _uiPhase == BtsPhase.BossActive ? 0f : 0.5f * mul;
                _srcCrowd.volume = Mathf.MoveTowards(_srcCrowd.volume, target, Time.deltaTime * 0.2f);
                if (target > 0.01f && !_srcCrowd.isPlaying) _srcCrowd.Play();
                if (target <= 0.01f && _srcCrowd.isPlaying) _srcCrowd.Stop();
            }
            // Слой арены: периодические призвуки по локации
            if (_arenaKey != null)
            {
                _arenaFxTimer -= Time.deltaTime;
                if (_arenaFxTimer <= 0f)
                {
                    string id; float interval;
                    ArenaFx(_arenaKey, out id, out interval);
                    _arenaFxTimer = interval * UnityEngine.Random.Range(0.8f, 1.3f);
                    if (id != null) Play(id, ListenerPos(), 1f);
                }
            }
        }

        static void ArenaFx(string arenaKey, out string id, out float interval)
        {
            switch (arenaKey)
            {
                case "Dancer": id = "amb_dancer_seg"; interval = 2.4f; break;
                case "Hammer": id = "amb_crane_creak"; interval = 11f; break;
                case "Sower": id = "amb_drip"; interval = 3.5f; break;
                case "Kombat":
                case "Combat": id = "amb_vent"; interval = 4f; break;
                case "Razdelshchik":
                case "Butcher": id = "amb_drip"; interval = 4.5f; break;
                case "Fazan":
                case "Electrician": id = "amb_hum50"; interval = 3f; break;
                case "Glavvrach":
                case "Surgeon": id = "amb_monitor"; interval = 1.2f; break;
                default: id = null; interval = 5f; break;
            }
        }

        void HeartbeatTick()
        {
            _heartbeatTimer -= Time.deltaTime;
            if (_heartbeatTimer > 0f) return;
            _heartbeatTimer = 0.2f;
            bool low = _runActive && _heroHpFrac < 0.30f && _heroHpFrac > 0f;
            if (low && _srcHeartbeat.clip != null)
            {
                _srcHeartbeat.volume = _heroHpFrac < 0.15f ? 0.35f : 0.25f;
                _srcHeartbeat.pitch = _heroHpFrac < 0.15f ? 1.29f : 1f; // 1.1 с → 0.85 с
                if (!_srcHeartbeat.isPlaying) _srcHeartbeat.Play();
            }
            else if (_srcHeartbeat.isPlaying) _srcHeartbeat.Stop();
        }
    }
}
