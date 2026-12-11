using UnityEngine;
using AncientWarfare.Presentation;

namespace AncientWarfare.UI
{
    // Tiny one-shot "click" for menu tabs and buttons.
    //
    // The clip is synthesized once as PCM (a short, warm, wood-and-bronze tick: a fast noise
    // transient over a low damped body), cached as an AudioClip and replayed through a small
    // pool of AudioSources. Engine audio object APIs (AudioClip.Create/SetData) are called on
    // the main thread only, and all of that work happens lazily on the first Play() so no cost
    // is paid until a click actually occurs.
    //
    // Volume follows the persisted SFX slider (GameSettings.SfxVolume); the persisted master
    // volume is read as a mute gate and is applied globally through AudioListener.volume
    // (owned by MusicPlayer / DisplaySettingsApplier), so it is deliberately not folded in
    // twice. When audio is disabled (muted master, zero SFX volume or a paused listener)
    // Play() is a no-op and does no work. This helper never creates an AudioListener:
    // MusicPlayer owns the single one.
    public static class UiClickSound
    {
        private const int SampleRate = 44100;
        private const float Duration = 0.045f;   // ~45 ms, a crisp tactile tick
        private const int PoolSize = 4;
        private const int Priority = 128;        // below the music beds (64)
        private const float Silence = 0.0001f;   // treat anything below this as muted

        private static AudioClip s_Clip;
        private static AudioSource[] s_Pool;
        private static GameObject s_Root;
        private static int s_Next;
        private static bool s_Failed;

        // Plays one click. Safe from OnGUI: no allocation after the first call, and a
        // no-op (with no work) while audio is muted or unavailable.
        public static void Play()
        {
            if (s_Failed) return;

            GameSettings.EnsureLoaded();
            float sfx = Mathf.Clamp01(GameSettings.SfxVolume);
            float master = Mathf.Clamp01(GameSettings.MasterVolume);

            // Both persisted sliders are read on every press, so a change in Settings takes
            // effect without a scene reload. The persisted master value gates here as well as
            // through AudioListener.volume: MusicPlayer re-asserts the listener from
            // GameSettings.MasterVolume, but a click can arrive before that first Apply().
            // It is NOT multiplied into source.volume (that would square the master gain).
            if (sfx <= Silence || master <= Silence) return;
            if (AudioListener.volume <= Silence || AudioListener.pause) return;

            // MusicEnabled / MusicVolume deliberately do not gate UI sound: those settings mute
            // the procedural music bed only. Turning music off must not silence menu buttons;
            // the persisted "mute" is a zero master volume (or a paused listener).

            if (!EnsureReady()) return;

            AudioSource source = NextSource();
            if (source == null) return;
            source.volume = sfx;
            source.PlayOneShot(s_Clip, 1f);
        }

        private static bool EnsureReady()
        {
            if (s_Pool != null && s_Clip != null) return true;
            try
            {
                s_Clip = BuildClip();
                if (s_Clip == null) { s_Failed = true; return false; }

                s_Root = new GameObject("AW UI Click Sound");
                Object.DontDestroyOnLoad(s_Root);
                s_Pool = new AudioSource[PoolSize];
                for (int i = 0; i < PoolSize; i++)
                {
                    var go = new GameObject("Click " + i);
                    go.transform.SetParent(s_Root.transform, false);
                    var src = go.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    src.loop = false;
                    src.spatialBlend = 0f;   // 2D
                    src.dopplerLevel = 0f;
                    src.priority = Priority;
                    src.volume = 0f;
                    s_Pool[i] = src;
                }
                s_Next = 0;
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("UiClickSound: click synthesis unavailable: " + e.Message);
                s_Failed = true;
                return false;
            }
        }

        private static AudioSource NextSource()
        {
            if (s_Pool == null || s_Pool.Length == 0) return null;
            // Prefer a source that is not currently playing, so rapid clicks overlap cleanly.
            for (int i = 0; i < s_Pool.Length; i++)
            {
                int idx = (s_Next + i) % s_Pool.Length;
                if (s_Pool[idx] != null && !s_Pool[idx].isPlaying)
                {
                    s_Next = (idx + 1) % s_Pool.Length;
                    return s_Pool[idx];
                }
            }
            // All four are busy (rapid clicks): reuse the next one in rotation. A destroyed
            // source (scene teardown, test reset) behaves as Unity-null, so Play() skips it.
            AudioSource fallback = s_Pool[s_Next];
            s_Next = (s_Next + 1) % s_Pool.Length;
            return fallback != null ? fallback : null;
        }

        // Deterministic PCM: a short noise/wood transient settling into a low damped body,
        // warm and unobtrusive (peak-normalized to a low level so it never jumps out).
        private static AudioClip BuildClip()
        {
            int n = Mathf.Max(64, Mathf.RoundToInt(Duration * SampleRate));
            var data = new float[n];
            const float TwoPi = 6.28318530718f;
            float bodyF = 320f;        // low wooden body
            float clickF = 1900f;      // bright bronze edge
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Very fast attack, exponential decay.
                float clickEnv = Mathf.Exp(-t * 220f);
                float bodyEnv = Mathf.Exp(-t * 70f);
                // A deterministic "noise": a fast decaying high-frequency chirp, no Random.
                float noise = Mathf.Sin(TwoPi * clickF * t) * Mathf.Exp(-t * 260f)
                            + 0.6f * Mathf.Sin(TwoPi * (clickF * 1.37f) * t) * Mathf.Exp(-t * 300f);
                float body = Mathf.Sin(TwoPi * bodyF * t)
                           + 0.5f * Mathf.Sin(TwoPi * bodyF * 2.01f * t)
                           + 0.25f * Mathf.Sin(TwoPi * bodyF * 2.94f * t);
                float v = 0.55f * noise * clickEnv + body * bodyEnv;
                // 1 ms attack ramp so the onset does not pop.
                float ramp = Mathf.Clamp01(t * 1000f);
                data[i] = v * ramp;
            }
            Normalize(data, 0.5f);

            var clip = AudioClip.Create("AW UI Click", n, 1, SampleRate, false, false);
            if (clip == null) return null;
            clip.SetData(data, 0);
            return clip;
        }

        private static void Normalize(float[] s, float peakTarget)
        {
            float peak = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float m = s[i] < 0f ? -s[i] : s[i];
                if (m > peak) peak = m;
            }
            if (peak <= 1e-6f) return;
            float g = peakTarget / peak;
            for (int i = 0; i < s.Length; i++)
            {
                float v = s[i] * g;
                s[i] = v > 1f ? 1f : (v < -1f ? -1f : v);
            }
        }
    }
}
