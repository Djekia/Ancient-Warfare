using System;
using System.Threading;
using UnityEngine;

namespace AncientWarfare.Presentation
{
    // Procedural music bed: builds two looping AudioClips with ProceduralMusic (no imported
    // audio assets) and crossfades between them from read-only battle state. Created once at
    // app start on a DontDestroyOnLoad object, so it survives scene/menu lifetime.
    //
    // Menu vs battle is decided from FindAnyObjectByType<BattleBootstrap>() each frame:
    // MenuVisible -> menu loop; a live non-ended session outside the menu -> battle loop.
    // Nothing here writes to the bootstrap or the simulation.
    //
    // Volume is GameSettings.MusicVolume * (MusicEnabled ? 1 : 0). The master volume is already
    // applied globally through AudioListener.volume by DisplaySettingsApplier/GameSettings, so
    // it is deliberately not folded in twice; ApplyVolume only re-asserts AudioListener.volume
    // if some other path clobbered it. Crossfading happens on AudioSource.volume in Update,
    // which never allocates per frame.
    public sealed class MusicPlayer : MonoBehaviour
    {
        private const string ObjectName = "Music Player";
        private const string MenuResource = "Menu/music_menu";
        private const string BattleResource = "Menu/music_battle";

        private const float LoopSeconds = 16f;
        private const float CrossfadeSeconds = 2f;

        private static MusicPlayer s_Instance;

        private AudioSource _menu;
        private AudioSource _battle;
        private AudioClip _menuClip;
        private AudioClip _battleClip;
        private float _wantBattle;   // 0 menu, 1 battle; crossfade target
        private float _gain;         // 0..1 crossfade position
        private bool _wantPlay;      // GameSettings.MusicEnabled
        private bool _appliedVolume;
        private float _lastMenuVolume = -1f;
        private float _lastBattleVolume = -1f;
        private bool _playing;          // playback started on the main thread
        private volatile bool _dataReady; // worker set after PCM arrays are synthesized
        private float[] _menuData;
        private float[] _battleData;

        private Thread _builder;
        private volatile bool _cancelled;
        private BattleBootstrap _boot;

        // Registers before scene load so music is ready for the startup menu. A runtime
        // AudioClip cannot be serialized into the scene, so "always create" plus a static
        // instance guard (rather than scene lookup) is the reliable idempotency check.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            if (s_Instance != null) return;
            var go = new GameObject(ObjectName);
            UnityEngine.Object.DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<MusicPlayer>();
        }

        private void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            s_Instance = this;
            GameSettings.EnsureLoaded();
            _wantPlay = GameSettings.MusicEnabled;

            // The battle camera's AudioListener is disabled while the menu is up; hosting the
            // (single) active listener here keeps menu music audible at all times.
            if (GetComponent<AudioListener>() == null) gameObject.AddComponent<AudioListener>();

            _menu = CreateSource("Menu Loop");
            _battle = CreateSource("Battle Loop");

            // The shipped score uses the same two sources as the procedural fallback and
            // inherits the existing settings, loop and crossfade behavior.
            _menuClip = Resources.Load<AudioClip>(MenuResource);
            _battleClip = Resources.Load<AudioClip>(BattleResource);
            if (_menuClip == null || _battleClip == null)
            {
                StartBuild();
            }
            else
            {
                _playing = true;
                StartPlayback();
            }
        }

        private AudioSource CreateSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;   // 2D
            src.volume = 0f;
            src.dopplerLevel = 0f;
            src.priority = 64;
            return src;
        }

        // ---- synthesis on a background thread ----

        private void StartBuild()
        {
            _builder = new Thread(BuildLoops);
            _builder.IsBackground = true;
            _builder.Name = "MusicSynth";
            try
            {
                _builder.Start();
            }
            catch (Exception e)
            {
                Debug.LogWarning("MusicPlayer: background synthesis unavailable, building inline. " + e.Message);
                BuildLoops();
            }
        }

        private void BuildLoops()
        {
            try
            {
                // Worker thread does PURE DSP only: engine object APIs (AudioClip.Create/
                // SetData) are main-thread-only, so the PCM arrays are published and the main
                // thread uploads them in Update.
                var battle = ProceduralMusic.BuildBattleLoop(LoopSeconds);
                var menu = ProceduralMusic.BuildMenuLoop(LoopSeconds);
                if (_cancelled) return;
                _battleData = battle;
                _menuData = menu;
                _dataReady = battle != null && menu != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("MusicPlayer: music synthesis failed: " + e.Message);
            }
        }

        // Main thread only: turn synthesized PCM into AudioClips.
        private bool UploadLoops()
        {
            try
            {
                var battle = Upload(_battleData, "AW Battle Loop");
                var menu = Upload(_menuData, "AW Menu Loop");
                _battleData = null;
                _menuData = null;
                _battleClip = battle;
                _menuClip = menu;
                return battle != null && menu != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("MusicPlayer: PCM upload failed: " + e.Message);
                return false;
            }
        }

        // Called on the main thread with the worker's finished PCM arrays.
        private static AudioClip Upload(float[] data, string name)
        {
            if (data == null || data.Length == 0) return null;
            var clip = AudioClip.Create(name, data.Length, 1, ProceduralMusic.SampleRate, false, false);
            if (clip == null) return null;
            if (!clip.SetData(data, 0))
                Debug.LogWarning("MusicPlayer: " + name + " PCM upload failed.");
            return clip;
        }

        private void StartPlayback()
        {
            StartSource(_menu, _menuClip);
            StartSource(_battle, _battleClip);
            _gain = 0f;
            ApplyVolume();
        }

        private static void StartSource(AudioSource src, AudioClip clip)
        {
            if (src == null || clip == null) return;
            src.clip = clip;
            src.volume = 0f;
            src.Play();
        }

        private void Update()
        {
            // The worker finished the DSP: upload clips on the main thread, then start playback.
            if (_dataReady && !_playing)
            {
                _dataReady = false;
                if (UploadLoops())
                {
                    _playing = true;
                    StartPlayback();
                }
            }

            _wantPlay = GameSettings.MusicEnabled;
            _wantBattle = ComputeWantBattle();
            _gain = Mathf.MoveTowards(_gain, _wantBattle, Time.unscaledDeltaTime / CrossfadeSeconds);
            ApplyVolume();
        }

        private void ApplyVolume()
        {
            // The menu is usually outside a focused window; keep the audio graph running.
            if (AudioListener.pause) AudioListener.pause = false;
            if (!_appliedVolume || Mathf.Abs(AudioListener.volume - GameSettings.MasterVolume) > 0.001f)
            {
                AudioListener.volume = GameSettings.MasterVolume;
                _appliedVolume = true;
            }
            float level = _wantPlay ? GameSettings.MusicVolume : 0f;
            float menuLevel = Mathf.Clamp01(level * (1f - _gain));
            float battleLevel = Mathf.Clamp01(level * _gain);
            // Assigning AudioSource.volume every frame dirties the audio graph needlessly.
            if (_menu != null && !Mathf.Approximately(menuLevel, _lastMenuVolume))
            {
                _menu.volume = menuLevel;
                _lastMenuVolume = menuLevel;
            }
            if (_battle != null && !Mathf.Approximately(battleLevel, _lastBattleVolume))
            {
                _battle.volume = battleLevel;
                _lastBattleVolume = battleLevel;
            }
        }

        // MenuVisible wins; otherwise any live, non-ended session is battle music. A finished
        // battle falls back to the menu loop, matching the menu that is about to appear.
        private float ComputeWantBattle()
        {
            if (_boot == null) _boot = FindAnyObjectByType<BattleBootstrap>(); // cached; Created-subscribe fallback below
            var boot = _boot;
            if (boot == null) return 0f;
            if (boot.MenuVisible) return 0f;
            var flow = boot.Flow;
            if (flow == null || flow.IsEnd()) return 0f;
            return 1f;
        }

        private void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
            _cancelled = true;
            // A background worker still running only touches its own sample arrays and (on
            // cancel) drops its clips; Unity reclaims the temporary AudioClips. Do not join.
            _builder = null;
            if (_menuClip != null) Destroy(_menuClip);
            if (_battleClip != null) Destroy(_battleClip);
        }
    }
}
