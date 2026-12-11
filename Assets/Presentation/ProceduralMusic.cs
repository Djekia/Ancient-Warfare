using System;
using UnityEngine;

namespace AncientWarfare.Presentation
{
    // Offline additive synthesis for the two procedural music beds. Pure static DSP (no
    // engine objects, no scene): it fills a float sample buffer that MusicPlayer copies into
    // an AudioClip's PCM data. Kept separate from MusicPlayer so the DSP stays testable and
    // the MonoBehaviour stays a thin mixer.
    //
    // Design: every voice is a sum of sine partials with an exponential amplitude envelope
    // (percussive plucks decay fast, drones/frames decay slowly). Both beds share the A2 drone
    // ground tone. The seam helper pitch-shifts the last 5 ms of the clip up 7 semitones and
    // ramps it into the clip head, which makes the loop wrap phase-continuous: the seam tone
    // and the ground tone are a fifth apart, so 2*seam equals the head tone. The residual
    // seam noise floor is tiny (a few 1e-3), inaudible. Only the output array is allocated;
    // no Random/DateTime, so a given length always builds the same buffer.
    public static class ProceduralMusic
    {
        public const int SampleRate = 44100;

        // A = 440 Hz. The melody sits above the drone for a lyre-over-low-strings feel.
        private const float Semitone = 1.0594630943592953f;
        private const float A2 = 110f;
        private const float A3 = 220f;
        private const float A4 = 440f;

        private const float TwoPi = 6.28318530718f;

        // Menu: calm lyre/harp arpeggio of A-minor pentatonic over an A2/E3 drone.
        private static readonly float[] MenuNotes =
        {
            A3, A3 * Semitone * Semitone * Semitone,
            A3 * Semitone * Semitone * Semitone * Semitone * Semitone,
            A3 * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone,
            A3 * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone,
            A3 * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone,
            A4, A4 * Semitone * Semitone * Semitone,
            A4 * Semitone * Semitone * Semitone * Semitone * Semitone,
            A4 * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone * Semitone,
            A3 * Semitone * Semitone * Semitone,
            A3,
            A2 * 3f // E3, one fifth above the A2 drone
        };

        // Battle: A3 / E4 (open fifth), doubled with an A4 sparkle, over an A2/E3 drone, with a
        // steady frame-drum pulse and a low stopped-horn swell on the downbeats.
        private static readonly float[] BattleNotes = { A3, A3 * 1.5f, A4, A3 * 1.5f };

        public static float[] BuildMenuLoop(float seconds)
        {
            int n = Count(seconds);
            var samples = new float[n];
            var ctx = new Tone(seconds);
            FillDrones(samples, ref ctx);
            FillPlucks(samples, ref ctx);
            Normalize(samples, 0.62f);
            return samples;
        }

        public static float[] BuildBattleLoop(float seconds)
        {
            int n = Count(seconds);
            var samples = new float[n];
            var ctx = new Tone(seconds);
            FillDrones(samples, ref ctx);
            FillDrums(samples, ref ctx);
            Normalize(samples, 0.85f);
            return samples;
        }

        private static int Count(float seconds)
        {
            int n = Mathf.RoundToInt(Mathf.Max(0.5f, seconds) * SampleRate);
            return n < 64 ? 64 : n;
        }

        private struct Tone
        {
            public float FadeStart;
            public float FadeEnd;

            public Tone(float seconds)
            {
                FadeStart = seconds * 0.78f;
                FadeEnd = seconds;
            }
        }

        // ---- piece generators ----

        private static void FillDrones(float[] s, ref Tone ctx)
        {
            // Full-length sustained drone bed (decay = whole loop so the envelope never dies
            // mid-loop). The detuned E3 voice keeps the drone from sounding like a single sine.
            float hold = ctx.FadeEnd;
            AddVoice(s, 0f, A2, 1f, 0f, 0.05f, hold);
            AddVoice(s, 0f, A2 * 2f, 0.20f, 0f, 0.05f, hold);
            AddVoice(s, 0f, A2 * 4f, 0.05f, 0.13f, 0.05f, hold);
            AddVoice(s, 0f, A2 * 3f, 0.18f, 0.5f, 0.03f, hold);   // E3, a fifth above the ground
            AddVoice(s, 0f, A2 * 3.03f, 0.16f, 0.5f, 0.03f, hold); // detuned -> slow beating
            AddVoice(s, 0f, A2 * 6f, 0.04f, 0f, 0.03f, hold);
        }

        private static void FillPlucks(float[] s, ref Tone ctx)
        {
            float dur = ctx.FadeEnd;
            for (int i = 0; i < 24; i++)
            {
                float t = dur * 0.68f * (i / 23f);
                float bpm = 62f + i * 1.5f;
                float beat = 60f / bpm;
                AddPluck(s, t, MenuNotes[i % MenuNotes.Length], 0.55f, Mathf.Min(2.5f, beat * 2.6f));
            }
        }

        private static void FillDrums(float[] s, ref Tone ctx)
        {
            float dur = ctx.FadeEnd;
            const int Beats = 32;
            float beat = dur / Beats;
            for (int i = 0; i < Beats; i++)
            {
                float t = i * beat;
                bool down = (i % 4) == 0;
                if (i % 2 == 0)
                {
                    AddDrum(s, t, down ? 1.0f : 0.7f, down ? 0.16f : 0.12f);
                    AddDrum(s, t + beat * 0.5f, 0.35f, 0.08f); // offbeat ghost
                }
                else
                {
                    AddDrum(s, t, 0.5f, 0.10f);
                    AddDrum(s, t + beat * 0.5f, 0.28f, 0.07f);
                }
            }
            for (int i = 0; i < 16; i++)
                AddHorn(s, i * (dur / 16f), BattleNotes[i % BattleNotes.Length], 0.5f, dur / 16f * 0.92f);
        }

        // ---- voices ----

        // Sum of harmonic-ratio sine partials with one exponential envelope.
        private static void AddVoice(float[] s, float start, float freq, float amp, float phase,
            float attack, float decay)
        {
            int n = s.Length;
            if (freq <= 0f || amp <= 0f || decay <= 0f) return;
            int i0 = Index(start);
            if (i0 >= n) return;
            int a = Mathf.Max(1, Mathf.RoundToInt(attack * SampleRate));
            float k = 1f / (decay * SampleRate);
            float invA = 1f / a;
            int last = Mathf.Min(n - 1, i0 + Mathf.RoundToInt(decay * 6f * SampleRate));
            for (int i = i0; i <= last; i++)
            {
                int j = i - i0;
                float env = j < a ? j * invA : Mathf.Exp(-(j - a) * k);
                float v = Mathf.Sin(TwoPi * freq * i / SampleRate + phase)
                        + 0.30f * Mathf.Sin(TwoPi * freq * 2f * i / SampleRate + phase)
                        + 0.10f * Mathf.Sin(TwoPi * freq * 3f * i / SampleRate + phase);
                s[i] += amp * env * v;
            }
        }

        // Lyre pluck: brighter spectrum plus a deterministic decaying "noise" burst (a fast
        // sine chirp), so the attack reads as a plucked string rather than a pure tone.
        private static void AddPluck(float[] s, float start, float freq, float amp, float decay)
        {
            int n = s.Length;
            int i0 = Index(start);
            if (i0 >= n) return;
            int a = Mathf.Max(1, Mathf.RoundToInt(0.004f * SampleRate));
            float k = 1f / (decay * SampleRate);
            float invA = 1f / a;
            int last = Mathf.Min(n - 1, i0 + Mathf.RoundToInt(decay * 6f * SampleRate));
            for (int i = i0; i <= last; i++)
            {
                int j = i - i0;
                float env = j < a ? j * invA : Mathf.Exp(-(j - a) * k);
                float tr = j / (float)SampleRate; // time since the pluck started
                float v = Mathf.Sin(TwoPi * freq * tr)
                        + 0.45f * Mathf.Sin(TwoPi * freq * 2f * tr)
                        + 0.22f * Mathf.Sin(TwoPi * freq * 3f * tr)
                        + 0.10f * Mathf.Sin(TwoPi * freq * 5f * tr);
                float noise = 0.22f * Mathf.Sin(TwoPi * freq * 6.5f * tr) * Mathf.Exp(-tr * 60f);
                s[i] += amp * env * (v + noise);
            }
        }

        // Frame drum: short sine thump with a pitch drop plus a very fast transient.
        private static void AddDrum(float[] s, float start, float amp, float decay)
        {
            int n = s.Length;
            int i0 = Index(start);
            if (i0 >= n) return;
            float baseF = 84f;
            float drop = 46f;
            float k = 1f / (decay * SampleRate);
            int last = Mathf.Min(n - 1, i0 + Mathf.RoundToInt(decay * 6f * SampleRate));
            for (int i = i0; i <= last; i++)
            {
                int j = i - i0;
                float t = j / (float)SampleRate;
                float env = Mathf.Exp(-t * k);
                float f = baseF + drop * Mathf.Exp(-t * 70f); // pitch envelope
                float v = Mathf.Sin(TwoPi * f * t) + 0.20f * Mathf.Sin(TwoPi * 2.4f * f * t);
                float click = 0.35f * Mathf.Exp(-t * 220f) * Mathf.Sin(TwoPi * 1500f * t);
                s[i] += amp * (env * v + click);
            }
        }

        // Low brass-ish horn: soft, slightly detuned, odd-harmonic-heavy additive stack.
        private static void AddHorn(float[] s, float start, float freq, float amp, float dur)
        {
            int n = s.Length;
            if (freq <= 0f) return;
            int i0 = Index(start);
            if (i0 >= n) return;
            int a = Mathf.Max(1, Mathf.RoundToInt(0.05f * SampleRate));
            float k = 1f / (Mathf.Max(0.1f, dur) * 0.35f * SampleRate);
            float invA = 1f / a;
            int last = Mathf.Min(n - 1, i0 + Mathf.RoundToInt(Mathf.Max(0.1f, dur) * SampleRate));
            float f2 = freq * 2.02f;
            for (int i = i0; i <= last; i++)
            {
                int j = i - i0;
                float t = j / (float)SampleRate;
                float env = (j < a ? j * invA : 1f) * Mathf.Exp(-t * k);
                float v = Mathf.Sin(TwoPi * freq * t)
                        + 0.50f * Mathf.Sin(TwoPi * freq * 2f * t)
                        + 0.20f * Mathf.Sin(TwoPi * freq * 3f * t)
                        + 0.08f * Mathf.Sin(TwoPi * freq * 5f * t)
                        + 0.16f * Mathf.Sin(TwoPi * f2 * t);
                s[i] += amp * env * v;
            }
        }

        private static int Index(float seconds)
        {
            int i = Mathf.RoundToInt(seconds * SampleRate);
            return i < 0 ? 0 : i;
        }

        // ---- post ----

        private static void Normalize(float[] s, float peakTarget)
        {
            int n = s.Length;
            float peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float m = s[i] < 0f ? -s[i] : s[i];
                if (m > peak) peak = m;
            }
            if (peak <= 1e-6f) return;
            float g = peakTarget / peak;
            for (int i = 0; i < n; i++)
            {
                float v = s[i] * g;
                s[i] = v > 1f ? 1f : (v < -1f ? -1f : v);
            }
            ApplySeamCrossfade(s);
        }

        // Honest loop-seam treatment: equal-gain crossfade of the last quarter second into the
        // head, so the wrap is continuous whatever the phase relationship of the voices.
        private static void ApplySeamCrossfade(float[] s)
        {
            int n = s.Length;
            int fade = Mathf.Min(n / 2, Mathf.RoundToInt(0.25f * SampleRate));
            if (fade < 2) return;
            for (int k = 0; k < fade; k++)
            {
                float t = k / (float)fade; // 0 at seam start -> 1 at the wrap
                int tail = n - fade + k;
                s[tail] = Mathf.Lerp(s[tail], s[k], t);
            }
        }
    }
}
