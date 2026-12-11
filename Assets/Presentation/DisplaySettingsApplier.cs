using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace AncientWarfare.Presentation
{
    // Applies the display settings stored in GameSettings (fullscreen mode, resolution,
    // vsync, quality level, fps cap) once at launch and on demand from the Settings panel.
    // Exception-safe: every step degrades to a warning. No-op in batch mode (no graphics
    // device). Vsync is applied via QualitySettings.vSyncCount (0 off / 1 every vblank /
    // 2 every other vblank); a positive FPS cap always wins over vsync.
    public static class DisplaySettingsApplier
    {
        private const string Log = "DisplaySettingsApplier: ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyAtLaunch()
        {
            ApplyAll();
        }

        private static bool HasGraphicsDevice => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        public static void ApplyAll()
        {
            try
            {
                if (!HasGraphicsDevice) return;
                GameSettings.EnsureLoaded();
                try { ApplyFullscreenAndResolution(); }
                catch (Exception e) { Debug.LogWarning(Log + "fullscreen/resolution not applied: " + e.Message); }
                try { ApplyVSyncAndFpsCap(); }
                catch (Exception e) { Debug.LogWarning(Log + "vsync/fps cap not applied: " + e.Message); }
                try { ApplyQuality(); }
                catch (Exception e) { Debug.LogWarning(Log + "quality not applied: " + e.Message); }
                try { ApplyShadowQuality(); }
                catch (Exception e) { Debug.LogWarning(Log + "shadow quality not applied: " + e.Message); }
                try { ApplyMasterVolume(); }
                catch (Exception e) { Debug.LogWarning(Log + "volume not applied: " + e.Message); }
            }
            catch (Exception e) { Debug.LogWarning(Log + "apply failed: " + e.Message); }
        }

        private static void ApplyFullscreenAndResolution()
        {
            Resolution res = Screen.currentResolution;
            if (res.width <= 0 || res.height <= 0) return;
            if (!GameSettings.ResolutionNative)
            {
                Resolution[] list = Screen.resolutions;
                if (list != null && list.Length > 0)
                    res = GameSettings.ResolutionIndex >= 0 && GameSettings.ResolutionIndex < list.Length
                        ? list[GameSettings.ResolutionIndex]
                        : list[Mathf.Max(0, list.Length - 1)];
            }
            Screen.SetResolution(res.width, res.height,
                FullscreenModeFor(GameSettings.Fullscreen), WindowRefreshRate());
        }

        private static void ApplyVSyncAndFpsCap()
        {
            // A positive software cap requires vsync off: Unity ignores targetFrameRate while
            // QualitySettings.vSyncCount > 0, so the cap would never apply otherwise.
            if (GameSettings.FpsCap > 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = GameSettings.FpsCap;
            }
            else
            {
                // 0 = off, 1 = every vblank, 2 = every other vblank (hardware sync).
                QualitySettings.vSyncCount = (int)GameSettings.VSync;
                Application.targetFrameRate = -1;
            }
        }

        private static void ApplyQuality()
        {
            int count = (QualitySettings.names ?? new string[0]).Length;
            int level = Mathf.Clamp(GameSettings.QualityLevel, 0, Mathf.Max(0, count - 1));
            QualitySettings.SetQualityLevel(level);
        }

        // One row of the shadow-quality table. Pure data so the mapping is testable
        // headlessly (ApplyAll is a no-op without a graphics device).
        public struct ShadowProfile
        {
            public ShadowQuality Shadows;
            public ShadowResolution Resolution;
            public float Distance;
            public int Cascades;
        }

        public static ShadowProfile ProfileForLevel(int level)
        {
            switch (level)
            {
                case 0:
                    return new ShadowProfile { Shadows = ShadowQuality.Disable, Resolution = ShadowResolution.Low, Distance = 0f, Cascades = 0 };
                case 1:
                    return new ShadowProfile { Shadows = ShadowQuality.HardOnly, Resolution = ShadowResolution.Low, Distance = 120f, Cascades = 2 };
                case 2:
                    return new ShadowProfile { Shadows = ShadowQuality.All, Resolution = ShadowResolution.Medium, Distance = 190f, Cascades = 2 };
                case 4:
                    return new ShadowProfile { Shadows = ShadowQuality.All, Resolution = ShadowResolution.VeryHigh, Distance = 360f, Cascades = 4 };
                default: // 3 = High
                    return new ShadowProfile { Shadows = ShadowQuality.All, Resolution = ShadowResolution.High, Distance = 270f, Cascades = 4 };
            }
        }

        public static int MsaaForIndex(int index)
        {
            int[] msaa = { 0, 2, 4, 8 };
            return msaa[Mathf.Clamp(index, 0, msaa.Length - 1)];
        }

        // Granular shadow, MSAA and anisotropic filtering settings applied on top of QualityLevel.
        public static void ApplyShadowQuality()
        {
            ShadowProfile p = ProfileForLevel(GameSettings.ShadowQualityLevel);
            QualitySettings.shadows = p.Shadows;
            QualitySettings.shadowResolution = p.Resolution;
            QualitySettings.shadowDistance = p.Distance;
            QualitySettings.shadowCascades = p.Cascades;
            QualitySettings.antiAliasing = MsaaForIndex(GameSettings.AntiAliasing);
            QualitySettings.anisotropicFiltering = GameSettings.AnisotropicFiltering
                ? AnisotropicFiltering.ForceEnable
                : AnisotropicFiltering.Disable;
        }

        private static void ApplyMasterVolume()
        {
            AudioListener.volume = GameSettings.MasterVolume;
        }

        private static FullScreenMode FullscreenModeFor(GameSettings.FullscreenMode mode)
        {
            switch (mode)
            {
                case GameSettings.FullscreenMode.BorderlessWindowed: return FullScreenMode.FullScreenWindow;
                case GameSettings.FullscreenMode.ExclusiveFullscreen: return FullScreenMode.ExclusiveFullScreen;
                default: return FullScreenMode.Windowed;
            }
        }

        // Refresh rate requested for the window: VBlank-synced according to the vsync mode
        // (0 = no fixed rate when vsync is off).
        private static int WindowRefreshRate()
        {
            switch (GameSettings.VSync)
            {
                case GameSettings.VSyncMode.EveryVBlank: return DisplayRefresh();
                case GameSettings.VSyncMode.EverySecondVBlank: return Mathf.Max(20, DisplayRefresh() / 2);
                default: return 0;
            }
        }

        private static int DisplayRefresh()
        {
            int refresh = Screen.currentResolution.refreshRate;
            return refresh >= 10 ? refresh : 60;
        }
    }
}
