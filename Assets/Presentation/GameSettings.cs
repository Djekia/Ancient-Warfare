using System;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Player settings shared by the menu, the in-battle HUD and the camera. Stored in
    // PlayerPrefs (no scene object, no autoload). Presentation-only: nothing here touches
    // the simulation. UI reads/writes this; BattleBootstrap applies speed at Begin Battle.
    //
    // Display settings (fullscreen/resolution/vsync/quality/fps cap) are applied by
    // DisplaySettingsApplier. Master volume is applied via AudioListener; MusicVolume and
    // MusicEnabled are consumed by MusicPlayer. SfxVolume controls interface clicks.
    //
    // Keybind storage: one PlayerPrefs key per action, "aw.key.<ActionName>", whose value
    // is "<KeyCode name>|<modifier int>" (e.g. "R|3" = Ctrl+Shift+R; modifier mask
    // Shift=1, Control=2, Alt=4, see KeyMods). Bindings are stored and remappable now;
    // SimpleBattleInput consumes them in a later slice.
    public static class GameSettings
    {
        private const string KSpeed = "aw.game_speed";
        private const string KStartPaused = "aw.start_paused";
        private const string KVolume = "aw.master_volume";
        private const string KMusic = "aw.music_volume";
        private const string KMusicOn = "aw.music_enabled";
        private const string KSfx = "aw.sfx_volume";
        private const string KPan = "aw.camera_pan";
        private const string KZoom = "aw.camera_zoom";
        private const string KCameraRotation = "aw.camera_rotation";
        private const string KCameraStyle = "aw.camera_style";
        private const string KBanners = "aw.formation_labels";
        private const string KDeploymentOutline = "aw.deployment_outline";
        private const string KMenuMotion = "aw.menu_motion";
        private const string KEdge = "aw.edge_scroll";
        private const string KAttackCursor = "aw.attack_cursor";
        private const string KFps = "aw.show_fps";
        private const string KControls = "aw.show_controls";
        private const string KHudScale = "aw.hud_scale";
        private const string KRotateStep = "aw.rotate_step";
        private const string KPreserveShape = "aw.preserve_shape";
        private const string KFsMode = "aw.fs_mode";
        private const string KResNative = "aw.res_native";
        private const string KResPos = "aw.res_pos";
        private const string KVsync = "aw.vsync";
        private const string KQuality = "aw.quality";
        private const string KFpsCap = "aw.fps_cap";
        private const string KShadowQuality = "aw.shadow_quality";
        private const string KUnitShadows = "aw.unit_shadows";
        private const string KUnitDetail = "aw.unit_detail";
        private const string KGrassDetail = "aw.grass_detail";
        private const string KSceneryDetail = "aw.scenery_detail";
        private const string KAntiAliasing = "aw.anti_aliasing";
        private const string KAnisotropic = "aw.anisotropic";
        private const string KKeyPrefix = "aw.key.";

        public const float DefaultSpeed = 1f;
        public const float DefaultVolume = 0.8f;
        public const float DefaultPan = 24f;
        public const float DefaultZoom = 6f;
        public const float DefaultCameraRotation = 90f;
        public const float DefaultHudScale = 1f;
        public const int DefaultRotateStep = 90;
        public const float DefaultMusicVolume = 0.6f;
        public const float DefaultSfxVolume = 1f;

        public enum FullscreenMode { Windowed = 0, BorderlessWindowed = 1, ExclusiveFullscreen = 2 }
        public enum VSyncMode { Off = 0, EveryVBlank = 1, EverySecondVBlank = 2 }
        // Rome II battle camera styles: Standard tilts with zoom, Classic keeps manual pitch,
        // Free Camera unlocks soldier-level low zoom, wide pitch (-12..88°) and free height.
        public enum CameraStyle { Standard = 0, Classic = 1, Free = 2 }

        private static readonly int s_DefaultQuality = Mathf.Clamp(
            QualitySettings.GetQualityLevel(), 0, Mathf.Max(0, (QualitySettings.names ?? new string[0]).Length - 1));

        public static FullscreenMode DefaultFullscreen => FullscreenMode.BorderlessWindowed;
        public static VSyncMode DefaultVSync => VSyncMode.EveryVBlank;
        public static int DefaultQuality => s_DefaultQuality;
        public static int DefaultFpsCap => 0; // 0 = uncapped

        public static float GameSpeed = DefaultSpeed;
        public static bool StartPaused;
        public static float MasterVolume = DefaultVolume;
        public static float MusicVolume = DefaultMusicVolume; // consumed by MusicPlayer
        public static bool MusicEnabled = true;               // consumed by MusicPlayer
        public static float SfxVolume = DefaultSfxVolume;
        public static float CameraPanSpeed = DefaultPan;
        public static float CameraZoomSpeed = DefaultZoom;
        public static float CameraRotationSpeed = DefaultCameraRotation;
        public static CameraStyle CameraStyleSetting = CameraStyle.Standard;
        public static bool ShowFormationLabels = true;
        public static bool ShowDeploymentOutline = true;
        public static bool MenuMotion = true;
        public static bool EdgeScroll = true;
        public static bool ShowAttackCursor = true;
        public static bool ShowFps = true;
        // On-screen control hints were removed in 2.0; the field stays only so older saved
        // settings can be migrated to off without a PlayerPrefs schema break.
        public static bool ShowControls = false;
        public static float HudScale = DefaultHudScale;
        public static int GroupRotateStep = DefaultRotateStep;
        public static bool PreserveGroupShape = true;

        // Display settings, applied by DisplaySettingsApplier (launch + on settings change).
        public static FullscreenMode Fullscreen = DefaultFullscreen;
        public static bool ResolutionNative = true;
        public static int ResolutionIndex;            // index into Screen.resolutions (used when !ResolutionNative)
        public static VSyncMode VSync = VSyncMode.EveryVBlank;
        public static int QualityLevel = s_DefaultQuality; // index into QualitySettings.names
        public static int FpsCap = DefaultFpsCap;             // 0 = uncapped, else 30/60/120/144
        // Granular graphics controls (0=Off/Low .. High/Ultra).
        public static int ShadowQualityLevel = 3;   // 0=Off, 1=Low, 2=Medium, 3=High, 4=Ultra
        public static bool UnitShadows = true;      // real directional shadows on soldiers
        public static int UnitDetail = 2;           // 0=Low, 1=Medium, 2=High (LOD distance)
        public static int GrassDetail = 2;          // 0=Off, 1=Low, 2=Medium, 3=High
        public static int SceneryDetail = 2;        // 0=Low, 1=Medium, 2=High (trees & buildings)
        public static int AntiAliasing = 2;         // 0=Off, 1=2x, 2=4x, 3=8x MSAA
        public static bool AnisotropicFiltering = true;

        // ---- Remappable keybind table ----

        public enum GameAction
        {
            BeginPause, CycleSelection, Halt, Restart, SpeedUp, SpeedDown,
            SelectAll, RotateLeft, RotateRight, GroupRotateLeft, GroupRotateRight,
            ArmyFormation1, ArmyFormation2, ArmyFormation3, ArmyFormation4, ArmyFormation5, ArmyFormation6,
            // Rome II battle keys: selection stepping, order cancel, about face, camera jumps,
            // tactical map view, cinematic unit camera, telescopic zoom, free camera and hide HUD.
            SelectNext, SelectPrev, OrderCancel, AboutFace, PanToGeneral, PanToUnit,
            IntelligentZoom, ToggleTacticalMap, CinematicCam, TelescopicZoom, ToggleFreeCam, ToggleHud,
        }

        [Flags]
        public enum KeyMods { None = 0, Shift = 1, Control = 2, Alt = 4 }

        private static readonly GameAction[] s_AllActions;
        private static readonly string[] s_ActionLabel;
        private static readonly KeyCode[] s_DefaultKey;
        private static readonly KeyMods[] s_DefaultMods;
        private static readonly string[] s_PrefKey;
        private static readonly KeyCode[] s_Keys = new KeyCode[(int)GameAction.ToggleHud + 1];
        private static readonly KeyMods[] s_Mods = new KeyMods[(int)GameAction.ToggleHud + 1];

        static GameSettings()
        {
            s_AllActions = (GameAction[])Enum.GetValues(typeof(GameAction));
            int n = s_AllActions.Length;
            s_ActionLabel = new string[n];
            s_DefaultKey = new KeyCode[n];
            s_DefaultMods = new KeyMods[n];
            s_PrefKey = new string[n];

            Bind(GameAction.BeginPause, KeyCode.Space, "Begin / pause");
            Bind(GameAction.CycleSelection, KeyCode.Tab, "Cycle selection");
            Bind(GameAction.Halt, KeyCode.H, "Halt");
            Bind(GameAction.Restart, KeyCode.F5, "Restart battle");
            Bind(GameAction.SpeedUp, KeyCode.RightBracket, "Battle speed up");
            Bind(GameAction.SpeedDown, KeyCode.LeftBracket, "Battle speed down");
            Bind(GameAction.SelectAll, KeyCode.A, KeyMods.Control, "Select all friendlies");
            Bind(GameAction.RotateRight, KeyCode.R, "Rotate right");
            Bind(GameAction.RotateLeft, KeyCode.R, KeyMods.Shift, "Rotate left");
            Bind(GameAction.GroupRotateRight, KeyCode.R, KeyMods.Control, "Group rotate right");
            Bind(GameAction.GroupRotateLeft, KeyCode.R, KeyMods.Control | KeyMods.Shift, "Group rotate left");
            Bind(GameAction.ArmyFormation1, KeyCode.Alpha1, KeyMods.Alt, "Army formation 1: line");
            Bind(GameAction.ArmyFormation2, KeyCode.Alpha2, KeyMods.Alt, "Army formation 2: echelon left");
            Bind(GameAction.ArmyFormation3, KeyCode.Alpha3, KeyMods.Alt, "Army formation 3: echelon right");
            Bind(GameAction.ArmyFormation4, KeyCode.Alpha4, KeyMods.Alt, "Army formation 4: column");
            Bind(GameAction.ArmyFormation5, KeyCode.Alpha5, KeyMods.Alt, "Army formation 5: wedge");
            Bind(GameAction.ArmyFormation6, KeyCode.Alpha6, KeyMods.Alt, "Army formation 6: double line");
            // Rome II defaults (from the game's own default_keys.xml): . / , step selection,
            // Backspace cancels orders, J about face, Home/End camera jumps, N intelligent
            // zoom, Insert cinematic unit cam, K hide HUD, F free camera, B telescopic zoom.
            Bind(GameAction.SelectNext, KeyCode.Period, "Select the next friendly formation");
            Bind(GameAction.SelectPrev, KeyCode.Comma, "Select the previous friendly formation");
            Bind(GameAction.OrderCancel, KeyCode.Backspace, "Cancel orders (halt)");
            Bind(GameAction.AboutFace, KeyCode.J, "About face (turn 180 degrees)");
            Bind(GameAction.PanToGeneral, KeyCode.Home, "Pan to the general");
            Bind(GameAction.PanToUnit, KeyCode.End, "Pan to the selected formation");
            Bind(GameAction.IntelligentZoom, KeyCode.N, "Jump to the latest battle event");
            Bind(GameAction.ToggleTacticalMap, KeyCode.None, "Tactical map view");
            Bind(GameAction.CinematicCam, KeyCode.Insert, "Cinematic unit camera");
            Bind(GameAction.TelescopicZoom, KeyCode.B, "Telescopic camera zoom");
            Bind(GameAction.ToggleFreeCam, KeyCode.F, "Toggle free camera mode");
            Bind(GameAction.ToggleHud, KeyCode.K, "Toggle battle HUD");

            for (int i = 0; i < n; i++)
            {
                s_Keys[i] = s_DefaultKey[i];
                s_Mods[i] = s_DefaultMods[i];
            }
        }

        private static void Bind(GameAction action, KeyCode key, string label)
        {
            Bind(action, key, KeyMods.None, label);
        }

        private static void Bind(GameAction action, KeyCode key, KeyMods mods, string label)
        {
            int i = (int)action;
            s_PrefKey[i] = KKeyPrefix + ((GameAction)i).ToString();
            s_DefaultKey[i] = key;
            s_DefaultMods[i] = mods;
            s_ActionLabel[i] = label;
        }

        public static GameAction[] AllActions => s_AllActions;

        public static string ActionLabel(GameAction action)
        {
            int i = (int)action;
            if (i < 0 || i >= s_ActionLabel.Length) return action.ToString();
            return s_ActionLabel[i];
        }

        public static KeyCode KeyFor(GameAction action)
        {
            int i = (int)action;
            if (i < 0 || i >= s_Keys.Length) throw new ArgumentException("Unknown GameAction: " + action);
            return s_Keys[i];
        }

        public static KeyMods ModifiersFor(GameAction action)
        {
            int i = (int)action;
            if (i < 0 || i >= s_Mods.Length) throw new ArgumentException("Unknown GameAction: " + action);
            return s_Mods[i];
        }

        // Sets the binding for an action. Callers (e.g. the settings capture UI) pass the
        // held modifiers explicitly; plain SetKey(action, key) binds the bare key.
        public static void SetKey(GameAction action, KeyCode key, KeyMods mods = KeyMods.None)
        {
            int i = (int)action;
            if (i < 0 || i >= s_Keys.Length) throw new ArgumentException("Unknown GameAction: " + action);
            if (key == KeyCode.None) return;
            EnsureLoaded();
            s_Keys[i] = key;
            s_Mods[i] = KeyClamp(mods);
        }

        // "Ctrl+Shift+R" style label for UI.
        public static string KeyLabel(GameAction action)
        {
            int i = (int)action;
            if (i < 0 || i >= s_Keys.Length) return "None";
            string mods = "";
            if ((s_Mods[i] & KeyMods.Control) != 0) mods += "Ctrl+";
            if ((s_Mods[i] & KeyMods.Shift) != 0) mods += "Shift+";
            if ((s_Mods[i] & KeyMods.Alt) != 0) mods += "Alt+";
            return mods + KeyText(s_Keys[i]);
        }

        private static string KeyText(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.Space: return "Space";
                case KeyCode.Tab: return "Tab";
                case KeyCode.Escape: return "Esc";
                case KeyCode.Return:
                case KeyCode.KeypadEnter: return "Enter";
                case KeyCode.LeftShift:
                case KeyCode.RightShift: return "Shift";
                case KeyCode.LeftControl:
                case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftAlt:
                case KeyCode.RightAlt: return "Alt";
                case KeyCode.LeftCommand:
                case KeyCode.RightCommand: return "Cmd";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.RightArrow: return "Right";
                case KeyCode.Home: return "Home";
                case KeyCode.End: return "End";
                case KeyCode.PageUp: return "PgUp";
                case KeyCode.PageDown: return "PgDn";
                case KeyCode.Insert: return "Ins";
                case KeyCode.Delete: return "Del";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                case KeyCode.BackQuote: return "`";
                case KeyCode.Backslash: return "\\";
                case KeyCode.Period: return ".";
                case KeyCode.Comma: return ",";
                case KeyCode.Backspace: return "Backspace";
                default: return key.ToString();
            }
        }

        public static void ResetControls()
        {
            for (int i = 0; i < s_Keys.Length; i++)
            {
                s_Keys[i] = s_DefaultKey[i];
                s_Mods[i] = s_DefaultMods[i];
            }
            Save();
        }

        private static KeyMods KeyClamp(KeyMods m)
        {
            m &= KeyMods.Shift | KeyMods.Control | KeyMods.Alt;
            return m;
        }

        private static void LoadKey(int i)
        {
            string stored = PlayerPrefs.GetString(s_PrefKey[i]);
            string[] parts = stored.Split('|');
            KeyCode key;
            if (parts.Length < 2 || !Enum.TryParse(parts[0], out key))
            {
                s_Keys[i] = s_DefaultKey[i];
                s_Mods[i] = s_DefaultMods[i];
                return;
            }
            s_Keys[i] = key;
            int mods;
            if (!int.TryParse(parts[1], out mods) || mods < 0 || mods > 7)
            {
                s_Mods[i] = s_DefaultMods[i];
                return;
            }
            s_Mods[i] = KeyClamp((KeyMods)mods);
        }

        private static bool _loaded;

        public static float GroupRotateRadians => GroupRotateStep * Mathf.Deg2Rad;

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            Load();
        }

        public static void Load()
        {
            Localization.EnsureLoaded();
            GameSpeed = ClampSpeed(PlayerPrefs.GetFloat(KSpeed, DefaultSpeed));
            StartPaused = PlayerPrefs.GetInt(KStartPaused, 0) != 0;
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KVolume, DefaultVolume));
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KMusic, DefaultMusicVolume));
            MusicEnabled = PlayerPrefs.GetInt(KMusicOn, 1) != 0;
            SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KSfx, DefaultSfxVolume));
            CameraPanSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(KPan, DefaultPan), 4f, 80f);
            CameraZoomSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(KZoom, DefaultZoom), 1f, 20f);
            CameraRotationSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(KCameraRotation, DefaultCameraRotation), 30f, 180f);
            CameraStyleSetting = (CameraStyle)PlayerPrefs.GetInt(KCameraStyle, (int)CameraStyle.Standard);
            if (!Enum.IsDefined(typeof(CameraStyle), (int)CameraStyleSetting)) CameraStyleSetting = CameraStyle.Standard;
            ShowFormationLabels = PlayerPrefs.GetInt(KBanners, 1) != 0;
            ShowDeploymentOutline = PlayerPrefs.GetInt(KDeploymentOutline, 1) != 0;
            MenuMotion = PlayerPrefs.GetInt(KMenuMotion, 1) != 0;
            EdgeScroll = PlayerPrefs.GetInt(KEdge, 1) != 0;
            ShowAttackCursor = PlayerPrefs.GetInt(KAttackCursor, 1) != 0;
            ShowFps = PlayerPrefs.GetInt(KFps, 1) != 0;
            ShowControls = false; // legacy preference is ignored; hints no longer draw
            HudScale = Mathf.Clamp(PlayerPrefs.GetFloat(KHudScale, DefaultHudScale), 0.75f, 1.5f);
            GroupRotateStep = PlayerPrefs.GetInt(KRotateStep, DefaultRotateStep) == 45 ? 45 : 90;
            PreserveGroupShape = PlayerPrefs.GetInt(KPreserveShape, 1) != 0;

            Fullscreen = (FullscreenMode)PlayerPrefs.GetInt(KFsMode, (int)DefaultFullscreen);
            if (!Enum.IsDefined(typeof(FullscreenMode), (int)Fullscreen)) Fullscreen = DefaultFullscreen;
            ResolutionNative = PlayerPrefs.GetInt(KResNative, 1) != 0;
            ResolutionIndex = ResolutionNative
                ? 0
                : ClampResolutionIndex(PlayerPrefs.GetInt(KResPos, 0));
            VSync = (VSyncMode)PlayerPrefs.GetInt(KVsync, (int)DefaultVSync);
            if (!Enum.IsDefined(typeof(VSyncMode), (int)VSync)) VSync = DefaultVSync;
            QualityLevel = Mathf.Clamp(PlayerPrefs.GetInt(KQuality, DefaultQuality), 0, Mathf.Max(0, (QualitySettings.names ?? new string[0]).Length - 1));
            FpsCap = SanitizeFpsCap(PlayerPrefs.GetInt(KFpsCap, DefaultFpsCap));
            ShadowQualityLevel = Mathf.Clamp(PlayerPrefs.GetInt(KShadowQuality, 3), 0, 4);
            UnitShadows = PlayerPrefs.GetInt(KUnitShadows, 1) != 0;
            UnitDetail = Mathf.Clamp(PlayerPrefs.GetInt(KUnitDetail, 2), 0, 2);
            GrassDetail = Mathf.Clamp(PlayerPrefs.GetInt(KGrassDetail, 2), 0, 3);
            SceneryDetail = Mathf.Clamp(PlayerPrefs.GetInt(KSceneryDetail, 2), 0, 2);
            AntiAliasing = Mathf.Clamp(PlayerPrefs.GetInt(KAntiAliasing, 2), 0, 3);
            AnisotropicFiltering = PlayerPrefs.GetInt(KAnisotropic, 1) != 0;

            for (int i = 0; i < s_Keys.Length; i++) LoadKey(i);
            _loaded = true;
        }

        public static void Save()
        {
            Localization.Save();
            PlayerPrefs.SetFloat(KSpeed, GameSpeed);
            PlayerPrefs.SetInt(KStartPaused, StartPaused ? 1 : 0);
            PlayerPrefs.SetFloat(KVolume, MasterVolume);
            PlayerPrefs.SetFloat(KMusic, MusicVolume);
            PlayerPrefs.SetInt(KMusicOn, MusicEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(KSfx, SfxVolume);
            PlayerPrefs.SetFloat(KPan, CameraPanSpeed);
            PlayerPrefs.SetFloat(KZoom, CameraZoomSpeed);
            PlayerPrefs.SetFloat(KCameraRotation, CameraRotationSpeed);
            PlayerPrefs.SetInt(KCameraStyle, (int)CameraStyleSetting);
            PlayerPrefs.SetInt(KBanners, ShowFormationLabels ? 1 : 0);
            PlayerPrefs.SetInt(KDeploymentOutline, ShowDeploymentOutline ? 1 : 0);
            PlayerPrefs.SetInt(KMenuMotion, MenuMotion ? 1 : 0);
            PlayerPrefs.SetInt(KEdge, EdgeScroll ? 1 : 0);
            PlayerPrefs.SetInt(KAttackCursor, ShowAttackCursor ? 1 : 0);
            PlayerPrefs.SetInt(KFps, ShowFps ? 1 : 0);
            PlayerPrefs.SetInt(KControls, 0); // migrate old saves so hints stay off
            PlayerPrefs.SetFloat(KHudScale, HudScale);
            PlayerPrefs.SetInt(KRotateStep, GroupRotateStep);
            PlayerPrefs.SetInt(KPreserveShape, PreserveGroupShape ? 1 : 0);
            PlayerPrefs.SetInt(KFsMode, (int)Fullscreen);
            PlayerPrefs.SetInt(KResNative, ResolutionNative ? 1 : 0);
            PlayerPrefs.SetInt(KResPos, ResolutionNative ? 0 : ResolutionIndex);
            PlayerPrefs.SetInt(KVsync, (int)VSync);
            PlayerPrefs.SetInt(KQuality, QualityLevel);
            PlayerPrefs.SetInt(KFpsCap, FpsCap);
            PlayerPrefs.SetInt(KShadowQuality, ShadowQualityLevel);
            PlayerPrefs.SetInt(KUnitShadows, UnitShadows ? 1 : 0);
            PlayerPrefs.SetInt(KUnitDetail, UnitDetail);
            PlayerPrefs.SetInt(KGrassDetail, GrassDetail);
            PlayerPrefs.SetInt(KSceneryDetail, SceneryDetail);
            PlayerPrefs.SetInt(KAntiAliasing, AntiAliasing);
            PlayerPrefs.SetInt(KAnisotropic, AnisotropicFiltering ? 1 : 0);
            for (int i = 0; i < s_Keys.Length; i++)
                PlayerPrefs.SetString(s_PrefKey[i], s_Keys[i].ToString() + "|" + ((int)s_Mods[i]));
            PlayerPrefs.Save();
            _loaded = true;
        }

        public static void Reset()
        {
            ResetGameplay();
            ResetCamera();
            ResetInterface();
            ResetAudio();
            ResetDisplay();
            ResetControls();
            Localization.ResetLanguage();
            Save();
        }

        public static void ResetGameplay()
        {
            GameSpeed = DefaultSpeed;
            StartPaused = false;
            GroupRotateStep = DefaultRotateStep;
            PreserveGroupShape = true;
            ShowAttackCursor = true;
            Save();
        }

        public static void ResetCamera()
        {
            CameraPanSpeed = DefaultPan;
            CameraZoomSpeed = DefaultZoom;
            CameraRotationSpeed = DefaultCameraRotation;
            CameraStyleSetting = CameraStyle.Standard;
            EdgeScroll = true;
            Save();
        }

        public static void ResetInterface()
        {
            HudScale = DefaultHudScale;
            ShowFps = true;
            ShowControls = false;
            ShowFormationLabels = true;
            ShowDeploymentOutline = true;
            MenuMotion = true;
            Save();
        }

        public static void ResetAudio()
        {
            MasterVolume = DefaultVolume;
            MusicVolume = DefaultMusicVolume;
            MusicEnabled = true;
            SfxVolume = DefaultSfxVolume;
            Save();
        }

        public static void ResetDisplay()
        {
            Fullscreen = DefaultFullscreen;
            ResolutionNative = true;
            ResolutionIndex = 0;
            VSync = DefaultVSync;
            QualityLevel = s_DefaultQuality;
            FpsCap = DefaultFpsCap;
            ShadowQualityLevel = 3;
            UnitShadows = true;
            UnitDetail = 2;
            GrassDetail = 2;
            SceneryDetail = 2;
            AntiAliasing = 2;
            AnisotropicFiltering = true;
            Save();
        }

        public static void DeleteKeys()
        {
            string[] keys =
            {
                KSpeed, KStartPaused, KVolume, KMusic, KMusicOn, KSfx, KPan, KZoom, KEdge, KAttackCursor,
                KFps, KControls, KHudScale, KRotateStep, KPreserveShape,
                KCameraRotation, KCameraStyle, KBanners, KDeploymentOutline, KMenuMotion,
                KFsMode, KResNative, KResPos, KVsync, KQuality, KFpsCap,
                KShadowQuality, KUnitShadows, KUnitDetail, KGrassDetail, KSceneryDetail,
                KAntiAliasing, KAnisotropic
            };
            for (int i = 0; i < keys.Length; i++) PlayerPrefs.DeleteKey(keys[i]);
            for (int i = 0; i < s_PrefKey.Length; i++) PlayerPrefs.DeleteKey(s_PrefKey[i]);
            PlayerPrefs.Save();
            _loaded = false;
        }

        public static float ClampSpeed(float speed)
        {
            float best = DefaultSpeed;
            float bestD = float.MaxValue;
            float[] speeds = { 0.5f, 1f, 2f, 4f };
            for (int i = 0; i < speeds.Length; i++)
            {
                float d = Mathf.Abs(speeds[i] - speed);
                if (d < bestD) { bestD = d; best = speeds[i]; }
            }
            return best;
        }

        public static int SanitizeFpsCap(int cap)
        {
            switch (cap)
            {
                case 30: case 60: case 120: case 144: return cap;
                default: return 0;
            }
        }

        // Screen.resolutions is only consulted off-display here (Load may run in batch
        // contexts), so a failure degrades to "index 0" instead of throwing.
        private static int ClampResolutionIndex(int index)
        {
            int max = 0;
            try { max = Mathf.Max(0, Screen.resolutions.Length - 1); } catch { }
            return Mathf.Clamp(index, 0, max);
        }

        public static string SpeedLabel(float speed)
        {
            if (Mathf.Approximately(speed, 0f)) return "Paused";
            return Mathf.Approximately(speed, Mathf.Round(speed))
                ? Mathf.RoundToInt(speed) + "x"
                : speed.ToString("0.0") + "x";
        }

        public static void Apply(BattleBootstrap battle)
        {
            EnsureLoaded();
            AudioListener.volume = MasterVolume;
            if (battle == null) return;
            RtsCamera cam = battle.Camera;
            if (cam != null)
            {
                cam.PanSpeed = CameraPanSpeed;
                cam.ZoomSpeed = CameraZoomSpeed;
                cam.RotateSpeed = CameraRotationSpeed;
                cam.EdgeScroll = EdgeScroll;
                cam.ClassicMode = CameraStyleSetting == CameraStyle.Classic;
                cam.FreeCameraMode = CameraStyleSetting == CameraStyle.Free;
            }
        }
    }
}
