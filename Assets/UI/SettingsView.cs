using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    // Settings screen reachable from the main menu (and in-battle via the HUD gear).
    // Reads/writes GameSettings (PlayerPrefs-backed) and applies camera/audio/display
    // changes immediately. Presentation-only: never touches the simulation.

    public sealed class SettingsView : MonoBehaviour
    {
        private BattleBootstrap _battle;
        private bool _open;
        private int _tab; // 0=GAMEPLAY 1=CAMERA 2=INTERFACE 3=AUDIO 4=GRAPHICS 5=CONTROLS
        private int _capturing = -1; // index into GameSettings.AllActions being rebound, -1 = none
        private Vector2 _scroll;
        private int _rowCounter; // alternates row shading within one panel draw

        private GUIStyle _title, _heading, _body, _row, _readout;
        private GUIStyle _button, _selectedButton, _rebind, _headingShadow, _spqr;
        private Texture2D _btnNormal, _btnHover, _btnSelected;
        private string[] _qualityNames;
        private Resolution[] _resolutions;

        private const float PanelWidth = 1080f;
        private const float PanelHeight = 700f;
        private const float Gutter = 32f;
        private const float RowHeight = 58f;
        private const float ContentWidth = PanelWidth - 2f * Gutter;
        private const float ValueWidth = 324f;
        private static readonly Color Panel = new Color(0.078f, 0.085f, 0.10f, 0.98f);
        private static readonly Color Row = new Color(0.109f, 0.121f, 0.142f);
        private static readonly Color Line = new Color(0.24f, 0.26f, 0.29f);
        private static readonly Color Gold = new Color(0.88f, 0.72f, 0.44f);
        private static readonly Color Cream = new Color(0.96f, 0.93f, 0.87f);
        private static readonly Color Muted = new Color(0.74f, 0.76f, 0.77f);
        private static readonly string[] Tabs = { "Gameplay", "Camera", "Interface", "Audio", "Graphics", "Controls" };
        private static readonly string[] TabDescriptions =
        {
            "Battle startup and formation behavior.",
            "Tune the speed of camera movement.",
            "Choose which overlays appear on the battlefield.",
            "Control the score and interface clicks independently.",
            "Display mode, resolution, and performance.",
            "Select a binding, then press the new key. Esc cancels the change."
        };
        private static readonly int[] FpsCaps = { 0, 30, 60, 120, 144 };

        public bool IsOpen => _open;

        private void Awake()
        {
            _battle = GetComponentInParent<BattleBootstrap>();
            GameSettings.EnsureLoaded();
            // Highest-priority Escape handler in battle: while this panel is open Escape
            // cancels an armed rebind or closes Settings only, never the pause menu below it.
            // handleInMenu=true keeps the existing main-menu Settings Escape behavior.
            if (_battle != null)
                _battle.RegisterEscapeHandler(this, BattleBootstrap.EscapePrioritySettings, HandleEscape, true);
        }

        public void Open()
        {
            if (_open) return;
            if (_battle == null) _battle = GetComponentInParent<BattleBootstrap>();
            GameSettings.EnsureLoaded();
            RefreshOptions();
            _open = true;
            if (_battle != null) _battle.RegisterModal(this);
        }

        public void OpenControls()
        {
            SelectTab(5);
            Open();
        }

        private void SelectTab(int tab)
        {
            _tab = tab;
            _capturing = -1;
            _scroll = Vector2.zero;
        }

        public void Close()
        {
            _capturing = -1;
            _open = false;
            if (_battle != null) _battle.UnregisterModal(this);
            GameSettings.Save();
            GameSettings.Apply(_battle);
        }

        private bool HandleEscape()
        {
            if (!_open) return false;
            if (_capturing >= 0)
            {
                _capturing = -1; // a rebind capture consumes Escape without closing Settings
                return true;
            }
            Close();
            return true;
        }

        private void RefreshOptions()
        {
            // Refreshed on Open: quality names / resolution lists only change with project
            // settings or monitor hot-plug.
            _qualityNames = QualitySettings.names ?? new string[0];
            _resolutions = Screen.resolutions ?? new Resolution[0];
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            _title = LabelStyle(40, Cream, FontStyle.Bold);
            _heading = LabelStyle(24, Cream, FontStyle.Bold);
            _headingShadow = LabelStyle(24, new Color(0f, 0f, 0f, 0.55f), FontStyle.Bold);
            _body = LabelStyle(17, Muted);
            _row = LabelStyle(20, Cream);
            _spqr = LabelStyle(16, Gold);
            _spqr.alignment = TextAnchor.MiddleRight;
            _readout = LabelStyle(18, Cream);
            _readout.alignment = TextAnchor.MiddleRight;
            _btnNormal = Solid(new Color(0.200f, 0.160f, 0.110f));
            _btnHover = Solid(new Color(0.300f, 0.230f, 0.150f));
            _btnSelected = Solid(RomanTheme.Wine);
            _button = new GUIStyle(GUI.skin.button)
            {
                font = Loc.FontFor(18),
                fontSize = 18,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 0, 0),
                border = new RectOffset(),
                clipping = TextClipping.Clip,
            };
            _button.normal.background = _btnNormal;
            _button.hover.background = _button.active.background = _button.focused.background = _btnHover;
            _button.normal.textColor = _button.hover.textColor = _button.active.textColor = _button.focused.textColor = Cream;
            _selectedButton = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _selectedButton.normal.background = _selectedButton.hover.background =
                _selectedButton.active.background = _selectedButton.focused.background = _btnSelected;
            _selectedButton.normal.textColor = _selectedButton.hover.textColor =
                _selectedButton.active.textColor = _selectedButton.focused.textColor = Cream;
            _rebind = new GUIStyle(_selectedButton) { fontSize = 17 };
        }

        private static GUIStyle LabelStyle(int size, Color color, FontStyle weight = FontStyle.Normal)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                font = Loc.FontFor(size),
                fontSize = size,
                fontStyle = weight,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(),
            };
            style.normal.textColor = color;
            return style;
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        // Discrete changes (buttons/toggles/cycles/rebinds) persist and apply at once.
        // Sliders keep the old commit-on-close behaviour to avoid flushing PlayerPrefs
        // on every drag frame.
        private void ApplyAndSave()
        {
            GameSettings.Save();
            GameSettings.Apply(_battle);
            DisplaySettingsApplier.ApplyAll();
        }

        private void OnGUI()
        {
            if (!_open || _battle == null) return;
            if (!_battle.IsModalOwner(this))
            {
                // A new battle/restart cleared the modal registry: drop stale local state.
                _open = false;
                _capturing = -1;
                return;
            }
            EnsureStyles();
            Loc.ApplyFonts(_title, _heading, _body, _row, _readout, _button, _selectedButton, _rebind,
                _headingShadow, _spqr);
            GameSettings.EnsureLoaded();

            ProcessKeyCapture();

            int prevDepth = GUI.depth;
            Color prevColor = GUI.color;
            Matrix4x4 prevMatrix = GUI.matrix;
            bool prevEnabled = GUI.enabled;
            try
            {
                GUI.depth = -40;
                Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.02f, 0.026f, 0.036f, 0.58f));
                float scale = Mathf.Min((Screen.width - 32f) / PanelWidth, (Screen.height - 32f) / PanelHeight, 1f);
                if (scale <= 0f) return;
                GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - PanelWidth * scale) * 0.5f,
                    (Screen.height - PanelHeight * scale) * 0.5f, 0f), Quaternion.identity, Vector3.one * scale);
                DrawPanel();
            }
            finally
            {
                GUI.enabled = prevEnabled;
                GUI.depth = prevDepth;
                GUI.matrix = prevMatrix;
                GUI.color = prevColor;
            }
        }

        private static readonly string[] TabNumerals = { "I", "II", "III", "IV", "V", "VI" };

        private void DrawPanel()
        {
            RomanTheme.Panel(new Rect(0f, 0f, PanelWidth, PanelHeight), RomanTheme.Stone);
            // Laconic Roman header: carved title, SPQR mark, and a single gold hairline.
            GUI.Label(new Rect(Gutter, 18f, ContentWidth - 220f, 52f), Loc.T("Settings"), _title);
            GUI.Label(new Rect(PanelWidth - Gutter - 210f, 32f, 204f, 24f), "S · P · Q · R", _spqr);
            RomanTheme.Fill(new Rect(Gutter, 76f, ContentWidth, 1f),
                new Color(RomanTheme.Gold.r, RomanTheme.Gold.g, RomanTheme.Gold.b, 0.45f));

            const float gap = 8f;
            float tabWidth = (ContentWidth - gap * (Tabs.Length - 1)) / Tabs.Length;
            for (int i = 0; i < Tabs.Length; i++)
            {
                var tab = new Rect(Gutter + i * (tabWidth + gap), 88f, tabWidth, 40f);
                bool active = _tab == i;
                string numeral = i < TabNumerals.Length ? TabNumerals[i] + " · " : "";
                if (GUI.Button(tab, numeral + Loc.T(Tabs[i]), active ? _selectedButton : _button) && !active)
                    SelectTab(i);
                if (active)
                    RomanTheme.Fill(new Rect(tab.x, tab.yMax - 2.5f, tab.width, 2.5f), RomanTheme.Gold);
            }

            GUI.Label(new Rect(Gutter, 146f, ContentWidth, 32f), Loc.T(Tabs[_tab]), _heading);
            GUI.Label(new Rect(Gutter, 180f, ContentWidth, 24f), Loc.T(TabDescriptions[_tab]), _body);
            RomanTheme.Fill(new Rect(Gutter, 212f, ContentWidth, 1f),
                new Color(RomanTheme.GoldDim.r, RomanTheme.GoldDim.g, RomanTheme.GoldDim.b, 0.45f));
            float y = 224f;
            _rowCounter = 0;
            if (_tab == 5)
                DrawControls(Gutter, y, ContentWidth, 600f - y);
            else
            {
                switch (_tab)
                {
                    case 0: DrawGameplay(ref y); break;
                    case 1: DrawCamera(ref y); break;
                    case 2: DrawInterface(ref y); break;
                    case 3: DrawAudio(ref y); break;
                    case 4: DrawGraphics(Gutter, y, ContentWidth, 600f - y); break;
                }
            }

            RomanTheme.Rule(new Rect(Gutter, 611f, ContentWidth, 10f));
            if (GUI.Button(new Rect(Gutter, 637f, 138f, 42f), Loc.T("Back"), _button)) { Close(); return; }
            GUI.Label(new Rect(Gutter + 158f, 637f, 420f, 42f), Loc.T("Esc to go back. Changes save on exit."), _body);
            if (GUI.Button(new Rect(PanelWidth - Gutter - 310f, 637f, 158f, 42f), Loc.T("Reset this tab"), _button))
                ResetSection();
            if (GUI.Button(new Rect(PanelWidth - Gutter - 138f, 637f, 138f, 42f), Loc.T("Reset all"), _button))
            {
                GameSettings.Reset();
                RefreshOptions();
                ApplyAndSave();
            }
        }

        private void ResetSection()
        {
            switch (_tab)
            {
                case 0: GameSettings.ResetGameplay(); break;
                case 1: GameSettings.ResetCamera(); break;
                case 2: GameSettings.ResetInterface(); break;
                case 3: GameSettings.ResetAudio(); break;
                case 4: GameSettings.ResetDisplay(); break;
                default: GameSettings.ResetControls(); break;
            }
            RefreshOptions();
            ApplyAndSave();
        }

        private Rect DrawRow(string label, ref float y)
        {
            var row = new Rect(Gutter, y, ContentWidth, RowHeight - 6f);
            y += RowHeight;
            RomanTheme.Fill(row, _rowCounter++ % 2 == 0 ? RomanTheme.StoneRow : RomanTheme.StoneRowAlt);
            RomanTheme.Fill(new Rect(row.x, row.y, 3f, row.height), RomanTheme.GoldDim);
            // Carved edge: a lit hairline inside the gold margin and a shadow under the row.
            RomanTheme.Fill(new Rect(row.x + 3f, row.y, 1f, row.height), new Color(1f, 0.9f, 0.7f, 0.07f));
            RomanTheme.Fill(new Rect(row.x, row.yMax - 1f, row.width, 1f), new Color(0f, 0f, 0f, 0.35f));
            GUI.Label(new Rect(row.x + 14f, row.y, row.width - ValueWidth - 42f, row.height), label, _row);
            return new Rect(row.xMax - ValueWidth - 12f, row.y + 7f, ValueWidth, row.height - 14f);
        }

        private bool ToggleRow(string label, bool value, ref float y)
        {
            Rect control = DrawRow(label, ref y);
            control.xMin = control.xMax - 112f;
            return GUI.Button(control, Loc.T(value ? "On" : "Off"), value ? _selectedButton : _button) ? !value : value;
        }

        public static void SliderParts(Rect control, out Rect track, out Rect readout)
        {
            readout = new Rect(control.xMax - 78f, control.y, 78f, control.height);
            track = new Rect(control.x, control.center.y - 7f, readout.x - control.x - 16f, 18f);
        }

        private float SliderRow(string label, float value, float min, float max, ref float y, bool percent = false,
            string suffix = "")
        {
            Rect control = DrawRow(label, ref y);
            SliderParts(control, out Rect track, out Rect readout);
            float next = GUI.HorizontalSlider(track, value, min, max);
            GUI.Label(readout, percent ? Mathf.RoundToInt(next * 100f) + "%" : Mathf.RoundToInt(next) + suffix, _readout);
            return next;
        }

        private bool CycleRow(string label, string value, ref float y)
            => GUI.Button(DrawRow(label, ref y), value + "   ›", _button);

        private void DrawGameplay(ref float y)
        {
            if (CycleRow(Loc.T("Battle speed"), Loc.T(GameSettings.SpeedLabel(GameSettings.GameSpeed)), ref y))
            {
                float speed = GameSettings.GameSpeed;
                GameSettings.GameSpeed = speed < 1f ? 1f : speed < 2f ? 2f : speed < 4f ? 4f : 0.5f;
                ApplyAndSave();
            }
            bool startPaused = ToggleRow(Loc.T("Start battle paused"), GameSettings.StartPaused, ref y);
            if (CycleRow(Loc.T("Group rotation step"), GameSettings.GroupRotateStep + "°", ref y))
            {
                GameSettings.GroupRotateStep = GameSettings.GroupRotateStep == 45 ? 90 : 45;
                ApplyAndSave();
            }
            bool keepShape = ToggleRow(Loc.T("Preserve group shape on move"), GameSettings.PreserveGroupShape, ref y);
            bool cursor = ToggleRow(Loc.T("Show attack cursor"), GameSettings.ShowAttackCursor, ref y);
            if (startPaused == GameSettings.StartPaused && keepShape == GameSettings.PreserveGroupShape
                && cursor == GameSettings.ShowAttackCursor) return;
            GameSettings.StartPaused = startPaused;
            GameSettings.PreserveGroupShape = keepShape;
            GameSettings.ShowAttackCursor = cursor;
            ApplyAndSave();
        }

        private void DrawCamera(ref float y)
        {
            if (CycleRow(Loc.T("Camera style"), CameraStyleLabel(), ref y))
            {
                GameSettings.CameraStyleSetting = (GameSettings.CameraStyle)(((int)GameSettings.CameraStyleSetting + 1) % 3);
                ApplyAndSave();
            }
            GameSettings.CameraPanSpeed = SliderRow(Loc.T("Pan speed"), GameSettings.CameraPanSpeed, 4f, 80f, ref y);
            GameSettings.CameraZoomSpeed = SliderRow(Loc.T("Zoom speed"), GameSettings.CameraZoomSpeed, 1f, 20f, ref y);
            GameSettings.CameraRotationSpeed = SliderRow(Loc.T("Rotation speed"), GameSettings.CameraRotationSpeed, 30f, 180f, ref y, suffix: "°/s");
            bool edge = ToggleRow(Loc.T("Edge scrolling"), GameSettings.EdgeScroll, ref y);
            if (edge != GameSettings.EdgeScroll)
            {
                GameSettings.EdgeScroll = edge;
                ApplyAndSave();
            }
            GameSettings.Apply(_battle);
        }

        private static string CameraStyleLabel()
        {
            switch (GameSettings.CameraStyleSetting)
            {
                case GameSettings.CameraStyle.Classic: return Loc.T("Classic Total War");
                case GameSettings.CameraStyle.Free: return Loc.T("Free Camera");
                default: return Loc.T("Standard");
            }
        }

        private void DrawInterface(ref float y)
        {
            if (CycleRow(Loc.T("Language"), Loc.LanguageName(Loc.Language), ref y))
            {
                Loc.SetLanguage((GameLanguage)(((int)Loc.Language + 1) % 3));
                ApplyAndSave();
            }
            GameSettings.HudScale = SliderRow(Loc.T("HUD scale"), GameSettings.HudScale, 0.75f, 1.5f, ref y, true);
            bool fps = ToggleRow(Loc.T("Show FPS counter"), GameSettings.ShowFps, ref y);
            bool banners = ToggleRow(Loc.T("Show formation labels"), GameSettings.ShowFormationLabels, ref y);
            bool outline = ToggleRow(Loc.T("Show deployment outlines"), GameSettings.ShowDeploymentOutline, ref y);
            bool motion = ToggleRow(Loc.T("Animate menu highlights"), GameSettings.MenuMotion, ref y);
            if (fps == GameSettings.ShowFps
                && banners == GameSettings.ShowFormationLabels && outline == GameSettings.ShowDeploymentOutline
                && motion == GameSettings.MenuMotion) return;
            GameSettings.ShowFps = fps;
            GameSettings.ShowFormationLabels = banners;
            GameSettings.ShowDeploymentOutline = outline;
            GameSettings.MenuMotion = motion;
            ApplyAndSave();
        }

        private void DrawAudio(ref float y)
        {
            GameSettings.MasterVolume = SliderRow(Loc.T("Master volume"), GameSettings.MasterVolume, 0f, 1f, ref y, true);
            AudioListener.volume = GameSettings.MasterVolume;
            bool music = ToggleRow(Loc.T("Play soundtrack"), GameSettings.MusicEnabled, ref y);
            if (music != GameSettings.MusicEnabled)
            {
                GameSettings.MusicEnabled = music;
                ApplyAndSave();
            }
            GameSettings.MusicVolume = SliderRow(Loc.T("Music volume"), GameSettings.MusicVolume, 0f, 1f, ref y, true);
            GameSettings.SfxVolume = SliderRow(Loc.T("Interface click volume"), GameSettings.SfxVolume, 0f, 1f, ref y, true);
        }

        private static readonly string[] ShadowLabels = { "Off", "Low", "Medium", "High", "Ultra" };
        private static readonly string[] DetailLabels = { "Low", "Medium", "High" };
        private static readonly string[] GrassLabels = { "Off", "Low", "Medium", "High" };
        private static readonly string[] AaLabels = { "Off", "2x MSAA", "4x MSAA", "8x MSAA" };

        private void DrawGraphics(float x, float topY, float panelW, float panelH)
        {
            const int rowCount = 12;
            var content = new Rect(0f, 0f, panelW - 24f, rowCount * RowHeight);
            _scroll = GUI.BeginScrollView(new Rect(x, topY, panelW, panelH), _scroll, content, false, true);
            float y = 0f;
            float savedGutter = Gutter;
            float innerW = content.width;
            if (ScrollCycleRow(innerW, Loc.T("Display mode"), FullscreenLabel(), ref y))
            {
                GameSettings.Fullscreen = (GameSettings.FullscreenMode)(((int)GameSettings.Fullscreen + 1) % 3);
                ApplyAndSave();
            }
            if (ScrollCycleRow(innerW, Loc.T("Resolution"), ResolutionLabel(), ref y)) CycleResolution();
            if (ScrollCycleRow(innerW, Loc.T("Vertical sync"), VSyncLabel(), ref y))
            {
                GameSettings.VSync = (GameSettings.VSyncMode)(((int)GameSettings.VSync + 1) % 3);
                ApplyAndSave();
            }
            if (ScrollCycleRow(innerW, Loc.T("Quality"), QualityLabel(), ref y)) CycleQuality();
            if (ScrollCycleRow(innerW, Loc.T("Frame rate limit"), FpsCapLabel(), ref y)) CycleFpsCap();
            if (ScrollCycleRow(innerW, Loc.T("Shadow quality"), Loc.T(ShadowLabels[Mathf.Clamp(GameSettings.ShadowQualityLevel, 0, 4)]), ref y))
            {
                GameSettings.ShadowQualityLevel = (GameSettings.ShadowQualityLevel + 1) % 5;
                ApplyAndSave();
            }
            bool nextUnitShadows = ScrollToggleRow(innerW, Loc.T("Unit shadows"), GameSettings.UnitShadows, ref y);
            if (nextUnitShadows != GameSettings.UnitShadows)
            {
                GameSettings.UnitShadows = nextUnitShadows;
                ApplyAndSave();
            }
            if (ScrollCycleRow(innerW, Loc.T("Unit detail"), Loc.T(DetailLabels[Mathf.Clamp(GameSettings.UnitDetail, 0, 2)]), ref y))
            {
                GameSettings.UnitDetail = (GameSettings.UnitDetail + 1) % 3;
                ApplyAndSave();
            }
            if (ScrollCycleRow(innerW, Loc.T("Grass & ground cover"), Loc.T(GrassLabels[Mathf.Clamp(GameSettings.GrassDetail, 0, 3)]), ref y))
            {
                GameSettings.GrassDetail = (GameSettings.GrassDetail + 1) % 4;
                ApplyAndSave();
            }
            if (ScrollCycleRow(innerW, Loc.T("Trees & buildings"), Loc.T(DetailLabels[Mathf.Clamp(GameSettings.SceneryDetail, 0, 2)]), ref y))
            {
                GameSettings.SceneryDetail = (GameSettings.SceneryDetail + 1) % 3;
                ApplyAndSave();
            }
            if (ScrollCycleRow(innerW, Loc.T("Anti-aliasing"), Loc.T(AaLabels[Mathf.Clamp(GameSettings.AntiAliasing, 0, 3)]), ref y))
            {
                GameSettings.AntiAliasing = (GameSettings.AntiAliasing + 1) % 4;
                ApplyAndSave();
            }
            bool nextAniso = ScrollToggleRow(innerW, Loc.T("Anisotropic filtering"), GameSettings.AnisotropicFiltering, ref y);
            if (nextAniso != GameSettings.AnisotropicFiltering)
            {
                GameSettings.AnisotropicFiltering = nextAniso;
                ApplyAndSave();
            }
            GUI.EndScrollView();
            _ = savedGutter;
        }

        private Rect DrawScrollRow(float width, string label, ref float y)
        {
            var row = new Rect(0f, y, width, RowHeight - 6f);
            y += RowHeight;
            RomanTheme.Fill(row, _rowCounter++ % 2 == 0 ? RomanTheme.StoneRow : RomanTheme.StoneRowAlt);
            RomanTheme.Fill(new Rect(row.x, row.y, 3f, row.height), RomanTheme.GoldDim);
            RomanTheme.Fill(new Rect(row.x + 3f, row.y, 1f, row.height), new Color(1f, 0.9f, 0.7f, 0.07f));
            RomanTheme.Fill(new Rect(row.x, row.yMax - 1f, row.width, 1f), new Color(0f, 0f, 0f, 0.35f));
            GUI.Label(new Rect(row.x + 14f, row.y, row.width - ValueWidth - 42f, row.height), label, _row);
            return new Rect(row.xMax - ValueWidth - 12f, row.y + 7f, ValueWidth, row.height - 14f);
        }

        private bool ScrollCycleRow(float width, string label, string value, ref float y)
        {
            Rect control = DrawScrollRow(width, label, ref y);
            return GUI.Button(control, value, _button);
        }

        private bool ScrollToggleRow(float width, string label, bool value, ref float y)
        {
            Rect control = DrawScrollRow(width, label, ref y);
            control.xMin = control.xMax - 112f;
            return GUI.Button(control, Loc.T(value ? "On" : "Off"), value ? _selectedButton : _button) ? !value : value;
        }

        private static string FullscreenLabel()
        {
            switch (GameSettings.Fullscreen)
            {
                case GameSettings.FullscreenMode.BorderlessWindowed: return Loc.T("Borderless Windowed");
                case GameSettings.FullscreenMode.ExclusiveFullscreen: return Loc.T("Exclusive Fullscreen");
                default: return Loc.T("Windowed");
            }
        }

        private string ResolutionLabel()
        {
            if (GameSettings.ResolutionNative || _resolutions == null || _resolutions.Length == 0)
            {
                Resolution r = Screen.currentResolution;
                return Loc.T("Native (") + r.width + "x" + r.height + ")";
            }
            int idx = Mathf.Clamp(GameSettings.ResolutionIndex, 0, _resolutions.Length - 1);
            return _resolutions[idx].width + "x" + _resolutions[idx].height;
        }

        private void CycleResolution()
        {
            int slots = (_resolutions != null ? _resolutions.Length : 0) + 1;
            int cur = GameSettings.ResolutionNative ? 0 : GameSettings.ResolutionIndex + 1;
            int next = slots > 0 ? (cur + 1) % slots : 0;
            if (next == 0 || next - 1 >= (_resolutions != null ? _resolutions.Length : 0))
            {
                GameSettings.ResolutionNative = true;
                GameSettings.ResolutionIndex = 0;
            }
            else
            {
                GameSettings.ResolutionNative = false;
                GameSettings.ResolutionIndex = next - 1;
            }
            ApplyAndSave();
        }

        private static string VSyncLabel()
        {
            switch (GameSettings.VSync)
            {
                case GameSettings.VSyncMode.Off: return Loc.T("Off");
                case GameSettings.VSyncMode.EverySecondVBlank: return Loc.T("Every 2nd VBlank");
                default: return Loc.T("Every VBlank");
            }
        }

        private string QualityLabel()
        {
            if (_qualityNames == null || _qualityNames.Length == 0) return Loc.T("Default");
            return _qualityNames[Mathf.Clamp(GameSettings.QualityLevel, 0, _qualityNames.Length - 1)];
        }

        private void CycleQuality()
        {
            if (_qualityNames == null || _qualityNames.Length == 0) return;
            GameSettings.QualityLevel = (GameSettings.QualityLevel + 1) % _qualityNames.Length;
            ApplyAndSave();
        }

        private static string FpsCapLabel()
        {
            int cap = GameSettings.FpsCap;
            return cap == 0 ? Loc.T("Uncapped") : cap + Loc.T(" FPS");
        }

        private void CycleFpsCap()
        {
            int cur = -1;
            for (int i = 0; i < FpsCaps.Length; i++)
                if (FpsCaps[i] == GameSettings.FpsCap) cur = i;
            GameSettings.FpsCap = FpsCaps[(cur + 1) % FpsCaps.Length];
            ApplyAndSave();
        }

        private void DrawControls(float x, float y, float panelW, float panelH)
        {
            var actions = GameSettings.AllActions;
            const float rowHeight = 46f;
            var content = new Rect(0f, 0f, panelW - 24f, actions.Length * rowHeight);
            _scroll = GUI.BeginScrollView(new Rect(x, y, panelW, panelH), _scroll, content, false, true);
            for (int i = 0; i < actions.Length; i++)
            {
                var row = new Rect(0f, i * rowHeight, content.width, rowHeight - 4f);
                RomanTheme.Fill(row, i % 2 == 0 ? RomanTheme.StoneRow : RomanTheme.StoneRowAlt);
                RomanTheme.Fill(new Rect(row.x, row.y, 3f, row.height), RomanTheme.GoldDim);
                GUI.Label(new Rect(14f, row.y, row.width - 352f, row.height), Loc.T(GameSettings.ActionLabel(actions[i])), _row);
                var key = new Rect(row.xMax - ValueWidth - 12f, row.y + 4f, ValueWidth, row.height - 8f);
                string text = _capturing == i ? Loc.T("Press a key…") : GameSettings.KeyLabel(actions[i]);
                if (GUI.Button(key, text, _capturing == i ? _rebind : _button)) _capturing = i;
            }
            GUI.EndScrollView();
        }

        // Called from OnGUI: while a rebind row is armed, the next non-Esc key press
        // becomes that action's binding (with the held modifiers).
        private void ProcessKeyCapture()
        {
            if (_capturing < 0) return;
            Event e = Event.current;
            if (e == null || e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.Escape)
            {
                _capturing = -1;
                e.Use();
                return;
            }
            if (e.keyCode == KeyCode.None) return;
            if (IsModifierKey(e.keyCode))
            {
                e.Use(); // a bare modifier press is not a rebind: keep capturing
                return;
            }
            GameSettings.SetKey(GameSettings.AllActions[_capturing], e.keyCode, ModsFrom(e.modifiers));
            _capturing = -1;
            e.Use();
            ApplyAndSave();
        }

        private static GameSettings.KeyMods ModsFrom(EventModifiers em)
        {
            GameSettings.KeyMods m = GameSettings.KeyMods.None;
            if ((em & EventModifiers.Shift) != 0) m |= GameSettings.KeyMods.Shift;
            if ((em & EventModifiers.Control) != 0) m |= GameSettings.KeyMods.Control;
            if ((em & EventModifiers.Alt) != 0) m |= GameSettings.KeyMods.Alt;
            if ((em & EventModifiers.Command) != 0) m |= GameSettings.KeyMods.Control;
            return m;
        }

        private static bool IsModifierKey(KeyCode k)
            => k == KeyCode.LeftControl || k == KeyCode.RightControl
            || k == KeyCode.LeftShift || k == KeyCode.RightShift
            || k == KeyCode.LeftAlt || k == KeyCode.RightAlt
            || k == KeyCode.LeftMeta || k == KeyCode.RightMeta;

        private void Update()
        {
            if (_battle == null) _battle = GetComponentInParent<BattleBootstrap>();
            if (_battle == null) return;

            // Resolve Escape through the one boundary first (topmost modal wins). This keeps
            // menu Settings and in-battle Settings behaving identically without Update races.
            _battle.HandleEscapeOnce();

            if (!_open) return;
            if (!_battle.IsModalOwner(this))
            {
                // New battle/restart cleared the registry: drop state without re-saving.
                _open = false;
                _capturing = -1;
            }
        }

        private void OnDestroy()
        {
            if (_battle != null)
            {
                _battle.UnregisterEscapeHandler(this);
                _battle.UnregisterModal(this);
            }
            if (_btnNormal != null) Destroy(_btnNormal);
            if (_btnHover != null) Destroy(_btnHover);
            if (_btnSelected != null) Destroy(_btnSelected);
        }
    }
}
