using System;
using System.Collections.Generic;

namespace LastFrontier.Audio
{
    /// <summary>Контекст выпечки: шумовое сырьё §0.2 на частоту дискретизации рецепта, лениво и по одному разу.</summary>
    public sealed class SynthContext
    {
        public readonly int SampleRate;
        float[] _white, _pink, _brown;

        public SynthContext(int sampleRate) { SampleRate = sampleRate; }

        public float[] White { get { return _white ?? (_white = Synth.NoiseBuffer(NoiseKind.White, 2f, SampleRate, 101)); } }
        public float[] Pink { get { return _pink ?? (_pink = Synth.NoiseBuffer(NoiseKind.Pink, 2f, SampleRate, 202)); } }
        public float[] Brown { get { return _brown ?? (_brown = Synth.NoiseBuffer(NoiseKind.Brown, 2f, SampleRate, 303)); } }

        public float[] Buf(NoiseKind kind)
        {
            switch (kind)
            {
                case NoiseKind.Pink: return Pink;
                case NoiseKind.Brown: return Brown;
                default: return White;
            }
        }
    }

    /// <summary>Один рецепт каталога: метаданные (→ SoundBank) + рендер клипа примитивами Synth.</summary>
    public sealed class RecipeDef
    {
        public string Id;
        public SoundPriority Priority;
        public SoundBus Bus;
        public float BaseVol;
        public float SpatialBlend;
        public float ThrottleSec;
        public bool HighRate;
        public bool TrackDistance;
        public Func<SynthContext, float[]> Render;
    }

    /// <summary>
    /// Все рецепты — дословный перенос тембров sound-design-spec.md §1–§7 на примитивы §0.3.
    /// Громкости — пиковые из таблиц спеки; приоритет выстрелов игрока P1, помощников тот же
    /// клип с vol×0.55/P2 на стороне AudioDirector.
    /// </summary>
    public static class SynthRecipes
    {
        static readonly List<RecipeDef> _all = new List<RecipeDef>();
        public static IReadOnlyList<RecipeDef> All { get { return _all; } }

        static float[] B(SynthContext ctx, float dur)
        {
            return new float[(int)(dur * ctx.SampleRate) + 2];
        }

        static int S(SynthContext ctx, float t) { return (int)(t * ctx.SampleRate); }

        static void Add(string id, SoundPriority pr, SoundBus bus, float vol, float spatial,
                        float throttle, bool highRate, Func<SynthContext, float[]> render,
                        bool track = false)
        {
            _all.Add(new RecipeDef
            {
                Id = id, Priority = pr, Bus = bus, BaseVol = vol, SpatialBlend = spatial,
                ThrottleSec = throttle, HighRate = highRate, TrackDistance = track, Render = render
            });
        }

        /// <summary>Общий рецепт выстрела огнестрела (§1): удар BP + тело LP-свип + механика square.</summary>
        static Func<SynthContext, float[]> Gun(float bpFreq, float lp0, float lp1, float bodyDur,
                                               float mechFreq, float subF0, float subF1, float totalDur, int seed)
        {
            return ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, totalDur);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, bpFreq, bpFreq, 0.9f,
                            Math.Min(0.06f, totalDur), SynthEnv.Perc(0.012f, 0.001f), 0.9f, seed);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Lowpass, lp0, lp1, 0.7f,
                            bodyDur, SynthEnv.Perc(bodyDur * 0.35f, 0.002f), 0.8f, seed + 1);
                if (mechFreq > 0f)
                    Synth.Tone(b, 0, sr, OscType.Square, mechFreq, mechFreq * 0.8f, 0.03f,
                               SynthEnv.Perc(0.008f, 0.001f), 0.25f);
                if (subF0 > 0f)
                    Synth.Tone(b, 0, sr, OscType.Sine, subF0, subF1, Math.Min(0.22f, totalDur),
                               SynthEnv.Perc(0.07f, 0.002f), 0.5f);
                return b;
            };
        }

        /// <summary>Общий рецепт взрыва (§1.2): удар + тело brown + sub + осколки-щелчки.</summary>
        static Func<SynthContext, float[]> Boom(float sub0, float sub1, float bodyDur, float totalDur, int seed, bool shards = true)
        {
            return ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, totalDur);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Lowpass, 5000f, 100f, 0.7f, 0.06f,
                            SynthEnv.Perc(0.02f, 0.0005f), 0.9f, seed);
                Synth.Noise(b, 0, sr, ctx.Brown, FilterType.Lowpass, 420f, 180f, 0.7f, bodyDur,
                            SynthEnv.Perc(bodyDur * 0.4f, 0.003f), 0.95f, seed + 1);
                Synth.Tone(b, 0, sr, OscType.Sine, sub0, sub1, Math.Min(totalDur, bodyDur + 0.1f),
                           SynthEnv.Perc(0.16f, 0.002f), 0.9f);
                if (shards) Synth.Clicks(b, S(ctx, 0.05f), sr, ctx.White, 4, totalDur * 0.5f, 3200f, 0.3f, seed + 2);
                return b;
            };
        }

        /// <summary>Стон/рык примитивом voice (§3): f0, глисс-множитель, форманты по типу.</summary>
        static Func<SynthContext, float[]> Moan(float f0, float glideMul, float dur, float rough,
                                                float form0, float form1, int seed)
        {
            return ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, dur);
                Synth.Voice(b, 0, sr, f0, f0 * glideMul, dur, rough, 0.85f, form0, form1, 9f + (seed % 5));
                return b;
            };
        }

        /// <summary>Шаг: короткий шумовой шарк/топот LP.</summary>
        static Func<SynthContext, float[]> Step(NoiseKind kind, float lp, float dur, int seed, bool thud = false)
        {
            return ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, dur);
                Synth.Noise(b, 0, sr, ctx.Buf(kind), FilterType.Lowpass, lp, lp * 0.7f, 0.7f, dur,
                            SynthEnv.Perc(dur * 0.4f, 0.004f), 0.8f, seed);
                if (thud) Synth.Tone(b, 0, sr, OscType.Sine, 70f, 45f, dur, SynthEnv.Perc(0.05f), 0.5f);
                return b;
            };
        }

        /// <summary>Щелчок/лязг перезарядки (§2): клик BP + опциональный FM-лязг и глухой стук.</summary>
        static Func<SynthContext, float[]> Clack(float bpFreq, float fmFc, float toneF, float dur, int seed)
        {
            return ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, Math.Max(dur, 0.08f));
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, bpFreq, bpFreq, 2f, 0.025f,
                            SynthEnv.Perc(0.007f, 0.0005f), 0.8f, seed);
                if (fmFc > 0f)
                    Synth.Fm(b, 0, sr, fmFc, fmFc * 0.3f, 3f, 0f, 0.06f, SynthEnv.Perc(0.02f, 0.001f), 0.5f);
                if (toneF > 0f)
                    Synth.Tone(b, 0, sr, OscType.Sine, toneF, toneF * 0.55f, 0.05f, SynthEnv.Perc(0.018f), 0.5f);
                return b;
            };
        }

        static SynthRecipes()
        {
            BuildShots();
            BuildHitsAndBooms();
            BuildReloads();
            BuildCreatures();
            BuildBosses();
            BuildUiAndWorld();
            BuildAmbient();
        }

        // ---------------------------------------------------------------
        // §1. Выстрелы 21 ствола (P1, сухой близкий звук игрока: spatial 0.25)
        // ---------------------------------------------------------------
        static void BuildShots()
        {
            const float SP = 0.25f;
            Add("shot_pistol", SoundPriority.P1, SoundBus.SfxPlayer, 0.55f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = Gun(2200f, 3000f, 500f, 0.12f, 180f, 0f, 0f, 0.16f, 11)(ctx);
                // «дребезг» изношенности: второй щелчок через 0.05 с на −8 дБ
                Synth.Noise(b, S(ctx, 0.05f), sr, ctx.White, FilterType.Bandpass, 2200f, 2200f, 2f,
                            0.02f, SynthEnv.Perc(0.006f), 0.35f, 12);
                return b;
            });
            Add("shot_revolver", SoundPriority.P1, SoundBus.SfxPlayer, 0.65f, SP, 0f, true,
                Gun(2000f, 2400f, 350f, 0.18f, 0f, 95f, 60f, 0.22f, 21));
            Add("shot_zhalo", SoundPriority.P1, SoundBus.SfxPlayer, 0.4f, SP, 0f, true,
                Gun(2600f, 3200f, 700f, 0.06f, 0f, 0f, 0f, 0.09f, 31));
            Add("shot_grom", SoundPriority.P1, SoundBus.SfxPlayer, 0.8f, SP, 0f, true,
                Gun(1500f, 2000f, 250f, 0.3f, 0f, 70f, 40f, 0.34f, 41));
            Add("shot_barrier", SoundPriority.P1, SoundBus.SfxPlayer, 0.6f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = Gun(2800f, 3800f, 600f, 0.16f, 0f, 0f, 0f, 0.2f, 51)(ctx);
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 140f, 120f, 0.03f, SynthEnv.Perc(0.01f), 0.2f);
                return b;
            });
            Add("shot_crossbow", SoundPriority.P1, SoundBus.SfxPlayer, 0.35f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.1f);
                Synth.Pluck(b, 0, sr, 180f, 0.08f, 0.8f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 900f, 900f, 1.5f, 0.05f,
                            SynthEnv.Perc(0.015f), 0.4f, 61);
                return b;
            });
            Add("bolt_whistle", SoundPriority.P2, SoundBus.SfxWorld, 0.12f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.16f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1200f, 2400f, 4f, 0.15f,
                            SynthEnv.Pad(0.03f, 0.6f, 0.05f, 0.04f), 0.7f, 62);
                return b;
            });
            Add("shot_iskra", SoundPriority.P1, SoundBus.SfxPlayer, 0.5f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 4000f, 4000f, 0.7f, 0.09f,
                            SynthEnv.Perc(0.03f, 0.001f), 0.7f, 71, 50f, 0.8f);
                Synth.Fm(b, 0, sr, 3200f, 700f, 6f, 0f, 0.06f, SynthEnv.Perc(0.02f), 0.5f);
                return b;
            });
            Add("shot_kometa", SoundPriority.P1, SoundBus.SfxPlayer, 0.75f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.55f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Lowpass, 1500f, 300f, 0.7f, 0.5f,
                            SynthEnv.Pad(0.01f, 0.35f, 0.18f, 0.1f), 0.85f, 81);
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 90f, 45f, 0.4f, SynthEnv.Perc(0.15f, 0.003f), 0.4f);
                return b;
            });
            Add("rocket_flight", SoundPriority.P2, SoundBus.SfxWorld, 0.4f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.6f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1000f, 1800f, 2f, 0.6f,
                            SynthEnv.Pad(0.08f, 0.7f, 0.2f, 0.15f), 0.7f, 82);
                return b;
            }, track: true);
            Add("shot_polaris", SoundPriority.P1, SoundBus.SfxPlayer, 0.8f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.5f);
                // заряд 0.25 с: FM-свип вверх, нарастание
                Synth.Fm(b, 0, sr, 200f, 60f, 2f, 2f, 0.25f,
                         new SynthEnv(0.22f, 0f, 0.05f, 0.01f), 0.35f);
                int o = S(ctx, 0.25f);
                Synth.Tone(b, o, sr, OscType.Sawtooth, 2400f, 120f, 0.18f, SynthEnv.Perc(0.06f, 0.001f), 0.8f);
                Synth.Noise(b, o, sr, ctx.White, FilterType.Highpass, 5000f, 5000f, 0.7f, 0.08f,
                            SynthEnv.Perc(0.025f, 0.0005f), 0.6f, 91);
                Synth.Tone(b, o, sr, OscType.Sine, 55f, 40f, 0.2f, SynthEnv.Perc(0.07f, 0.002f), 0.6f);
                return b;
            });
            Add("shot_prygun", SoundPriority.P1, SoundBus.SfxPlayer, 0.6f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.18f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 700f, 200f, 0.7f, 0.15f,
                            SynthEnv.Perc(0.05f, 0.002f), 0.85f, 101);
                Synth.Tone(b, 0, sr, OscType.Sine, 120f, 70f, 0.1f, SynthEnv.Perc(0.04f, 0.002f), 0.6f);
                return b;
            });
            Add("shot_moroz", SoundPriority.P1, SoundBus.SfxPlayer, 0.45f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.16f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 4500f, 4500f, 1.2f, 0.12f,
                            SynthEnv.Perc(0.04f, 0.001f), 0.7f, 111, 30f, 0.5f);
                Synth.Fm(b, 0, sr, 5200f, 1300f, 3f, 0f, 0.12f, SynthEnv.Perc(0.04f), 0.45f);
                return b;
            });
            Add("shot_circular", SoundPriority.P1, SoundBus.SfxPlayer, 0.5f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.16f);
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 300f, 1400f, 0.12f,
                           new SynthEnv(0.1f, 0f, 0.04f, 0.01f), 0.55f);
                return b;
            });
            Add("disc_contact", SoundPriority.P2, SoundBus.SfxWorld, 0.4f, 1f, 0.05f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.08f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 2800f, 3400f, 3f, 0.06f,
                            SynthEnv.Perc(0.02f, 0.0005f), 0.8f, 121);
                return b;
            });
            Add("shot_shveyka", SoundPriority.P1, SoundBus.SfxPlayer, 0.38f, SP, 0.07f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.06f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 3000f, 3000f, 1.5f, 0.025f,
                            SynthEnv.Perc(0.008f, 0.0005f), 0.85f, 131);
                Synth.Tone(b, 0, sr, OscType.Square, 220f, 180f, 0.02f, SynthEnv.Perc(0.006f), 0.4f);
                return b;
            });
            Add("shot_shveyka_boom", SoundPriority.P1, SoundBus.SfxPlayer, 0.53f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.1f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 3000f, 3000f, 1.5f, 0.025f,
                            SynthEnv.Perc(0.008f, 0.0005f), 0.9f, 132);
                Synth.Tone(b, 0, sr, OscType.Sine, 150f, 80f, 0.08f, SynthEnv.Perc(0.03f, 0.001f), 0.7f);
                return b;
            });
            Add("shot_stupa", SoundPriority.P1, SoundBus.SfxPlayer, 0.65f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.24f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 500f, 150f, 0.7f, 0.2f,
                            SynthEnv.Perc(0.07f, 0.002f), 0.9f, 141);
                Synth.Tone(b, 0, sr, OscType.Sine, 100f, 55f, 0.18f, SynthEnv.Perc(0.06f, 0.002f), 0.7f);
                return b;
            });
            Add("mina_whistle", SoundPriority.P2, SoundBus.SfxWorld, 0.15f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.32f);
                Synth.Tone(b, 0, sr, OscType.Sine, 1400f, 900f, 0.3f,
                           SynthEnv.Pad(0.05f, 0.7f, 0.1f, 0.05f), 0.6f);
                return b;
            }, track: true);
            Add("shot_yakor", SoundPriority.P1, SoundBus.SfxPlayer, 0.55f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.14f);
                Synth.Pluck(b, 0, sr, 120f, 0.12f, 0.9f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 700f, 700f, 1.2f, 0.08f,
                            SynthEnv.Perc(0.025f, 0.001f), 0.6f, 151);
                return b;
            });
            Add("harpoon_pull", SoundPriority.P2, SoundBus.SfxWorld, 0.45f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.26f);
                Synth.Pluck(b, 0, sr, 90f, 0.1f, 0.8f);
                Synth.Tone(b, S(ctx, 0.05f), sr, OscType.Sawtooth, 70f, 60f, 0.2f,
                           SynthEnv.Pad(0.02f, 0.6f, 0.06f, 0.05f), 0.35f, 6f, 0.06f);
                return b;
            });
            Add("shot_teneta", SoundPriority.P1, SoundBus.SfxPlayer, 0.5f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.14f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 900f, 300f, 0.7f, 0.12f,
                            SynthEnv.Perc(0.04f, 0.002f), 0.85f, 161);
                return b;
            });
            Add("net_open", SoundPriority.P2, SoundBus.SfxWorld, 0.4f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.3f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1600f, 1600f, 1.2f, 0.2f,
                            SynthEnv.Pad(0.03f, 0.5f, 0.07f, 0.06f), 0.6f, 162);
                Synth.Pluck(b, S(ctx, 0.05f), sr, 500f, 0.06f, 0.4f);
                Synth.Pluck(b, S(ctx, 0.1f), sr, 650f, 0.06f, 0.4f);
                Synth.Pluck(b, S(ctx, 0.16f), sr, 800f, 0.06f, 0.35f);
                return b;
            });
            Add("shot_peklo", SoundPriority.P1, SoundBus.SfxPlayer, 0.55f, SP, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.36f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Lowpass, 2500f, 800f, 0.7f, 0.3f,
                            SynthEnv.Pad(0.01f, 0.4f, 0.1f, 0.08f), 0.85f, 171);
                return b;
            });
            Add("shot_klyuch", SoundPriority.P1, SoundBus.SfxPlayer, 0.55f, SP, 0f, true,
                Gun(2500f, 3000f, 500f, 0.11f, 0f, 0f, 0f, 0.15f, 181));
            Add("shot_klyuch_under", SoundPriority.P1, SoundBus.SfxPlayer, 0.65f, SP, 0f, true,
                Gun(1500f, 1600f, 300f, 0.22f, 0f, 60f, 38f, 0.26f, 191));
        }

        // ---------------------------------------------------------------
        // §1.1 Попадания, §1.2 взрывы и особые эффекты
        // ---------------------------------------------------------------
        static void BuildHitsAndBooms()
        {
            Add("hit_flesh", SoundPriority.P2, SoundBus.SfxWorld, 0.3f, 1f, 0.06f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.07f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 800f, 500f, 0.7f, 0.05f,
                            SynthEnv.Perc(0.018f, 0.001f), 0.85f, 201);
                Synth.Tone(b, 0, sr, OscType.Sine, 200f, 90f, 0.04f, SynthEnv.Perc(0.015f), 0.5f);
                return b;
            });
            Add("hit_boss", SoundPriority.P2, SoundBus.SfxWorld, 0.35f, 1f, 0.06f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.09f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 700f, 400f, 0.7f, 0.06f,
                            SynthEnv.Perc(0.02f, 0.001f), 0.9f, 202);
                Synth.Fm(b, 0, sr, 900f, 260f, 2.5f, 0f, 0.05f, SynthEnv.Perc(0.018f), 0.35f);
                return b;
            });
            Add("hit_crit", SoundPriority.P2, SoundBus.SfxWorld, 0.4f, 1f, 0.06f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.09f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 800f, 500f, 0.7f, 0.05f,
                            SynthEnv.Perc(0.018f, 0.001f), 0.85f, 203);
                Synth.Fm(b, 0, sr, 2400f, 300f, 2f, 0f, 0.05f, SynthEnv.Perc(0.018f), 0.55f);
                return b;
            });
            Add("hit_column", SoundPriority.P2, SoundBus.SfxWorld, 0.4f, 1f, 0.06f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.08f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 400f, 400f, 1.2f, 0.06f,
                            SynthEnv.Perc(0.02f, 0.001f), 0.85f, 204);
                Synth.Tone(b, 0, sr, OscType.Sine, 90f, 70f, 0.05f, SynthEnv.Perc(0.018f), 0.6f);
                return b;
            });
            Add("hit_lock", SoundPriority.P2, SoundBus.SfxWorld, 0.4f, 1f, 0.06f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.1f);
                Synth.Fm(b, 0, sr, 1600f, 420f, 4f, 0f, 0.08f, SynthEnv.Perc(0.028f, 0.001f), 0.8f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 2800f, 2800f, 2f, 0.02f,
                            SynthEnv.Perc(0.006f), 0.5f, 205);
                return b;
            });
            Add("hit_ground", SoundPriority.P3, SoundBus.SfxWorld, 0.12f, 1f, 0.06f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.05f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 500f, 300f, 0.7f, 0.04f,
                            SynthEnv.Perc(0.014f, 0.001f), 0.8f, 206);
                return b;
            });
            Add("boom_rocket", SoundPriority.P1, SoundBus.SfxWorld, 0.9f, 1f, 0f, true,
                Boom(60f, 28f, 0.5f, 0.6f, 211));
            Add("boom_mortar", SoundPriority.P1, SoundBus.SfxWorld, 0.95f, 1f, 0f, true,
                Boom(50f, 24f, 0.7f, 0.8f, 221));
            Add("boom_peklo", SoundPriority.P1, SoundBus.SfxWorld, 1f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.05f);
                // фаза втягивания 0.08 с: свип LP вверх
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Lowpass, 300f, 3000f, 1f, 0.08f,
                            new SynthEnv(0.07f, 0f, 0.03f, 0.005f), 0.35f, 231);
                int o = S(ctx, 0.08f);
                Synth.Tone(b, o, sr, OscType.Sine, 55f, 22f, 0.8f, SynthEnv.Perc(0.25f, 0.002f), 1f);
                Synth.Noise(b, o, sr, ctx.Brown, FilterType.Lowpass, 500f, 150f, 0.7f, 0.9f,
                            SynthEnv.Perc(0.3f, 0.003f), 0.95f, 232);
                Synth.Noise(b, o, sr, ctx.White, FilterType.Lowpass, 5000f, 200f, 0.7f, 0.08f,
                            SynthEnv.Perc(0.025f, 0.0005f), 0.8f, 233);
                return b;
            });
            Add("boom_canister", SoundPriority.P1, SoundBus.SfxWorld, 0.9f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = Boom(58f, 27f, 0.5f, 0.85f, 241)(ctx);
                Synth.Noise(b, S(ctx, 0.1f), sr, ctx.Pink, FilterType.Lowpass, 1200f, 700f, 0.7f, 0.6f,
                            SynthEnv.Pad(0.05f, 0.4f, 0.2f, 0.15f), 0.4f, 242);
                return b;
            });
            Add("grenade_bounce", SoundPriority.P2, SoundBus.SfxWorld, 0.3f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.08f);
                Synth.Tone(b, 0, sr, OscType.Sine, 300f, 180f, 0.05f, SynthEnv.Perc(0.018f, 0.001f), 0.7f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 600f, 400f, 0.7f, 0.04f,
                            SynthEnv.Perc(0.014f), 0.5f, 251);
                return b;
            });
            Add("freeze_hit", SoundPriority.P2, SoundBus.SfxWorld, 0.45f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.3f);
                Synth.Fm(b, 0, sr, 3800f, 900f, 5f, 0f, 0.25f, SynthEnv.Perc(0.09f, 0.001f), 0.8f);
                Synth.Clicks(b, S(ctx, 0.03f), sr, ctx.White, 4, 0.22f, 3400f, 0.35f, 261);
                return b;
            });
            Add("shatter_frozen", SoundPriority.P2, SoundBus.SfxWorld, 0.5f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.22f);
                Synth.Fm(b, 0, sr, 4200f, 1500f, 6f, 1f, 0.15f, SynthEnv.Perc(0.05f, 0.0005f), 0.85f);
                Synth.Clicks(b, 0, sr, ctx.White, 6, 0.18f, 4200f, 0.4f, 271);
                return b;
            });
            Add("arc_zap", SoundPriority.P2, SoundBus.SfxWorld, 0.6f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.24f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 3500f, 3500f, 0.7f, 0.2f,
                            SynthEnv.Perc(0.07f, 0.001f), 0.8f, 281, 60f, 0.85f);
                Synth.Fm(b, 0, sr, 2800f, 800f, 5f, 1f, 0.2f, SynthEnv.Perc(0.07f), 0.5f);
                return b;
            });
            Add("acid_sizzle", SoundPriority.P3, SoundBus.SfxWorld, 0.12f, 1f, 0.2f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.22f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 5000f, 5000f, 0.7f, 0.2f,
                            SynthEnv.Pad(0.02f, 0.6f, 0.07f, 0.05f), 0.7f, 291, 37f, 0.4f);
                return b;
            });
        }

        // ---------------------------------------------------------------
        // §2. Перезарядки: атомы фаз (расписание фаз по стволам — AudioDirector.ReloadPhases)
        // ---------------------------------------------------------------
        static void BuildReloads()
        {
            const SoundBus BUS = SoundBus.SfxPlayer;
            Add("rl_mag_out", SoundPriority.P2, BUS, 0.35f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = Clack(2400f, 0f, 0f, 0.06f, 301)(ctx);
                Synth.Tone(b, S(ctx, 0.03f), sr, OscType.Sine, 300f, 150f, 0.05f, SynthEnv.Perc(0.018f), 0.4f);
                return b;
            });
            Add("rl_mag_in", SoundPriority.P2, BUS, 0.38f, 0.25f, 0f, false, Clack(2500f, 0f, 0f, 0.05f, 302));
            Add("rl_mag_cock", SoundPriority.P2, BUS, 0.4f, 0.25f, 0f, false, Clack(2600f, 1500f, 0f, 0.08f, 303));
            Add("rl_rev_open", SoundPriority.P2, BUS, 0.32f, 0.25f, 0f, false, Clack(2300f, 0f, 0f, 0.05f, 311));
            Add("rl_rev_extract", SoundPriority.P2, BUS, 0.28f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.4f);
                Synth.Clicks(b, 0, sr, ctx.White, 3, 0.36f, 2100f, 0.5f, 312);
                return b;
            });
            Add("rl_rev_loader", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1800f, 1800f, 1.2f, 0.1f,
                            SynthEnv.Pad(0.02f, 0.6f, 0.04f, 0.03f), 0.6f, 313);
                return b;
            });
            Add("rl_rev_close", SoundPriority.P2, BUS, 0.38f, 0.25f, 0f, false, Clack(2400f, 1200f, 0f, 0.08f, 314));
            Add("rl_pump", SoundPriority.P2, BUS, 0.4f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.22f);
                var c1 = Clack(2200f, 1100f, 0f, 0.07f, 321)(ctx);
                var c2 = Clack(2300f, 1400f, 0f, 0.07f, 322)(ctx);
                Array.Copy(c1, 0, b, 0, Math.Min(c1.Length, b.Length));
                int o = S(ctx, 0.11f);
                for (int i = 0; i < c2.Length && o + i < b.Length; i++) b[o + i] += c2[i];
                return b;
            });
            Add("rl_shell", SoundPriority.P2, BUS, 0.34f, 0.25f, 0f, false, Clack(2500f, 0f, 160f, 0.06f, 323));
            Add("rl_bow_creak", SoundPriority.P2, BUS, 0.36f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.7f);
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 80f, 95f, 0.65f,
                           SynthEnv.Pad(0.15f, 0.6f, 0.25f, 0.1f), 0.3f, 6f, 0.05f);
                Synth.Pluck(b, S(ctx, 0.15f), sr, 150f, 0.1f, 0.3f);
                Synth.Pluck(b, S(ctx, 0.35f), sr, 185f, 0.1f, 0.35f);
                Synth.Pluck(b, S(ctx, 0.55f), sr, 220f, 0.12f, 0.4f);
                return b;
            });
            Add("rl_bow_bolt", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, Clack(2600f, 0f, 0f, 0.05f, 331));
            Add("rl_fakel_tank", SoundPriority.P2, BUS, 0.4f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                Synth.Tone(b, 0, sr, OscType.Sine, 180f, 90f, 0.08f, SynthEnv.Perc(0.03f, 0.001f), 0.7f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 500f, 300f, 0.7f, 0.08f,
                            SynthEnv.Perc(0.03f), 0.5f, 341);
                return b;
            });
            Add("rl_fakel_thread", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.3f);
                Synth.Clicks(b, 0, sr, ctx.White, 3, 0.26f, 2300f, 0.55f, 342);
                return b;
            });
            Add("rl_fakel_test", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.1f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 4000f, 4000f, 0.7f, 0.08f,
                            SynthEnv.Perc(0.03f, 0.001f), 0.6f, 343);
                return b;
            });
            Add("rl_iskra_cart", SoundPriority.P2, BUS, 0.32f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                var c = Clack(2800f, 0f, 0f, 0.05f, 351)(ctx);
                Array.Copy(c, 0, b, 0, Math.Min(c.Length, b.Length));
                int o = S(ctx, 0.06f);
                for (int i = 0; i < c.Length && o + i < b.Length; i++) b[o + i] += c[i] * 0.8f;
                return b;
            });
            Add("rl_iskra_charge", SoundPriority.P2, BUS, 0.18f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.32f);
                Synth.Tone(b, 0, sr, OscType.Sine, 400f, 1800f, 0.3f,
                           new SynthEnv(0.25f, 0f, 0.08f, 0.02f), 0.5f);
                return b;
            });
            Add("rl_kometa_load", SoundPriority.P2, BUS, 0.38f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.14f);
                Synth.Tone(b, 0, sr, OscType.Sine, 160f, 85f, 0.06f, SynthEnv.Perc(0.022f), 0.6f);
                Synth.Fm(b, S(ctx, 0.04f), sr, 900f, 240f, 1.5f, 0f, 0.08f, SynthEnv.Perc(0.03f), 0.35f);
                return b;
            });
            Add("rl_kometa_latch", SoundPriority.P2, BUS, 0.38f, 0.25f, 0f, false, Clack(2500f, 1300f, 0f, 0.08f, 361));
            Add("rl_polaris_vent", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.52f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 3000f, 3000f, 0.7f, 0.5f,
                            SynthEnv.Pad(0.02f, 0.25f, 0.18f, 0.12f), 0.6f, 371);
                return b;
            });
            Add("rl_polaris_cell", SoundPriority.P2, BUS, 0.34f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                var c = Clack(2600f, 0f, 0f, 0.05f, 372)(ctx);
                Array.Copy(c, 0, b, 0, Math.Min(c.Length, b.Length));
                Synth.Fm(b, S(ctx, 0.03f), sr, 2000f, 500f, 2f, 0f, 0.07f, SynthEnv.Perc(0.025f), 0.4f);
                Synth.Tone(b, S(ctx, 0.05f), sr, OscType.Sine, 60f, 55f, 0.2f, SynthEnv.Perc(0.07f), 0.3f);
                return b;
            });
            Add("rl_prygun_breech", SoundPriority.P2, BUS, 0.38f, 0.25f, 0f, false, Clack(2400f, 1400f, 0f, 0.08f, 381));
            Add("rl_prygun_close", SoundPriority.P2, BUS, 0.36f, 0.25f, 0f, false, Clack(3000f, 0f, 140f, 0.06f, 382));
            Add("rl_moroz_can", SoundPriority.P2, BUS, 0.36f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.14f);
                Synth.Fm(b, 0, sr, 2400f, 600f, 2.5f, 0f, 0.1f, SynthEnv.Perc(0.035f, 0.001f), 0.6f);
                return b;
            });
            Add("rl_moroz_purge", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.3f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 4500f, 4500f, 0.7f, 0.28f,
                            SynthEnv.Pad(0.02f, 0.4f, 0.1f, 0.08f), 0.55f, 391);
                Synth.Noise(b, S(ctx, 0.12f), sr, ctx.White, FilterType.Bandpass, 3000f, 2000f, 2f, 0.1f,
                            SynthEnv.Perc(0.035f), 0.4f, 392);
                return b;
            });
            Add("rl_circ_case", SoundPriority.P2, BUS, 0.32f, 0.25f, 0f, false, Clack(2500f, 0f, 0f, 0.05f, 401));
            Add("rl_circ_disc", SoundPriority.P2, BUS, 0.34f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                Synth.Fm(b, 0, sr, 2600f, 700f, 2f, 0f, 0.1f, SynthEnv.Perc(0.035f, 0.001f), 0.6f);
                return b;
            });
            Add("rl_circ_spin", SoundPriority.P2, BUS, 0.2f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.17f);
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 200f, 900f, 0.15f,
                           new SynthEnv(0.1f, 0f, 0.05f, 0.02f), 0.4f);
                return b;
            });
            Add("rl_shv_tape", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.17f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 2000f, 2000f, 1.2f, 0.15f,
                            SynthEnv.Pad(0.02f, 0.6f, 0.05f, 0.04f), 0.6f, 411);
                return b;
            });
            Add("rl_shv_click", SoundPriority.P2, BUS, 0.34f, 0.25f, 0f, false, Clack(2600f, 0f, 150f, 0.06f, 412));
            Add("rl_stupa_mine", SoundPriority.P2, BUS, 0.4f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.16f);
                Synth.Tone(b, 0, sr, OscType.Sine, 170f, 90f, 0.06f, SynthEnv.Perc(0.022f), 0.7f);
                Synth.Tone(b, S(ctx, 0.09f), sr, OscType.Sine, 150f, 85f, 0.06f, SynthEnv.Perc(0.022f), 0.6f);
                return b;
            });
            Add("rl_stupa_wipe", SoundPriority.P2, BUS, 0.26f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.32f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 800f, 600f, 0.7f, 0.3f,
                            SynthEnv.Pad(0.04f, 0.6f, 0.1f, 0.06f), 0.6f, 421);
                return b;
            });
            Add("rl_igla_cool", SoundPriority.P2, BUS, 0.34f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.85f);
                Synth.Fm(b, 0, sr, 2600f, 90f, 2f, 0.5f, 0.6f,
                         new SynthEnv(0.005f, 0f, 0.2f, 0.05f), 0.4f);
                // спад несущей — отдельным тоном с глиссом вниз поверх FM-текстуры
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 1800f, 300f, 0.6f, SynthEnv.Perc(0.2f, 0.002f), 0.25f);
                Synth.Clicks(b, S(ctx, 0.1f), sr, ctx.White, 7, 0.7f, 2600f, 0.25f, 431);
                return b;
            });
            Add("rl_igla_ready", SoundPriority.P2, BUS, 0.15f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.07f);
                Synth.Tone(b, 0, sr, OscType.Sine, 1200f, 1200f, 0.05f, SynthEnv.Perc(0.02f, 0.002f), 0.7f);
                return b;
            });
            Add("rl_rust_tank", SoundPriority.P2, BUS, 0.34f, 0.25f, 0f, false, Clack(2000f, 0f, 220f, 0.07f, 441));
            Add("rl_rust_shake", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.2f);
                Synth.Tone(b, 0, sr, OscType.Sine, 250f, 140f, 0.05f, SynthEnv.Perc(0.02f), 0.55f);
                Synth.Tone(b, S(ctx, 0.09f), sr, OscType.Sine, 240f, 140f, 0.05f, SynthEnv.Perc(0.02f), 0.5f);
                return b;
            });
            Add("rl_rust_pump", SoundPriority.P2, BUS, 0.32f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.3f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1200f, 1600f, 1.5f, 0.1f,
                            SynthEnv.Pad(0.02f, 0.5f, 0.04f, 0.03f), 0.6f, 451);
                Synth.Noise(b, S(ctx, 0.16f), sr, ctx.White, FilterType.Bandpass, 1200f, 1600f, 1.5f, 0.1f,
                            SynthEnv.Pad(0.02f, 0.5f, 0.04f, 0.03f), 0.55f, 452);
                return b;
            });
            Add("rl_yakor_winch", SoundPriority.P2, BUS, 0.34f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.45f);
                // трещотка: 9 щелчков с замедлением
                var rnd = new System.Random(461);
                float t = 0f;
                for (int i = 0; i < 9; i++)
                {
                    Synth.Noise(b, S(ctx, t), sr, ctx.White, FilterType.Bandpass, 2200f, 2200f, 2.5f,
                                0.015f, SynthEnv.Perc(0.005f), 0.6f, 461 + i);
                    t += 0.028f + i * 0.008f + (float)rnd.NextDouble() * 0.004f;
                }
                return b;
            });
            Add("rl_yakor_load", SoundPriority.P2, BUS, 0.32f, 0.25f, 0f, false, Clack(2300f, 0f, 170f, 0.06f, 462));
            Add("rl_teneta_cap", SoundPriority.P2, BUS, 0.32f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                var c = Clack(2500f, 0f, 0f, 0.05f, 471)(ctx);
                Array.Copy(c, 0, b, 0, Math.Min(c.Length, b.Length));
                Synth.Pluck(b, S(ctx, 0.04f), sr, 600f, 0.06f, 0.4f);
                Synth.Pluck(b, S(ctx, 0.07f), sr, 600f, 0.06f, 0.35f);
                return b;
            });
            Add("rl_peklo_charge", SoundPriority.P2, BUS, 0.4f, 0.25f, 0f, false, Clack(2300f, 1000f, 160f, 0.09f, 481));
            Add("rl_peklo_safety", SoundPriority.P2, BUS, 0.3f, 0.25f, 0f, false, Clack(2700f, 0f, 0f, 0.05f, 482));
            Add("rl_klyuch_under", SoundPriority.P3, BUS, 0.25f, 0.25f, 0f, false, Clack(2500f, 0f, 170f, 0.06f, 491));
        }

        // ---------------------------------------------------------------
        // §3. Зомби: стоны, шаги, атаки, смерти; §3.2 Гудок; §3.3 Гигант; §4 игрок
        // ---------------------------------------------------------------
        static void BuildCreatures()
        {
            const SoundBus CR = SoundBus.CreatureCrowd;
            Add("moan_normal", SoundPriority.P3, CR, 0.5f, 1f, 0.7f, false, Moan(90f, 0.85f, 0.9f, 0.5f, 300f, 600f, 501));
            Add("moan_normal_b", SoundPriority.P3, CR, 0.45f, 1f, 0.7f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.6f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 500f, 500f, 1.2f, 0.25f,
                            SynthEnv.Pad(0.05f, 0.6f, 0.1f, 0.08f), 0.5f, 502);
                Synth.Voice(b, S(ctx, 0.15f), sr, 95f, 80f, 0.4f, 0.5f, 0.6f, 300f, 550f, 10f);
                return b;
            });
            Add("moan_fatty", SoundPriority.P3, CR, 0.55f, 1f, 0.7f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = Moan(62f, 0.88f, 1.2f, 0.65f, 250f, 450f, 511)(ctx);
                // «бульканье» — AM 5 Гц поверх стона
                Synth.Tone(b, 0, sr, OscType.Sine, 55f, 50f, 1.1f,
                           SynthEnv.Pad(0.1f, 0.5f, 0.4f, 0.2f), 0.15f, 0f, 0f, 5f, 0.5f);
                return b;
            });
            Add("moan_crawler", SoundPriority.P3, CR, 0.35f, 1f, 0.7f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = Moan(105f, 0.9f, 0.6f, 0.55f, 350f, 650f, 521)(ctx);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 2500f, 2500f, 0.7f, 0.5f,
                            SynthEnv.Pad(0.05f, 0.4f, 0.2f, 0.1f), 0.08f, 522);
                return b;
            });
            Add("moan_jumper", SoundPriority.P3, CR, 0.45f, 1f, 0.7f, false, Moan(115f, 0.92f, 0.5f, 0.5f, 320f, 620f, 531));
            Add("moan_sleeper", SoundPriority.P3, CR, 0.5f, 1f, 0.7f, false, Moan(70f, 0.8f, 1.5f, 0.45f, 300f, 250f, 541));
            Add("sleeper_dash", SoundPriority.P2, CR, 0.55f, 1f, 0f, false, Moan(150f, 0.6f, 0.32f, 0.8f, 400f, 700f, 542));
            Add("moan_thrower", SoundPriority.P3, CR, 0.5f, 1f, 0.7f, false, Moan(85f, 0.88f, 0.8f, 0.5f, 300f, 580f, 551));
            Add("thrower_grunt", SoundPriority.P2, CR, 0.5f, 1f, 0f, false, Moan(88f, 1.1f, 0.45f, 0.6f, 300f, 600f, 552));
            Add("moan_honker", SoundPriority.P3, CR, 0.5f, 1f, 0.7f, false, Moan(92f, 0.87f, 0.85f, 0.5f, 300f, 600f, 561));
            Add("honker_cry", SoundPriority.P1, SoundBus.CreatureBoss, 0.85f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.45f);
                // вдох 0.35 с
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 400f, 500f, 1.2f, 0.35f,
                            new SynthEnv(0.3f, 0f, 0.1f, 0.02f), 0.6f, 562);
                // крик 0.9 с: единственный рост частоты у зомби + суб-давление
                Synth.Voice(b, S(ctx, 0.38f), sr, 130f, 190f, 0.9f, 0.85f, 0.95f, 600f, 1100f, 12f);
                Synth.Tone(b, S(ctx, 0.38f), sr, OscType.Sine, 65f, 60f, 0.9f,
                           SynthEnv.Pad(0.08f, 0.6f, 0.3f, 0.2f), 0.4f);
                // эхо-повтор крика через 0.09 с на −10 дБ
                Synth.Voice(b, S(ctx, 0.47f), sr, 130f, 185f, 0.85f, 0.85f, 0.3f, 600f, 1050f, 12f);
                // сводный рык ускоренной толпы на пике
                Synth.Voice(b, S(ctx, 1.05f), sr, 85f, 75f, 0.3f, 0.6f, 0.35f, 300f, 550f, 10f);
                return b;
            });
            Add("crowd_roar", SoundPriority.P2, CR, 0.4f, 1f, 0f, false, Moan(85f, 0.82f, 0.4f, 0.6f, 300f, 550f, 571));
            Add("step_normal", SoundPriority.P3, CR, 0.4f, 1f, 0.09f, false, Step(NoiseKind.Pink, 600f, 0.1f, 581));
            Add("step_fatty", SoundPriority.P3, CR, 0.5f, 1f, 0.09f, false, Step(NoiseKind.Pink, 450f, 0.14f, 591, true));
            Add("step_crawler", SoundPriority.P3, CR, 0.3f, 1f, 0.09f, false, Step(NoiseKind.Pink, 800f, 0.13f, 601));
            Add("step_jumper", SoundPriority.P3, CR, 0.35f, 1f, 0.09f, false, Step(NoiseKind.Pink, 700f, 0.08f, 611));
            Add("step_giant", SoundPriority.P2, SoundBus.CreatureBoss, 0.8f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.24f);
                Synth.Noise(b, 0, sr, ctx.Brown, FilterType.Lowpass, 300f, 200f, 0.7f, 0.18f,
                            SynthEnv.Perc(0.07f, 0.003f), 0.95f, 621);
                Synth.Tone(b, 0, sr, OscType.Sine, 45f, 30f, 0.2f, SynthEnv.Perc(0.08f, 0.003f), 0.8f);
                return b;
            });
            Add("zombie_attack", SoundPriority.P1, CR, 0.55f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.2f);
                Synth.Voice(b, 0, sr, 95f, 80f, 0.18f, 0.6f, 0.5f, 300f, 550f, 11f);
                Synth.Noise(b, S(ctx, 0.1f), sr, ctx.Pink, FilterType.Lowpass, 600f, 400f, 0.7f, 0.08f,
                            SynthEnv.Perc(0.03f, 0.001f), 0.8f, 631);
                Synth.Tone(b, S(ctx, 0.1f), sr, OscType.Sine, 150f, 70f, 0.07f, SynthEnv.Perc(0.025f), 0.6f);
                return b;
            });
            Add("zombie_death", SoundPriority.P2, CR, 0.45f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.6f);
                Synth.Voice(b, 0, sr, 95f, 57f, 0.3f, 0.55f, 0.7f, 300f, 500f, 10f);
                Synth.Noise(b, S(ctx, 0.25f), sr, ctx.Pink, FilterType.Lowpass, 500f, 300f, 0.7f, 0.25f,
                            SynthEnv.Perc(0.09f, 0.004f), 0.7f, 641);
                Synth.Noise(b, S(ctx, 0.4f), sr, ctx.Pink, FilterType.Lowpass, 450f, 300f, 0.7f, 0.12f,
                            SynthEnv.Perc(0.045f), 0.4f, 642);
                return b;
            });
            Add("zombie_death_fire", SoundPriority.P2, CR, 0.45f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.7f);
                Synth.Voice(b, 0, sr, 100f, 55f, 0.35f, 0.6f, 0.7f, 300f, 520f, 11f);
                Synth.Noise(b, S(ctx, 0.1f), sr, ctx.Pink, FilterType.Lowpass, 1200f, 600f, 0.7f, 0.4f,
                            SynthEnv.Pad(0.03f, 0.4f, 0.15f, 0.1f), 0.35f, 651, 23f, 0.4f);
                return b;
            });
            Add("moan_giant", SoundPriority.P2, SoundBus.CreatureBoss, 0.7f, 1f, 0f, false,
                Moan(48f, 0.85f, 1.9f, 0.7f, 200f, 350f, 661));
            Add("giant_lift", SoundPriority.P1, SoundBus.CreatureBoss, 0.8f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.3f);
                Synth.Voice(b, 0, sr, 45f, 58f, 1.2f, 0.7f, 0.9f, 200f, 380f, 9f);
                Synth.Fm(b, S(ctx, 0.4f), sr, 500f, 800f, 2f, 2f, 0.5f,
                         SynthEnv.Pad(0.15f, 0.5f, 0.2f, 0.1f), 0.3f);
                Synth.Clicks(b, S(ctx, 0.5f), sr, ctx.White, 5, 0.6f, 1800f, 0.3f, 671);
                return b;
            });
            Add("car_flight", SoundPriority.P1, SoundBus.SfxWorld, 0.7f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.9f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 600f, 400f, 1.5f, 0.85f,
                            SynthEnv.Pad(0.15f, 0.8f, 0.3f, 0.1f), 0.8f, 681);
                return b;
            }, track: true);
            Add("giant_land", SoundPriority.P0, SoundBus.SfxWorld, 1f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.7f);
                Synth.Tone(b, 0, sr, OscType.Sine, 50f, 22f, 0.5f, SynthEnv.Perc(0.18f, 0.002f), 1f);
                Synth.Fm(b, 0, sr, 300f, 90f, 6f, 1f, 0.4f, SynthEnv.Perc(0.14f, 0.001f), 0.8f);
                Synth.Clicks(b, S(ctx, 0.03f), sr, ctx.White, 7, 0.3f, 4200f, 0.45f, 691);
                Synth.Noise(b, S(ctx, 0.05f), sr, ctx.Pink, FilterType.Lowpass, 500f, 250f, 0.7f, 0.4f,
                            SynthEnv.Perc(0.15f, 0.004f), 0.6f, 692);
                return b;
            });
            Add("giant_death", SoundPriority.P1, SoundBus.CreatureBoss, 0.85f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.5f);
                Synth.Tone(b, 0, sr, OscType.Sine, 55f, 25f, 0.6f, SynthEnv.Perc(0.2f, 0.003f), 0.9f);
                Synth.Noise(b, 0, sr, ctx.Brown, FilterType.Lowpass, 350f, 150f, 0.7f, 0.5f,
                            SynthEnv.Perc(0.18f, 0.003f), 0.8f, 701);
                Synth.Voice(b, S(ctx, 0.2f), sr, 48f, 30f, 1.2f, 0.7f, 0.8f, 200f, 320f, 8f);
                return b;
            });
            Add("throw_whistle", SoundPriority.P2, SoundBus.SfxWorld, 0.35f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.4f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1500f, 900f, 2.5f, 0.35f,
                            SynthEnv.Pad(0.05f, 0.7f, 0.12f, 0.08f), 0.6f, 711);
                return b;
            }, track: true);
            // §4: игрок
            Add("hero_hurt", SoundPriority.P0, SoundBus.SfxPlayer, 0.7f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.22f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 700f, 400f, 0.7f, 0.1f,
                            SynthEnv.Perc(0.035f, 0.001f), 0.9f, 721);
                Synth.Voice(b, S(ctx, 0.02f), sr, 150f, 110f, 0.15f, 0.05f, 0.7f, 500f, 800f, 0f);
                return b;
            });
            Add("hero_cough", SoundPriority.P1, SoundBus.SfxPlayer, 0.5f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.35f);
                Synth.Voice(b, 0, sr, 160f, 130f, 0.12f, 0.3f, 0.6f, 500f, 750f, 14f);
                Synth.Voice(b, S(ctx, 0.18f), sr, 155f, 125f, 0.12f, 0.3f, 0.55f, 500f, 750f, 14f);
                return b;
            });
            Add("heartbeat", SoundPriority.P1, SoundBus.SfxPlayer, 0.3f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.1f);
                Synth.Tone(b, 0, sr, OscType.Sine, 55f, 48f, 0.09f, SynthEnv.Perc(0.035f, 0.002f), 0.9f);
                Synth.Tone(b, S(ctx, 0.16f), sr, OscType.Sine, 52f, 46f, 0.08f, SynthEnv.Perc(0.03f, 0.002f), 0.7f);
                return b;
            });
            Add("hero_death", SoundPriority.P0, SoundBus.SfxPlayer, 0.8f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.7f);
                Synth.Tone(b, 0, sr, OscType.Sine, 120f, 50f, 0.4f, SynthEnv.Perc(0.15f, 0.003f), 0.8f);
                Synth.Voice(b, S(ctx, 0.05f), sr, 140f, 80f, 0.4f, 0.1f, 0.7f, 450f, 600f, 0f);
                Synth.Noise(b, S(ctx, 0.2f), sr, ctx.Pink, FilterType.Lowpass, 400f, 200f, 0.7f, 0.3f,
                            SynthEnv.Perc(0.11f, 0.004f), 0.6f, 731);
                return b;
            });
            Add("clone_spawn", SoundPriority.P2, SoundBus.SfxPlayer, 0.35f, 0.25f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.16f);
                Synth.Voice(b, 0, sr, 130f, 135f, 0.12f, 0.02f, 0.7f, 500f, 750f, 0f);
                return b;
            });
            Add("clone_death", SoundPriority.P1, SoundBus.SfxPlayer, 0.5f, 0.25f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.35f);
                Synth.Voice(b, 0, sr, 140f, 100f, 0.2f, 0.05f, 0.7f, 500f, 700f, 0f);
                Synth.Noise(b, S(ctx, 0.08f), sr, ctx.Pink, FilterType.Lowpass, 400f, 250f, 0.7f, 0.2f,
                            SynthEnv.Perc(0.07f, 0.003f), 0.7f, 741);
                return b;
            });
        }

        // ---------------------------------------------------------------
        // §5. Боссы и БТС; §6. Интерфейс и разрушения мира
        // ---------------------------------------------------------------
        static void BuildBosses()
        {
            const SoundBus CB = SoundBus.CreatureBoss;
            Add("bts_warning", SoundPriority.P0, SoundBus.UI, 0.5f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.85f);
                float[] f = { 520f, 546f, 572f };
                for (int i = 0; i < 3; i++)
                    Synth.Tone(b, S(ctx, i * 0.3f), sr, OscType.Square, f[i], f[i], 0.18f,
                               new SynthEnv(0.005f, 0.7f, 0.05f, 0.02f), 0.5f);
                return b;
            });
            Add("bts_wave_end", SoundPriority.P0, SoundBus.UI, 0.3f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.25f);
                Synth.Tone(b, 0, sr, OscType.Sine, 440f, 440f, 0.08f, SynthEnv.Perc(0.03f, 0.003f), 0.6f);
                Synth.Tone(b, S(ctx, 0.12f), sr, OscType.Sine, 440f, 440f, 0.08f, SynthEnv.Perc(0.03f), 0.5f);
                return b;
            });
            Add("boss_gong", SoundPriority.P0, SoundBus.UI, 0.8f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.9f);
                Synth.Tone(b, 0, sr, OscType.Sine, 70f, 40f, 0.8f, SynthEnv.Perc(0.3f, 0.002f), 0.9f);
                Synth.Fm(b, 0, sr, 300f, 90f, 3f, 0.5f, 0.5f, SynthEnv.Perc(0.18f, 0.001f), 0.4f);
                return b;
            });
            Add("boss_gong_up", SoundPriority.P0, SoundBus.UI, 0.6f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.7f);
                Synth.Tone(b, 0, sr, OscType.Sine, 60f, 90f, 0.6f, SynthEnv.Perc(0.22f, 0.002f), 0.8f);
                Synth.Fm(b, 0, sr, 320f, 100f, 2.5f, 0.5f, 0.4f, SynthEnv.Perc(0.15f), 0.3f);
                return b;
            });
            Add("dancer_appear", SoundPriority.P1, CB, 0.55f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.3f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 900f, 900f, 1f, 1.2f,
                            SynthEnv.Pad(0.2f, 0.5f, 0.4f, 0.3f), 0.6f, 801);
                Synth.Noise(b, S(ctx, 0.9f), sr, ctx.Pink, FilterType.Lowpass, 400f, 300f, 0.7f, 0.35f,
                            SynthEnv.Pad(0.05f, 0.5f, 0.12f, 0.1f), 0.35f, 802);
                return b;
            });
            Add("dancer_ding", SoundPriority.P0, CB, 0.3f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.17f);
                Synth.Fm(b, 0, sr, 1800f, 200f, 2f, 0f, 0.15f, SynthEnv.Perc(0.055f, 0.001f), 0.8f);
                return b;
            });
            Add("dancer_light_hit", SoundPriority.P0, CB, 0.55f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.2f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 5000f, 5000f, 0.7f, 0.1f,
                            SynthEnv.Perc(0.035f, 0.0005f), 0.8f, 811);
                Synth.Tone(b, S(ctx, 0.02f), sr, OscType.Sine, 90f, 50f, 0.15f, SynthEnv.Perc(0.055f), 0.6f);
                return b;
            });
            Add("hammer_appear", SoundPriority.P1, CB, 0.6f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.9f);
                Synth.Fm(b, 0, sr, 400f, 130f, 3f, 1f, 0.8f, SynthEnv.Pad(0.05f, 0.5f, 0.3f, 0.15f), 0.4f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 800f, 500f, 0.7f, 0.8f,
                            SynthEnv.Pad(0.05f, 0.5f, 0.3f, 0.15f), 0.5f, 821);
                return b;
            });
            Add("hammer_telegraph", SoundPriority.P0, CB, 0.55f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.95f);
                Synth.Voice(b, 0, sr, 60f, 75f, 0.9f, 0.65f, 0.8f, 250f, 420f, 9f);
                Synth.Tone(b, S(ctx, 0.3f), sr, OscType.Sawtooth, 70f, 85f, 0.5f,
                           SynthEnv.Pad(0.1f, 0.5f, 0.2f, 0.1f), 0.15f, 5f, 0.04f);
                return b;
            });
            Add("hammer_slam", SoundPriority.P1, CB, 0.9f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.75f);
                Synth.Tone(b, 0, sr, OscType.Sine, 55f, 24f, 0.5f, SynthEnv.Perc(0.18f, 0.002f), 1f);
                Synth.Noise(b, 0, sr, ctx.Brown, FilterType.Lowpass, 350f, 150f, 0.7f, 0.5f,
                            SynthEnv.Perc(0.18f, 0.003f), 0.9f, 831);
                Synth.Clicks(b, S(ctx, 0.02f), sr, ctx.White, 5, 0.2f, 1500f, 0.35f, 832);
                Synth.Noise(b, S(ctx, 0.15f), sr, ctx.Brown, FilterType.Lowpass, 250f, 120f, 0.7f, 0.4f,
                            SynthEnv.Perc(0.15f, 0.005f), 0.4f, 833);
                return b;
            });
            Add("sower_appear", SoundPriority.P1, CB, 0.5f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.1f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 1200f, 1000f, 1f, 1f,
                            SynthEnv.Pad(0.2f, 0.5f, 0.35f, 0.25f), 0.6f, 841);
                Synth.Voice(b, S(ctx, 0.2f), sr, 70f, 60f, 0.7f, 0.6f, 0.5f, 280f, 480f, 9f);
                return b;
            });
            Add("sower_exhale", SoundPriority.P1, CB, 0.55f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.85f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 2000f, 1700f, 1.2f, 0.8f,
                            SynthEnv.Pad(0.1f, 0.6f, 0.3f, 0.2f), 0.7f, 851);
                return b;
            });
            Add("kombat_appear", SoundPriority.P1, CB, 0.5f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.9f);
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 600f, 900f, 0.4f, SynthEnv.Pad(0.05f, 0.7f, 0.15f, 0.05f), 0.35f);
                Synth.Tone(b, S(ctx, 0.4f), sr, OscType.Sawtooth, 900f, 600f, 0.4f, SynthEnv.Pad(0.05f, 0.7f, 0.15f, 0.08f), 0.35f);
                Synth.Fm(b, S(ctx, 0.75f), sr, 1100f, 300f, 2.5f, 0f, 0.12f, SynthEnv.Perc(0.04f), 0.4f);
                return b;
            });
            Add("kombat_canister", SoundPriority.P2, CB, 0.45f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.5f);
                Synth.Clicks(b, 0, sr, ctx.White, 6, 0.45f, 1600f, 0.4f, 861);
                Synth.Fm(b, 0, sr, 800f, 220f, 2f, 1f, 0.45f, SynthEnv.Pad(0.03f, 0.5f, 0.18f, 0.1f), 0.25f);
                return b;
            });
            Add("razdel_appear", SoundPriority.P1, CB, 0.55f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.7f);
                Synth.Fm(b, 0, sr, 1100f, 300f, 3f, 1f, 0.5f, SynthEnv.Pad(0.03f, 0.5f, 0.2f, 0.12f), 0.5f);
                Synth.Tone(b, S(ctx, 0.45f), sr, OscType.Sine, 170f, 90f, 0.08f, SynthEnv.Perc(0.03f), 0.6f);
                return b;
            });
            Add("razdel_bait", SoundPriority.P1, CB, 0.5f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.15f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 500f, 300f, 0.7f, 0.1f,
                            SynthEnv.Perc(0.04f, 0.002f), 0.9f, 871);
                return b;
            });
            Add("razdel_hook", SoundPriority.P0, CB, 0.6f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.4f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1900f, 1300f, 2f, 0.2f,
                            SynthEnv.Pad(0.03f, 0.6f, 0.08f, 0.05f), 0.6f, 881);
                Synth.Fm(b, S(ctx, 0.18f), sr, 900f, 250f, 3f, 0f, 0.12f, SynthEnv.Perc(0.045f, 0.001f), 0.6f);
                return b;
            });
            Add("fazan_appear", SoundPriority.P1, CB, 0.5f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.8f);
                Synth.Tone(b, 0, sr, OscType.Sine, 50f, 50f, 0.7f, SynthEnv.Pad(0.25f, 0.7f, 0.25f, 0.15f), 0.35f);
                Synth.Tone(b, 0, sr, OscType.Sine, 100f, 100f, 0.7f, SynthEnv.Pad(0.25f, 0.5f, 0.25f, 0.15f), 0.15f);
                Synth.Noise(b, S(ctx, 0.5f), sr, ctx.White, FilterType.Highpass, 3500f, 3500f, 0.7f, 0.15f,
                            SynthEnv.Perc(0.05f), 0.4f, 891, 60f, 0.8f);
                return b;
            });
            Add("fazan_telegraph", SoundPriority.P0, CB, 0.6f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.65f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Highpass, 3000f, 4200f, 0.7f, 0.6f,
                            new SynthEnv(0.5f, 0f, 0.15f, 0.03f), 0.7f, 901, 60f, 0.85f);
                return b;
            });
            Add("glavr_appear", SoundPriority.P1, CB, 0.45f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.2f);
                Synth.Tone(b, 0, sr, OscType.Sine, 1100f, 1100f, 0.07f, SynthEnv.Perc(0.03f, 0.002f), 0.6f);
                Synth.Tone(b, S(ctx, 0.6f), sr, OscType.Sine, 1100f, 1100f, 0.05f, SynthEnv.Perc(0.02f), 0.4f);
                Synth.Tone(b, S(ctx, 0.75f), sr, OscType.Sine, 1100f, 1100f, 0.05f, SynthEnv.Perc(0.02f), 0.45f);
                Synth.Tone(b, S(ctx, 0.95f), sr, OscType.Sine, 1100f, 1100f, 0.05f, SynthEnv.Perc(0.02f), 0.4f);
                return b;
            });
            Add("glavr_revive", SoundPriority.P1, CB, 0.5f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.6f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 2600f, 2600f, 2.5f, 0.02f,
                            SynthEnv.Perc(0.006f), 0.6f, 911);
                Synth.Voice(b, S(ctx, 0.08f), sr, 80f, 130f, 0.45f, 0.6f, 0.7f, 320f, 650f, 11f);
                return b;
            });
            Add("glavr_dash", SoundPriority.P0, CB, 0.55f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.35f);
                Synth.Fm(b, 0, sr, 2600f, 700f, 2.5f, 0f, 0.08f, SynthEnv.Perc(0.03f, 0.001f), 0.6f);
                Synth.Noise(b, S(ctx, 0.15f), sr, ctx.White, FilterType.Bandpass, 2400f, 2400f, 2f, 0.15f,
                            SynthEnv.Pad(0.02f, 0.6f, 0.05f, 0.04f), 0.6f, 921);
                return b;
            });
            Add("weak_glass_break", SoundPriority.P1, SoundBus.SfxWorld, 0.55f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.3f);
                Synth.Fm(b, 0, sr, 3400f, 1100f, 4f, 1f, 0.15f, SynthEnv.Perc(0.05f, 0.0005f), 0.8f);
                Synth.Clicks(b, 0, sr, ctx.White, 7, 0.25f, 4300f, 0.45f, 931);
                return b;
            });
            Add("weak_metal_break", SoundPriority.P1, SoundBus.SfxWorld, 0.6f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.35f);
                Synth.Fm(b, 0, sr, 700f, 200f, 5f, 1f, 0.3f, SynthEnv.Perc(0.11f, 0.001f), 0.85f);
                Synth.Clicks(b, S(ctx, 0.02f), sr, ctx.White, 4, 0.25f, 2400f, 0.35f, 941);
                return b;
            });
        }

        static void BuildUiAndWorld()
        {
            const SoundBus UI = SoundBus.UI;
            Add("ui_click", SoundPriority.P0, UI, 0.35f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.05f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 2400f, 2400f, 2f, 0.02f,
                            SynthEnv.Perc(0.006f, 0.0005f), 0.8f, 951);
                Synth.Tone(b, 0, sr, OscType.Sine, 700f, 700f, 0.03f, SynthEnv.Perc(0.011f), 0.5f);
                return b;
            });
            Add("ui_panel_open", SoundPriority.P0, UI, 0.3f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.1f);
                Synth.Tone(b, 0, sr, OscType.Sine, 500f, 900f, 0.08f, SynthEnv.Pad(0.02f, 0.5f, 0.03f, 0.02f), 0.6f);
                return b;
            });
            Add("ui_panel_close", SoundPriority.P0, UI, 0.3f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.1f);
                Synth.Tone(b, 0, sr, OscType.Sine, 900f, 500f, 0.08f, SynthEnv.Pad(0.02f, 0.5f, 0.03f, 0.02f), 0.6f);
                return b;
            });
            Add("ui_pause_on", SoundPriority.P0, UI, 0.3f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.09f);
                Synth.Tone(b, 0, sr, OscType.Sine, 600f, 300f, 0.07f, SynthEnv.Pad(0.01f, 0.5f, 0.03f, 0.02f), 0.6f);
                return b;
            });
            Add("ui_pause_off", SoundPriority.P0, UI, 0.3f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.09f);
                Synth.Tone(b, 0, sr, OscType.Sine, 300f, 600f, 0.07f, SynthEnv.Pad(0.01f, 0.5f, 0.03f, 0.02f), 0.6f);
                return b;
            });
            Add("ui_weapon_fly", SoundPriority.P0, UI, 0.4f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.4f);
                Synth.Noise(b, 0, sr, ctx.White, FilterType.Bandpass, 1500f, 2200f, 2.5f, 0.35f,
                            SynthEnv.Pad(0.08f, 0.6f, 0.12f, 0.08f), 0.6f, 961);
                return b;
            });
            Add("ui_weapon_get", SoundPriority.P0, UI, 0.55f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.2f);
                Synth.Fm(b, 0, sr, 1400f, 380f, 3f, 0f, 0.08f, SynthEnv.Perc(0.03f, 0.001f), 0.7f);
                Synth.Tone(b, S(ctx, 0.05f), sr, OscType.Sine, 300f, 500f, 0.1f,
                           SynthEnv.Pad(0.02f, 0.5f, 0.04f, 0.03f), 0.5f);
                return b;
            });
            Add("ui_bonus_hp", SoundPriority.P0, UI, 0.45f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.2f);
                Synth.Tone(b, 0, sr, OscType.Sine, 400f, 600f, 0.16f, SynthEnv.Pad(0.03f, 0.6f, 0.06f, 0.05f), 0.7f);
                return b;
            });
            Add("ui_bonus_boost", SoundPriority.P0, UI, 0.45f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.18f);
                Synth.Fm(b, 0, sr, 1800f, 450f, 2.5f, 0f, 0.1f, SynthEnv.Perc(0.04f, 0.001f), 0.6f);
                Synth.Tone(b, S(ctx, 0.04f), sr, OscType.Sine, 500f, 750f, 0.1f,
                           SynthEnv.Pad(0.02f, 0.5f, 0.04f, 0.03f), 0.45f);
                return b;
            });
            Add("defeat_sting", SoundPriority.P0, UI, 0.6f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 1.1f);
                float[] f = { 220f, 185f, 147f };
                for (int i = 0; i < 3; i++)
                    Synth.Tone(b, S(ctx, i * 0.32f), sr, OscType.Sine, f[i], f[i] * 0.97f, 0.34f,
                               SynthEnv.Pad(0.01f, 0.3f, 0.14f, 0.1f), 0.6f);
                return b;
            });
            Add("victory_chord", SoundPriority.P0, UI, 0.5f, 0f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.45f);
                Synth.Tone(b, 0, sr, OscType.Sine, 523f, 523f, 0.4f, SynthEnv.Pad(0.01f, 0.4f, 0.16f, 0.12f), 0.55f);
                Synth.Tone(b, 0, sr, OscType.Sine, 784f, 784f, 0.4f, SynthEnv.Pad(0.01f, 0.4f, 0.16f, 0.12f), 0.5f);
                return b;
            });
            // Разрушения мира (события модуля Destruction; вызовы — публичный API AudioDirector)
            Add("column_collapse", SoundPriority.P1, SoundBus.SfxWorld, 0.7f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.6f);
                Synth.Noise(b, 0, sr, ctx.Brown, FilterType.Lowpass, 600f, 200f, 0.7f, 0.5f,
                            SynthEnv.Perc(0.18f, 0.003f), 0.95f, 971);
                Synth.Clicks(b, S(ctx, 0.05f), sr, ctx.White, 6, 0.4f, 2600f, 0.35f, 972);
                return b;
            });
            Add("gate_fall", SoundPriority.P1, SoundBus.SfxWorld, 0.7f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.6f);
                Synth.Fm(b, 0, sr, 600f, 170f, 3f, 1.5f, 0.4f, SynthEnv.Pad(0.02f, 0.5f, 0.16f, 0.1f), 0.6f);
                Synth.Tone(b, S(ctx, 0.3f), sr, OscType.Sine, 140f, 70f, 0.08f, SynthEnv.Perc(0.03f), 0.7f);
                Synth.Tone(b, S(ctx, 0.42f), sr, OscType.Sine, 120f, 65f, 0.07f, SynthEnv.Perc(0.026f), 0.55f);
                Synth.Noise(b, S(ctx, 0.28f), sr, ctx.Pink, FilterType.Lowpass, 500f, 250f, 0.7f, 0.25f,
                            SynthEnv.Perc(0.09f, 0.004f), 0.5f, 981);
                return b;
            });
            Add("gate_lock_break", SoundPriority.P1, SoundBus.SfxWorld, 0.65f, 1f, 0f, true, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.2f);
                Synth.Fm(b, 0, sr, 1600f, 420f, 4.5f, 0f, 0.14f, SynthEnv.Perc(0.05f, 0.0005f), 0.9f);
                Synth.Clicks(b, S(ctx, 0.02f), sr, ctx.White, 3, 0.12f, 3000f, 0.4f, 991);
                return b;
            });
            Add("gate_rise", SoundPriority.P2, SoundBus.SfxWorld, 0.5f, 1f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.9f);
                Synth.Tone(b, 0, sr, OscType.Sine, 80f, 80f, 0.75f, SynthEnv.Pad(0.08f, 0.6f, 0.3f, 0.15f), 0.5f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 400f, 500f, 0.7f, 0.75f,
                            SynthEnv.Pad(0.08f, 0.5f, 0.3f, 0.15f), 0.4f, 1001);
                Synth.Fm(b, S(ctx, 0.78f), sr, 1300f, 350f, 3f, 0f, 0.08f, SynthEnv.Perc(0.03f), 0.6f);
                return b;
            });
            Add("aim_shift", SoundPriority.P3, SoundBus.SfxPlayer, 0.15f, 0.25f, 0.05f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.06f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Bandpass, 1000f, 1000f, 1.5f, 0.05f,
                            SynthEnv.Pad(0.01f, 0.6f, 0.02f, 0.015f), 0.7f, 1011);
                return b;
            });
        }

        // ---------------------------------------------------------------
        // §7. Фон: сегменты 2–4 с для AmbientScheduler (не лупы-ноды)
        // ---------------------------------------------------------------
        static void BuildAmbient()
        {
            const SoundBus AMB = SoundBus.Amb;
            Add("amb_wind", SoundPriority.P3, AMB, 0.16f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 3.2f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 480f, 620f, 0.6f, 3.2f,
                            SynthEnv.Pad(0.6f, 0.75f, 1f, 0.6f), 0.85f, 1101, 0f, 0f, 0.85f);
                return b;
            });
            Add("amb_crowd", SoundPriority.P3, AMB, 0.1f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 3.2f);
                Synth.Voice(b, 0, sr, 68f, 62f, 3f, 0.5f, 0.5f, 260f, 420f, 8f);
                Synth.Voice(b, S(ctx, 0.7f), sr, 74f, 66f, 2.4f, 0.5f, 0.4f, 280f, 450f, 9f);
                return b;
            });
            Add("amb_rumble", SoundPriority.P3, AMB, 0.07f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.7f);
                Synth.Noise(b, 0, sr, ctx.Brown, FilterType.Lowpass, 250f, 120f, 0.7f, 0.6f,
                            SynthEnv.Pad(0.08f, 0.5f, 0.22f, 0.15f), 0.9f, 1111);
                return b;
            });
            Add("amb_crane_creak", SoundPriority.P3, AMB, 0.06f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.6f);
                Synth.Fm(b, 0, sr, 520f, 150f, 2f, 1f, 0.5f,
                         SynthEnv.Pad(0.08f, 0.5f, 0.2f, 0.12f), 0.5f);
                return b;
            });
            Add("amb_sign_creak", SoundPriority.P3, AMB, 0.05f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.5f);
                Synth.Tone(b, 0, sr, OscType.Sawtooth, 800f, 760f, 0.4f,
                           SynthEnv.Pad(0.06f, 0.5f, 0.16f, 0.1f), 0.2f, 7f, 0.05f);
                return b;
            });
            Add("amb_drip", SoundPriority.P3, AMB, 0.12f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.12f);
                Synth.Pluck(b, 0, sr, 1150f, 0.09f, 0.6f);
                return b;
            });
            Add("amb_hum50", SoundPriority.P3, AMB, 0.1f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 2.2f);
                Synth.Tone(b, 0, sr, OscType.Sine, 50f, 50f, 2.2f, SynthEnv.Pad(0.3f, 0.8f, 0.8f, 0.3f), 0.7f);
                Synth.Tone(b, 0, sr, OscType.Sine, 150f, 150f, 2.2f, SynthEnv.Pad(0.3f, 0.6f, 0.8f, 0.3f), 0.2f);
                return b;
            });
            Add("amb_monitor", SoundPriority.P3, AMB, 0.05f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 0.1f);
                Synth.Tone(b, 0, sr, OscType.Sine, 1100f, 1100f, 0.06f, SynthEnv.Perc(0.025f, 0.003f), 0.7f);
                return b;
            });
            Add("amb_dancer_seg", SoundPriority.P3, AMB, 0.09f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 2.4f);
                // ритм-секция зала: 4 басовые ноты, 100 BPM (такт 2.4 с), без мелодии
                float[] notes = { 55f, 55f, 65.4f, 49f };
                for (int i = 0; i < 4; i++)
                {
                    Synth.Tone(b, S(ctx, i * 0.6f), sr, OscType.Sine, notes[i], notes[i] * 0.98f, 0.3f,
                               SynthEnv.Perc(0.11f, 0.004f), 0.7f);
                    Synth.Noise(b, S(ctx, i * 0.6f + 0.3f), sr, ctx.White, FilterType.Bandpass, 1800f, 1800f, 1.5f,
                                0.03f, SynthEnv.Perc(0.01f), 0.3f, 1121 + i);
                }
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 500f, 450f, 0.7f, 2.4f,
                            SynthEnv.Pad(0.4f, 0.5f, 0.9f, 0.4f), 0.25f, 1125);
                return b;
            });
            Add("amb_vent", SoundPriority.P3, AMB, 0.05f, 0f, 0f, false, ctx =>
            {
                int sr = ctx.SampleRate;
                var b = B(ctx, 2.2f);
                Synth.Tone(b, 0, sr, OscType.Sine, 90f, 90f, 2.2f, SynthEnv.Pad(0.3f, 0.8f, 0.8f, 0.3f), 0.6f);
                Synth.Noise(b, 0, sr, ctx.Pink, FilterType.Lowpass, 700f, 650f, 0.7f, 2.2f,
                            SynthEnv.Pad(0.3f, 0.5f, 0.8f, 0.3f), 0.2f, 1131);
                return b;
            });
        }
    }
}
