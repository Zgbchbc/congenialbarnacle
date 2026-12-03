using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace LastFrontier.Audio
{
    /// <summary>
    /// Потоковый генератор (unity-sound.md §1.1, способ B): непрерывные звуки, чья
    /// длительность и параметры меняются на лету. Тот же набор примитивов, что и
    /// выпечка, но с состоянием между вызовами PCM-колбэка.
    /// </summary>
    public interface IStreamGenerator
    {
        /// <summary>Заполнить буфер (моно или интерлив по каналам) следующими сэмплами.</summary>
        void Read(float[] data, int channels);
        /// <summary>Параметр 0..1 (заряд «Иглы» и т.п.).</summary>
        void SetParam(float v);
        void Reset();
    }

    /// <summary>База генератора: детерминированный шум (LCG) и общие поля состояния.</summary>
    public abstract class StreamGeneratorBase : IStreamGenerator
    {
        protected const int SampleRate = 22050;
        uint _lcg = 123456789u;
        protected float Param;

        protected float NextNoise()
        {
            _lcg = _lcg * 1664525u + 1013904223u;
            return ((_lcg >> 9) & 0x7FFFFF) / 8388608f - 1f;
        }

        public void SetParam(float v) { Param = Mathf.Clamp01(v); }
        public virtual void Reset() { Param = 0f; }
        public abstract void Read(float[] data, int channels);

        protected static void Write(float[] data, int i, int channels, float s)
        {
            int baseIdx = i * channels;
            for (int c = 0; c < channels; c++) data[baseIdx + c] = s;
        }
    }

    /// <summary>«Игла» (§1.16): saw 1800 Гц + FM{2600, 90} + шум HP; несущая и индекс растут с зарядом линии.</summary>
    public sealed class IglaGenerator : StreamGeneratorBase
    {
        double _phaseSaw, _phaseCarrier, _phaseMod;
        Biquad _hp = Biquad.Create(FilterType.Highpass, SampleRate, 6000f, 0.7f);

        public override void Reset()
        {
            base.Reset();
            _phaseSaw = _phaseCarrier = _phaseMod = 0;
            _hp.Reset();
        }

        public override void Read(float[] data, int channels)
        {
            int frames = data.Length / channels;
            float freqMul = 1f + 0.12f * Param;
            double idx = 2.0 + 1.5 * Param;
            for (int i = 0; i < frames; i++)
            {
                _phaseSaw += 1800.0 * freqMul / SampleRate;
                double p = _phaseSaw - Math.Floor(_phaseSaw);
                float saw = (float)(2.0 * p - 1.0) * 0.4f;
                _phaseMod += 90.0 / SampleRate;
                _phaseCarrier += 2600.0 / SampleRate;
                float fm = (float)Math.Sin(2.0 * Math.PI * _phaseCarrier +
                                           idx * Math.Sin(2.0 * Math.PI * _phaseMod)) * 0.35f;
                float noise = _hp.Process(NextNoise()) * 0.12f;
                Write(data, i, channels, (saw + fm + noise) * 0.55f);
            }
        }
    }

    /// <summary>«Факел» (§1.7): розовый шум LP 900 — струя; плюс тихое шипение баллонов BP 5000.</summary>
    public sealed class FakelGenerator : StreamGeneratorBase
    {
        Biquad _lp = Biquad.Create(FilterType.Lowpass, SampleRate, 900f, 0.7f);
        Biquad _bp = Biquad.Create(FilterType.Bandpass, SampleRate, 5000f, 1.5f);
        double _b0, _b1, _b2, _b3, _b4, _b5, _b6;
        float _flicker;

        public override void Reset()
        {
            base.Reset();
            _lp.Reset(); _bp.Reset();
            _b0 = _b1 = _b2 = _b3 = _b4 = _b5 = _b6 = 0;
        }

        float NextPink()
        {
            double w = NextNoise();
            _b0 = 0.99886 * _b0 + w * 0.0555179;
            _b1 = 0.99332 * _b1 + w * 0.0750759;
            _b2 = 0.96900 * _b2 + w * 0.1538520;
            _b3 = 0.86650 * _b3 + w * 0.3104856;
            _b4 = 0.55000 * _b4 + w * 0.5329522;
            _b5 = -0.7616 * _b5 - w * 0.0168980;
            double pink = _b0 + _b1 + _b2 + _b3 + _b4 + _b5 + _b6 + w * 0.5362;
            _b6 = w * 0.115926;
            return (float)(pink * 0.11);
        }

        public override void Read(float[] data, int channels)
        {
            int frames = data.Length / channels;
            for (int i = 0; i < frames; i++)
            {
                // Медленное «дыхание» струи
                _flicker += (NextNoise() * 0.5f - _flicker) * 0.002f;
                float jet = _lp.Process(NextPink()) * (1.6f + _flicker);
                float hiss = _bp.Process(NextNoise()) * 0.05f;
                Write(data, i, channels, (jet + hiss) * 0.6f);
            }
        }
    }

    /// <summary>«Ржавчина» (§1.17): белый шум BP 3500 с модуляцией пульверизатора 22 Гц + редкие «бульки».</summary>
    public sealed class RustGenerator : StreamGeneratorBase
    {
        Biquad _bp = Biquad.Create(FilterType.Bandpass, SampleRate, 3500f, 1f);
        double _phase;
        int _blipCountdown = 11025;

        public override void Reset()
        {
            base.Reset();
            _bp.Reset();
            _phase = 0;
        }

        public override void Read(float[] data, int channels)
        {
            int frames = data.Length / channels;
            for (int i = 0; i < frames; i++)
            {
                _phase += 22.0 / SampleRate;
                float am = 0.55f + 0.45f * (float)Math.Sin(2.0 * Math.PI * _phase);
                float s = _bp.Process(NextNoise()) * am * 0.7f;
                if (--_blipCountdown <= 0)
                {
                    _blipCountdown = 8000 + (int)(Math.Abs(NextNoise()) * 8000f);
                    s += 0.25f; // короткий «бульк» — импульс, сгладится фильтром источника
                }
                Write(data, i, channels, s);
            }
        }
    }

    /// <summary>Дуги Фазана (§5.6): белый шум HP с AM 60 Гц и случайными импульсами треска.</summary>
    public sealed class ArcGenerator : StreamGeneratorBase
    {
        Biquad _hp = Biquad.Create(FilterType.Highpass, SampleRate, 3200f, 0.7f);
        double _phase;
        int _crackle = 400;

        public override void Reset()
        {
            base.Reset();
            _hp.Reset();
            _phase = 0;
        }

        public override void Read(float[] data, int channels)
        {
            int frames = data.Length / channels;
            for (int i = 0; i < frames; i++)
            {
                _phase += 60.0 / SampleRate;
                float am = 0.35f + 0.65f * Math.Abs((float)Math.Sin(2.0 * Math.PI * _phase));
                float s = _hp.Process(NextNoise()) * am * 0.55f;
                if (--_crackle <= 0)
                {
                    _crackle = 200 + (int)(Math.Abs(NextNoise()) * 3000f);
                    s += NextNoise() * 0.5f;
                }
                Write(data, i, channels, s);
            }
        }
    }

    /// <summary>
    /// Каналы потоковых клипов: AudioClip.Create(stream=true) + выделенные источники.
    /// Старт/стоп — с attack/release из рецептов (фейд громкости), позиция следует за якорем.
    /// Канал живёт, пока его «освежают» Refresh (выстрелы непрерывных стволов) или не придёт StopStream.
    /// </summary>
    public sealed class StreamChannels : MonoBehaviour
    {
        const int MaxChannels = 6;
        const float RefreshTimeout = 0.35f;

        sealed class Channel
        {
            public string Id;
            public AudioSource Src;
            public IStreamGenerator Gen;
            public Transform Anchor;
            public AudioClip.PCMReaderCallback Reader; // держим делегат живым на время жизни клипа
            public float BaseVol;
            public float Fade;
            public float TargetFade;
            public float ExpireAt;
            public bool Free = true;
        }

        readonly List<Channel> _channels = new List<Channel>(MaxChannels);
        IDictionary<SoundBus, AudioMixerGroup> _groups;

        public void Init(IDictionary<SoundBus, AudioMixerGroup> groups)
        {
            _groups = groups;
            for (int i = 0; i < MaxChannels; i++)
            {
                var go = new GameObject("Stream_" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = true;
                src.dopplerLevel = 0f;
                src.spatialBlend = 0.25f;
                _channels.Add(new Channel { Src = src });
            }
        }

        public int SoundingCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _channels.Count; i++)
                    if (!_channels[i].Free && _channels[i].Fade > 0.02f) n++;
                return n;
            }
        }

        public static IStreamGenerator CreateGenerator(string streamId)
        {
            switch (streamId)
            {
                case "igla": return new IglaGenerator();
                case "fakel": return new FakelGenerator();
                case "rust": return new RustGenerator();
                case "arc": return new ArcGenerator();
                default: return null;
            }
        }

        /// <summary>Запустить или освежить поток. streamId — ключ генератора: igla/fakel/rust/arc.</summary>
        public bool StartStream(string channelKey, string streamId, Transform anchor,
                                SoundBus bus, float baseVol, float spatialBlend)
        {
            Channel ch = Find(channelKey);
            if (ch == null)
            {
                for (int i = 0; i < _channels.Count; i++)
                    if (_channels[i].Free) { ch = _channels[i]; break; }
                if (ch == null) return false;
                var gen = CreateGenerator(streamId);
                if (gen == null) return false;
                ch.Gen = gen;
                ch.Id = channelKey;
                ch.Free = false;
                ch.Reader = data => gen.Read(data, 1);
                // В Unity 2022.3 PCMSetPositionCallback принимает только устаревшая
                // перегрузка с параметром _3D (false = не 3D, spatialBlend задаётся на источнике).
                var clip = AudioClip.Create("stream_" + streamId, StreamGeneratorBaseSampleRate,
                                            1, StreamGeneratorBaseSampleRate, false, true, ch.Reader, OnSetPosition);
                ch.Src.clip = clip;
                AudioMixerGroup group;
                ch.Src.outputAudioMixerGroup = _groups != null && _groups.TryGetValue(bus, out group) ? group : null;
                ch.Src.spatialBlend = spatialBlend;
                ch.Src.Play();
            }
            ch.Anchor = anchor;
            ch.BaseVol = baseVol;
            ch.TargetFade = 1f;
            ch.ExpireAt = Time.time + RefreshTimeout;
            return true;
        }

        const int StreamGeneratorBaseSampleRate = 22050;

        static void OnSetPosition(int position) { }

        public void SetParam(string channelKey, float v)
        {
            var ch = Find(channelKey);
            if (ch != null && ch.Gen != null) ch.Gen.SetParam(v);
        }

        public void StopStream(string channelKey)
        {
            var ch = Find(channelKey);
            if (ch != null) ch.TargetFade = 0f;
        }

        public void StopAll()
        {
            for (int i = 0; i < _channels.Count; i++)
            {
                _channels[i].TargetFade = 0f;
                _channels[i].ExpireAt = 0f;
            }
        }

        /// <summary>Пауза игры/сворачивание: источники мира на паузу, UI-канал директора не трогаем (§6.2).</summary>
        public void SetPaused(bool paused)
        {
            for (int i = 0; i < _channels.Count; i++)
            {
                var ch = _channels[i];
                if (ch.Free) continue;
                if (paused) ch.Src.Pause();
                else if (ch.Fade > 0f) ch.Src.UnPause();
            }
        }

        Channel Find(string key)
        {
            for (int i = 0; i < _channels.Count; i++)
                if (!_channels[i].Free && _channels[i].Id == key) return _channels[i];
            return null;
        }

        void Update()
        {
            for (int i = 0; i < _channels.Count; i++)
            {
                var ch = _channels[i];
                if (ch.Free) continue;
                if (Time.time > ch.ExpireAt) ch.TargetFade = 0f;
                float rate = ch.TargetFade > ch.Fade ? 30f : 7f; // attack ~0.03 с, release ~0.15 с
                ch.Fade = Mathf.MoveTowards(ch.Fade, ch.TargetFade, rate * Time.deltaTime);
                ch.Src.volume = ch.BaseVol * ch.Fade;
                if (ch.Anchor != null) ch.Src.transform.position = ch.Anchor.position;
                if (ch.Fade <= 0f && ch.TargetFade <= 0f)
                {
                    ch.Src.Stop();
                    if (ch.Src.clip != null) Destroy(ch.Src.clip);
                    ch.Src.clip = null;
                    ch.Gen = null;
                    ch.Reader = null;
                    ch.Free = true;
                }
            }
        }

        void OnDisable() { StopAll(); }
    }
}
