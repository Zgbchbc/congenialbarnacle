using System;

namespace LastFrontier.Audio
{
    /// <summary>
    /// Чистые PCM-рендереры примитивов синтеза из sound-design-spec.md §0.3.
    /// Никакого UnityEngine: выпечка клипов юнит-тестируема вне сцены
    /// (unity-sound.md §1.3). Все функции СМЕШИВАЮТ (additive) в dst с заданного
    /// смещения offset — составной звук собирается слоями в один буфер.
    /// Детерминированность: все случайности — от явного seed.
    /// </summary>
    public enum NoiseKind { White, Pink, Brown }
    public enum OscType { Sine, Square, Sawtooth, Triangle }
    public enum FilterType { Lowpass, Highpass, Bandpass }

    /// <summary>ADSR-подобная огибающая: атака → экспоненциальный спад к sustain → release в конце.</summary>
    public struct SynthEnv
    {
        public float Attack;    // с до пика
        public float Sustain;   // 0..1 — уровень после спада
        public float DecayTau;  // с — постоянная времени спада к sustain
        public float Release;   // с — финальный фейд в конце длительности (антиклик)

        public SynthEnv(float attack, float sustain, float decayTau, float release)
        {
            Attack = attack; Sustain = sustain; DecayTau = decayTau; Release = release;
        }

        /// <summary>Ударная огибающая: быстрый взлёт, экспоненциальный спад в ноль.</summary>
        public static SynthEnv Perc(float tau, float attack = 0.002f)
        {
            return new SynthEnv(attack, 0f, tau, 0.005f);
        }

        /// <summary>Устойчивая огибающая для голосов/фонов: спад к sustain-уровню.</summary>
        public static SynthEnv Pad(float attack, float sustain, float tau, float release)
        {
            return new SynthEnv(attack, sustain, tau, release);
        }

        public float Eval(float t, float dur)
        {
            float v;
            if (Attack > 0f && t < Attack) v = t / Attack;
            else if (DecayTau > 0f)
            {
                float x = (t - Attack) / DecayTau;
                v = Sustain + (1f - Sustain) * (float)Math.Exp(-x);
            }
            else v = 1f;
            if (Release > 0f)
            {
                float remain = dur - t;
                if (remain < Release) v *= Math.Max(0f, remain / Release);
            }
            return v;
        }
    }

    /// <summary>Биквад RBJ (unity-sound.md §1.3): используется и в выпечке, и в потоковых генераторах.</summary>
    public struct Biquad
    {
        float _b0, _b1, _b2, _a1, _a2;
        float _x1, _x2, _y1, _y2;

        public static Biquad Create(FilterType type, int sampleRate, float freq, float q)
        {
            var b = new Biquad();
            b.Set(type, sampleRate, freq, q);
            return b;
        }

        public void Set(FilterType type, int sampleRate, float freq, float q)
        {
            if (freq < 10f) freq = 10f;
            float maxF = sampleRate * 0.49f;
            if (freq > maxF) freq = maxF;
            if (q < 0.1f) q = 0.1f;
            double w = 2.0 * Math.PI * freq / sampleRate;
            double alpha = Math.Sin(w) / (2.0 * q);
            double cos = Math.Cos(w);
            double a0;
            switch (type)
            {
                case FilterType.Lowpass:
                    _b0 = (float)((1.0 - cos) * 0.5); _b1 = (float)(1.0 - cos); _b2 = _b0;
                    a0 = 1.0 + alpha; _a1 = (float)(-2.0 * cos); _a2 = (float)(1.0 - alpha);
                    break;
                case FilterType.Highpass:
                    _b0 = (float)((1.0 + cos) * 0.5); _b1 = (float)(-(1.0 + cos)); _b2 = _b0;
                    a0 = 1.0 + alpha; _a1 = (float)(-2.0 * cos); _a2 = (float)(1.0 - alpha);
                    break;
                default: // Bandpass, constant 0 dB peak gain
                    _b0 = (float)alpha; _b1 = 0f; _b2 = (float)(-alpha);
                    a0 = 1.0 + alpha; _a1 = (float)(-2.0 * cos); _a2 = (float)(1.0 - alpha);
                    break;
            }
            double inv = 1.0 / a0;
            _b0 = (float)(_b0 * inv); _b1 = (float)(_b1 * inv); _b2 = (float)(_b2 * inv);
            _a1 = (float)(_a1 * inv); _a2 = (float)(_a2 * inv);
        }

        public float Process(float x)
        {
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }

        public void Reset() { _x1 = _x2 = _y1 = _y2 = 0f; }
    }

    public static class Synth
    {
        /// <summary>Шумовой буфер-сырьё (§0.2 исходной спеки): создаётся один раз, переиспользуется всеми рецептами.</summary>
        public static float[] NoiseBuffer(NoiseKind kind, float seconds, int sampleRate, int seed)
        {
            int n = Math.Max(1, (int)(seconds * sampleRate));
            var buf = new float[n];
            var rnd = new Random(seed);
            switch (kind)
            {
                case NoiseKind.White:
                    for (int i = 0; i < n; i++) buf[i] = (float)(rnd.NextDouble() * 2.0 - 1.0);
                    break;
                case NoiseKind.Pink:
                    // Фильтр Полсена (как в WebAudio-рецепте исходной спеки)
                    double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
                    for (int i = 0; i < n; i++)
                    {
                        double w = rnd.NextDouble() * 2.0 - 1.0;
                        b0 = 0.99886 * b0 + w * 0.0555179;
                        b1 = 0.99332 * b1 + w * 0.0750759;
                        b2 = 0.96900 * b2 + w * 0.1538520;
                        b3 = 0.86650 * b3 + w * 0.3104856;
                        b4 = 0.55000 * b4 + w * 0.5329522;
                        b5 = -0.7616 * b5 - w * 0.0168980;
                        double pink = b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362;
                        b6 = w * 0.115926;
                        buf[i] = (float)(pink * 0.11);
                    }
                    break;
                default: // Brown
                    double last = 0;
                    for (int i = 0; i < n; i++)
                    {
                        double w = rnd.NextDouble() * 2.0 - 1.0;
                        last = (last + 0.02 * w) / 1.02;
                        buf[i] = (float)(last * 3.5);
                    }
                    break;
            }
            return buf;
        }

        static float OscSample(OscType type, double phase)
        {
            double p = phase - Math.Floor(phase);
            switch (type)
            {
                case OscType.Sine: return (float)Math.Sin(2.0 * Math.PI * p);
                case OscType.Square: return p < 0.5 ? 1f : -1f;
                case OscType.Sawtooth: return (float)(2.0 * p - 1.0);
                default: return (float)(p < 0.5 ? 4.0 * p - 1.0 : 3.0 - 4.0 * p); // Triangle
            }
        }

        /// <summary>tone: осциллятор + огибающая + экспоненциальный глисс f0→f1. Опционально вибрато и AM.</summary>
        public static void Tone(float[] dst, int offset, int sr, OscType type,
                                float f0, float f1, float dur, SynthEnv env, float vol,
                                float vibratoHz = 0f, float vibratoDepth = 0f,
                                float amHz = 0f, float amDepth = 0f)
        {
            int len = (int)(dur * sr);
            double phase = 0;
            double ratio = f1 > 0f && f0 > 0f ? f1 / f0 : 1.0;
            for (int i = 0; i < len; i++)
            {
                int idx = offset + i;
                if (idx >= dst.Length) break;
                float t = i / (float)sr;
                double f = f0 * Math.Pow(ratio, dur > 0f ? t / dur : 0f);
                if (vibratoHz > 0f) f *= 1.0 + vibratoDepth * Math.Sin(2.0 * Math.PI * vibratoHz * t);
                phase += f / sr;
                float s = OscSample(type, phase);
                if (amHz > 0f) s *= 1f - amDepth * 0.5f * (1f + (float)Math.Sin(2.0 * Math.PI * amHz * t));
                dst[idx] += s * env.Eval(t, dur) * vol;
            }
        }

        /// <summary>noise: буфер-сырьё + биквад со свипом частоты f0→f1 (экспоненциально), опциональная AM (треск разрядов).</summary>
        public static void Noise(float[] dst, int offset, int sr, float[] buf, FilterType filter,
                                 float f0, float f1, float q, float dur, SynthEnv env, float vol,
                                 int seed = 1, float amHz = 0f, float amDepth = 0f, float rate = 1f)
        {
            if (buf == null || buf.Length == 0) return;
            int len = (int)(dur * sr);
            var rnd = new Random(seed);
            double pos = rnd.NextDouble() * (buf.Length - 1);
            var bq = Biquad.Create(filter, sr, f0, q);
            double ratio = f1 > 0f && f0 > 0f ? f1 / f0 : 1.0;
            for (int i = 0; i < len; i++)
            {
                int idx = offset + i;
                if (idx >= dst.Length) break;
                float t = i / (float)sr;
                if ((i & 31) == 0)
                {
                    float f = (float)(f0 * Math.Pow(ratio, dur > 0f ? t / dur : 0f));
                    bq.Set(filter, sr, f, q);
                }
                pos += rate;
                if (pos >= buf.Length) pos -= buf.Length;
                int i0 = (int)pos;
                float frac = (float)(pos - i0);
                float raw = buf[i0] * (1f - frac) + buf[(i0 + 1) % buf.Length] * frac;
                float s = bq.Process(raw);
                if (amHz > 0f) s *= 1f - amDepth * 0.5f * (1f + (float)Math.Sin(2.0 * Math.PI * amHz * t));
                dst[idx] += s * env.Eval(t, dur) * vol;
            }
        }

        /// <summary>fm: несущая fc + модулятор fm (Гц), индекс модуляции глиссом idx0→idx1. Металл/стекло/электрика.</summary>
        public static void Fm(float[] dst, int offset, int sr, float fc, float fm,
                              float idx0, float idx1, float dur, SynthEnv env, float vol)
        {
            int len = (int)(dur * sr);
            double pc = 0, pm = 0;
            for (int i = 0; i < len; i++)
            {
                int idx = offset + i;
                if (idx >= dst.Length) break;
                float t = i / (float)sr;
                float k = dur > 0f ? t / dur : 0f;
                double index = idx0 + (idx1 - idx0) * k;
                pm += fm / sr;
                double mod = Math.Sin(2.0 * Math.PI * pm) * index;
                pc += fc / sr;
                float s = (float)Math.Sin(2.0 * Math.PI * pc + mod);
                dst[idx] += s * env.Eval(t, dur) * vol;
            }
        }

        /// <summary>pluck: triangle + быстрый спад и лёгкое падение высоты (тетива/трос/капли).</summary>
        public static void Pluck(float[] dst, int offset, int sr, float f, float dur, float vol)
        {
            var env = new SynthEnv(0.001f, 0f, dur * 0.22f, 0.004f);
            Tone(dst, offset, sr, OscType.Triangle, f, f * 0.96f, dur, env, vol);
            // Призвук октавой выше, тише и короче — «металл струны»
            Tone(dst, offset, sr, OscType.Sine, f * 2f, f * 1.94f, dur * 0.5f,
                 new SynthEnv(0.001f, 0f, dur * 0.1f, 0.003f), vol * 0.35f);
        }

        /// <summary>
        /// voice: голосовой примитив зомби — saw на f0→f1 + форманта bandpass
        /// (свип formant0→formant1) + AM-хрип 8–14 Гц глубиной rough.
        /// </summary>
        public static void Voice(float[] dst, int offset, int sr, float f0, float f1,
                                 float dur, float rough, float vol,
                                 float formant0 = 300f, float formant1 = 900f, float amHz = 11f)
        {
            int len = (int)(dur * sr);
            double phase = 0;
            double ratio = f1 > 0f && f0 > 0f ? f1 / f0 : 1.0;
            var bq = Biquad.Create(FilterType.Bandpass, sr, formant0, 1.1f);
            var env = new SynthEnv(Math.Min(0.08f, dur * 0.25f), 0.55f, dur * 0.5f, Math.Min(0.12f, dur * 0.3f));
            for (int i = 0; i < len; i++)
            {
                int idx = offset + i;
                if (idx >= dst.Length) break;
                float t = i / (float)sr;
                float k = dur > 0f ? t / dur : 0f;
                double f = f0 * Math.Pow(ratio, k);
                phase += f / sr;
                float raw = OscSample(OscType.Sawtooth, phase);
                if ((i & 31) == 0) bq.Set(FilterType.Bandpass, sr, formant0 + (formant1 - formant0) * k, 1.1f);
                float s = bq.Process(raw) * 2.2f;
                float am = 1f - rough * 0.55f * (0.5f + 0.5f * (float)Math.Sin(2.0 * Math.PI * amHz * t));
                dst[idx] += s * am * env.Eval(t, dur) * vol;
            }
        }

        /// <summary>Серия коротких щелчков (осколки, треск, экстрактор): count импульсов шума BP в окне dur.</summary>
        public static void Clicks(float[] dst, int offset, int sr, float[] buf, int count,
                                  float dur, float freq, float vol, int seed)
        {
            var rnd = new Random(seed);
            for (int c = 0; c < count; c++)
            {
                float at = (float)rnd.NextDouble() * Math.Max(0.01f, dur - 0.03f);
                float f = freq * (0.85f + (float)rnd.NextDouble() * 0.4f);
                int off = offset + (int)(at * sr);
                Noise(dst, off, sr, buf, FilterType.Bandpass, f, f, 2.5f,
                      0.02f + (float)rnd.NextDouble() * 0.015f,
                      SynthEnv.Perc(0.006f, 0.0005f), vol * (0.7f + (float)rnd.NextDouble() * 0.5f),
                      seed + c * 17);
            }
        }

        /// <summary>Мягкий лимитер против клиппинга составных звуков (tanh) + нормализация пика до ceiling.</summary>
        public static void SoftClip(float[] buf, float ceiling = 0.95f)
        {
            float peak = 0f;
            for (int i = 0; i < buf.Length; i++)
            {
                float a = Math.Abs(buf[i]);
                if (a > peak) peak = a;
            }
            if (peak <= 0f) return;
            float gain = peak > ceiling ? ceiling / peak : 1f;
            for (int i = 0; i < buf.Length; i++)
            {
                float x = buf[i] * gain;
                buf[i] = (float)Math.Tanh(x * 1.1) * 0.91f;
            }
        }
    }
}
