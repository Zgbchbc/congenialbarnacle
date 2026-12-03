using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace LastFrontier.Audio
{
    /// <summary>
    /// Пул голосов и приоритеты P0–P3 (unity-sound.md §3, sound-design-spec §0.4).
    /// 28 предсозданных AudioSource, логический кап 24 одновременных голоса
    /// (вместе с выделенными источниками директора — через ExternalVoiceCounter).
    /// Отсечение при переполнении: старейший P3 → тишайший P2 → P2/P3 не играет;
    /// P0/P1 не отсекаются никогда. Дистанция — формулы исходной спеки §0.4:
    /// vol *= clamp(1.15 − dist/30, 0.15, 1), lowpass 18 кГц → 2.5 кГц.
    /// </summary>
    public sealed class VoiceManager
    {
        public const int MaxVoices = 24;
        const int PoolSize = 28;
        const float MaxDistance = 32f;

        /// <summary>Категории со своими капами поверх общего (выстрелы помощников ≤ 4 голосов).</summary>
        public const int CategoryGeneral = 0;
        public const int CategoryHelperShot = 1;
        const int HelperShotCap = 4;

        sealed class Voice
        {
            public AudioSource Src;
            public AudioLowPassFilter Filter;
            public bool Active;
            public SoundPriority Priority;
            public float Volume;      // фактическая громкость при старте (для «тишайший P2»)
            public float BaseVolume;  // громкость без дистанционного множителя (для трекинга)
            public float StartTime;
            public int Category;
            public bool TrackDistance;
        }

        readonly List<Voice> _voices = new List<Voice>(PoolSize);
        readonly Dictionary<string, float> _throttleUntil = new Dictionary<string, float>();
        readonly AnimationCurve _rolloffCurve;
        Transform _listener;
        int _trackCursor;

        /// <summary>Активные выделенные источники директора (лупы/фон/UI): учитываются в общем капе 24.</summary>
        public Func<int> ExternalVoiceCounter;

        public VoiceManager(Transform parent, IDictionary<SoundBus, AudioMixerGroup> groups)
        {
            _rolloffCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(2f / MaxDistance, 1f),
                new Keyframe(0.5f, 0.73f),
                new Keyframe(1f, 0.15f));
            var listenerObj = UnityEngine.Object.FindObjectOfType<AudioListener>();
            _listener = listenerObj != null ? listenerObj.transform : null;

            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Voice_" + i);
                go.transform.SetParent(parent, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.dopplerLevel = 0f;
                src.rolloffMode = AudioRolloffMode.Custom;
                src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, _rolloffCurve);
                src.minDistance = 2f;
                src.maxDistance = MaxDistance;
                var filter = go.AddComponent<AudioLowPassFilter>();
                filter.lowpassResonanceQ = 0.8f;
                _voices.Add(new Voice { Src = src, Filter = filter });
            }
            Groups = groups;
        }

        IDictionary<SoundBus, AudioMixerGroup> Groups { get; set; }

        public void SetGroups(IDictionary<SoundBus, AudioMixerGroup> groups) { Groups = groups; }

        public int ActiveCount
        {
            get
            {
                int n = ExternalVoiceCounter != null ? ExternalVoiceCounter() : 0;
                for (int i = 0; i < _voices.Count; i++) if (_voices[i].Active) n++;
                return n;
            }
        }

        /// <summary>Троттлинг по ключу: true, если звук можно играть сейчас (и момент зафиксирован).</summary>
        public bool TryThrottle(string key, float intervalSec)
        {
            if (intervalSec <= 0f || string.IsNullOrEmpty(key)) return true;
            float until;
            if (_throttleUntil.TryGetValue(key, out until) && Time.time < until) return false;
            _throttleUntil[key] = Time.time + intervalSec;
            return true;
        }

        static float DistanceVolume(float dist)
        {
            return Mathf.Clamp(1.15f - dist / 30f, 0.15f, 1f);
        }

        static float DistanceCutoff(float dist)
        {
            return Mathf.Lerp(18000f, 2500f, Mathf.Clamp01(dist / 30f));
        }

        float ListenerDistance(Vector3 pos)
        {
            if (_listener == null)
            {
                var l = UnityEngine.Object.FindObjectOfType<AudioListener>();
                if (l != null) _listener = l.transform;
                else return 0f;
            }
            // Дистанция источника — его z-расстояние до слушателя/героя (спека §0.4)
            return Mathf.Abs(_listener.position.z - pos.z) + Mathf.Abs(_listener.position.x - pos.x) * 0.5f;
        }

        /// <summary>
        /// Играть клип определения в точке мира. Возвращает false, если звук отсечён
        /// капом/приоритетами (P0/P1 при полном капе P0/P1 всё равно играют — пул 28 > капа 24).
        /// </summary>
        public bool Play(SoundDef def, Vector3 pos, float volMul, int category, bool flat = false)
        {
            if (def == null || def.Clip == null) return false;
            if (category == CategoryHelperShot && CountCategory(CategoryHelperShot) >= HelperShotCap) return false;

            Voice v = Acquire(def.Priority);
            if (v == null) return false;

            float blend = flat ? 0f : def.SpatialBlend;
            float dist = blend > 0.01f ? ListenerDistance(pos) : 0f;
            float baseVol = def.BaseVol * volMul;
            float vol = baseVol * (blend > 0.01f ? DistanceVolume(dist) : 1f);

            var src = v.Src;
            src.transform.position = pos;
            src.clip = def.Clip;
            src.volume = vol;
            src.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
            src.priority = def.UnityPriority;
            src.spatialBlend = blend;
            AudioMixerGroup group;
            src.outputAudioMixerGroup = Groups != null && Groups.TryGetValue(def.Bus, out group) ? group : null;
            v.Filter.cutoffFrequency = DistanceCutoff(dist);
            src.time = def.Clip.length > 0.3f && def.SpatialBlend > 0.01f
                ? UnityEngine.Random.Range(0f, def.Clip.length * 0.25f) : 0f;
            src.Play();

            v.Active = true;
            v.Priority = def.Priority;
            v.Volume = vol;
            v.BaseVolume = baseVol;
            v.StartTime = Time.time;
            v.Category = category;
            v.TrackDistance = def.TrackDistance;
            return true;
        }

        int CountCategory(int category)
        {
            int n = 0;
            for (int i = 0; i < _voices.Count; i++)
                if (_voices[i].Active && _voices[i].Category == category) n++;
            return n;
        }

        Voice Acquire(SoundPriority incoming)
        {
            // Кап не достигнут — свободный источник из пула
            if (ActiveCount < MaxVoices)
            {
                for (int i = 0; i < _voices.Count; i++)
                    if (!_voices[i].Active) return _voices[i];
                return null; // все 28 заняты физически при капе за счёт выделенных — редкий край
            }

            // Переполнение капа: старейший P3
            Voice victim = null;
            for (int i = 0; i < _voices.Count; i++)
            {
                var v = _voices[i];
                if (v.Active && v.Priority == SoundPriority.P3 &&
                    (victim == null || v.StartTime < victim.StartTime)) victim = v;
            }
            // Затем тишайший P2
            if (victim == null)
            {
                for (int i = 0; i < _voices.Count; i++)
                {
                    var v = _voices[i];
                    if (v.Active && v.Priority == SoundPriority.P2 &&
                        (victim == null || v.Volume < victim.Volume)) victim = v;
                }
            }
            if (victim != null)
            {
                victim.Src.Stop();
                victim.Active = false;
                return victim;
            }
            // Всё занято P0/P1: новый P2/P3 не играет; P0/P1 — играет сверх капа,
            // если в пуле физически остался свободный источник (28 > 24)
            if (incoming == SoundPriority.P2 || incoming == SoundPriority.P3) return null;
            for (int i = 0; i < _voices.Count; i++)
                if (!_voices[i].Active) return _voices[i];
            return null;
        }

        /// <summary>Пакетное обслуживание раз в кадр: возврат закончившихся, трекинг дистанции (round-robin ≤8).</summary>
        public void Tick()
        {
            for (int i = 0; i < _voices.Count; i++)
            {
                var v = _voices[i];
                if (v.Active && !v.Src.isPlaying)
                {
                    v.Active = false;
                    v.Src.clip = null;
                }
            }
            int checkedCount = 0;
            for (int n = 0; n < _voices.Count && checkedCount < 8; n++)
            {
                _trackCursor = (_trackCursor + 1) % _voices.Count;
                var v = _voices[_trackCursor];
                if (!v.Active || !v.TrackDistance) continue;
                checkedCount++;
                float dist = ListenerDistance(v.Src.transform.position);
                v.Src.volume = v.BaseVolume * DistanceVolume(dist);
                v.Filter.cutoffFrequency = DistanceCutoff(dist);
            }
        }

        public void StopAll()
        {
            for (int i = 0; i < _voices.Count; i++)
            {
                _voices[i].Src.Stop();
                _voices[i].Active = false;
            }
        }
    }
}
