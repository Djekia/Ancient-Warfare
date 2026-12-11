using System;
using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;
using AncientWarfare.Sim;

namespace AncientWarfare.UI
{
    // IMGUI "Custom Battle" setup panel.
    //
    // Ownership: this view owns only its own selection state; BattleBootstrap owns the
    // menu/session. While IsOpen, MenuVisible stays true and Bootstrap's ticker already
    // skips simulation whenever MenuVisible is true, so the clock remains paused for the
    // whole setup. Escape/Back only close this view: they never resume, rebuild, unpause
    // or otherwise touch an existing session.
    //
    // Selections are indices into cached catalogs, so every submitted value is a real
    // catalog id/ordinal, never a display name (e.g. "grassland", not "Plains").
    public sealed class CustomBattleSetupView : MonoBehaviour
    {
        private const float DesignW = 1920f;
        private const float DesignH = 1080f;
        private const int PanelDepth = -30;
        private const string StartControl = "AW_CustomBattle_Start";
        private const string BackControl = "AW_CustomBattle_Back";

        private static readonly Color Cream = new Color(0.95f, 0.89f, 0.76f);
        private static readonly Color Ink = new Color(0.11f, 0.15f, 0.17f);
        private static readonly Color Bronze = new Color(0.31f, 0.22f, 0.13f);
        private static readonly Color Muted = new Color(0.27f, 0.33f, 0.34f);
        private static readonly Color ErrorColor = new Color(0.58f, 0.13f, 0.10f);

        private BattleBootstrap _boot;

        public bool IsOpen { get; private set; }

        // ---- cached catalogs: built once, never inside OnGUI ----
        private bool _dataReady;
        private List<FactionDefinition> _factions;
        private List<BattlefieldDefinition> _maps;
        private string[] _factionIds;
        private string[] _mapIds;
        private string[] _mapDescriptions;
        private int[] _weatherValues;
        private string[] _weatherLabels;

        // ---- selection: indices into the cached catalogs ----
        private int _factionA, _presetA, _factionB, _presetB, _map, _weather;
        private string _error = "";
        private bool _clearFocus;

        private static readonly string[] Modes = { "Field Battle", "Timed Battle", "Hold Ground", "City Siege" };
        private static readonly string[] Difficulties = { "Easy", "Standard", "Hard" };
        private static readonly string[] TimeLabels = { "Unlimited", "2 minutes", "5 minutes", "10 minutes", "20 minutes" };
        private static readonly int[] TimeLimits = { 0, 120, 300, 600, 1200 };

        private int _mode, _difficulty, _time, _playerTeam, _siegeAttackerTeam, _siegeRams = 2;
        private readonly ArmyEditor _a = new ArmyEditor();
        private readonly ArmyEditor _b = new ArmyEditor();
        private List<ArmyCompositionStore.SavedArmy> _saved = new List<ArmyCompositionStore.SavedArmy>();
        private string _mapText = "", _mapDescText = "", _weatherText = "";

        // Lazily-loaded battlefield preview textures (Resources/MapPreviews/<mapId>),
        // baked from the same renders MapPreviewTests produces. Keyed by map id;
        // a null entry means "tried, missing" so we never re-load every frame.
        private readonly Dictionary<string, Texture2D> _mapPreviews = new Dictionary<string, Texture2D>();

        private sealed class ArmyEditor
        {
            public int FactionIndex, PresetIndex, Formations, Soldiers, SavedIndex;
            public string SaveName;
            public bool Edited;
            public int[] Counts = Array.Empty<int>();
        }

        // ---- cached IMGUI state ----
        private bool _stylesReady;
        private Font _serif;
        private Texture2D _frame, _parchment, _header, _field, _line;
        private Texture2D _normal, _hover, _pressed, _primaryTex, _primaryHoverTex;
        private GUIStyle _title, _section, _caption, _value, _arrow;
        private GUIStyle _rosterText, _rosterNumber, _rosterButton, _desc, _errorStyle, _button, _hint, _small, _textField;
        private GUIStyle _primaryButton;

        private void Awake()
        {
            Bind();
            EnsureData();
            if (_boot != null)
                _boot.RegisterEscapeHandler(this, BattleBootstrap.EscapePrioritySetup, HandleEscape, true);
        }

        private bool HandleEscape()
        {
            if (!IsOpen) return false;
            Close(); // closes setup only; never resumes or rebuilds a session
            return true;
        }

        private void Bind()
        {
            if (_boot != null) return;
            _boot = GetComponentInParent<BattleBootstrap>();
            if (_boot == null) _boot = FindObjectOfType<BattleBootstrap>();
        }

        // Resets selections from the bootstrap's current configuration fields. Reads only:
        // no session, clock or menu state is written here.
        public void Open()
        {
            Bind();
            EnsureData();
            _factionA = IndexOfFaction(_boot != null ? _boot.FactionA : null);
            _factionB = IndexOfFaction(_boot != null ? _boot.FactionB : null);
            _map = IndexOfMap(_boot != null ? _boot.Map : null);
            _weather = IndexOfWeather(_boot != null ? _boot.WeatherOverride : -1);
            _presetA = IndexOfPreset(_factionA, _boot != null ? _boot.PresetA : null);
            _presetB = IndexOfPreset(_factionB, _boot != null ? _boot.PresetB : null);
            BattleRules rules = _boot != null ? _boot.Rules : BattleRules.Standard;
            _mode = (int)rules.Mode;
            _difficulty = (int)rules.Difficulty;
            _playerTeam = rules.PlayerTeam;
            _siegeAttackerTeam = rules.SiegeAttackerTeam == 1 ? 1 : 0;
            _siegeRams = Mathf.Clamp(rules.SiegeRams, 0, BattleRules.MaxSiegeRams);
            _time = Mathf.Max(0, Array.IndexOf(TimeLimits, rules.TimeLimitSeconds));
            if (_mode == (int)BattleMode.Timed && _time == 0) _time = 2;
            LoadArmy(_a, _factionA, _presetA, _boot?.CustomRoster(0));
            LoadArmy(_b, _factionB, _presetB, _boot?.CustomRoster(1));
            _saved = ArmyCompositionStore.Load();
            _error = "";
            _clearFocus = true;
            RefreshText();
            IsOpen = true;
            if (_boot != null) _boot.RegisterModal(this);
        }

        // Closes the panel only. Never resumes or rebuilds an existing session.
        public void Close()
        {
            IsOpen = false;
            _error = "";
            if (_boot != null) _boot.UnregisterModal(this);
        }

        // Validates, then delegates the actual start to the bootstrap worker. On any
        // failure the menu/session are left untouched and the reason is shown on the panel.
        public bool Submit()
        {
            if (!IsOpen) return false;
            Bind();
            EnsureData();
            if (_boot == null) { _error = "Battle root is unavailable."; return false; }
            if (!_boot.MenuVisible)
            {
                _error = "Return to the menu before starting a battle.";
                return false;
            }

            string problem = Validate();
            if (problem != null) { _error = problem; return false; }

            string factionA = _factionIds[_factionA];
            string factionB = _factionIds[_factionB];
            string presetA = _factions[_factionA].Presets[_presetA].PresetName;
            string presetB = _factions[_factionB].Presets[_presetB].PresetName;
            string map = _mapIds[_map];
            int weather = _weatherValues[_weather];

            var rules = new BattleRules
            {
                Mode = (BattleMode)_mode,
                Difficulty = (BattleDifficulty)_difficulty,
                PlayerTeam = _playerTeam,
                TimeLimitSeconds = TimeLimits[_time],
                SiegeAttackerTeam = _siegeAttackerTeam,
                SiegeRams = _siegeRams,
            };
            bool started = _boot.StartCustomBattle(factionA, presetA, factionB, presetB, map, weather,
                rules, EditedRoster(_a), EditedRoster(_b));
            if (!started)
            {
                _error = "The battle could not be started with these settings.";
                return false;
            }
            _error = "";
            IsOpen = false;
            if (_boot != null) _boot.UnregisterModal(this);
            return true;
        }

        // ---- catalog cache -------------------------------------------------

        private void EnsureData()
        {
            if (_dataReady) return;
            // Copy: the editor prunes this list, and AllFactions() is now a shared cache.
            _factions = new List<FactionDefinition>(ArmyPresets.AllFactions() ?? new List<FactionDefinition>());
            _maps = BattlefieldCatalog.AllBattlefields() ?? new List<BattlefieldDefinition>();
            _factions.RemoveAll(f => f == null || string.IsNullOrEmpty(f.FactionId));
            _maps.RemoveAll(m => m == null || string.IsNullOrEmpty(m.Id));

            _factionIds = new string[_factions.Count];
            for (int i = 0; i < _factions.Count; i++) _factionIds[i] = _factions[i].FactionId;

            _mapIds = new string[_maps.Count];
            _mapDescriptions = new string[_maps.Count];
            for (int i = 0; i < _maps.Count; i++)
            {
                _mapIds[i] = _maps[i].Id;
                _mapDescriptions[i] = Describe(_maps[i]);
            }

            WeatherState.Preset[] presets = (WeatherState.Preset[])Enum.GetValues(typeof(WeatherState.Preset));
            _weatherValues = new int[presets.Length + 1];
            _weatherLabels = new string[presets.Length + 1];
            _weatherValues[0] = -1;
            _weatherLabels[0] = "Map Default";
            for (int i = 0; i < presets.Length; i++)
            {
                _weatherValues[i + 1] = (int)presets[i];
                _weatherLabels[i + 1] = presets[i].ToString();
            }
            _dataReady = true;
        }

        // Composed from real catalog fields (there is no Description member on the
        // definition), including the catalog id so the selector's identity is visible.
        private static string Describe(BattlefieldDefinition b)
        {
            return b.Description;
        }

        private static int Wrap(int v, int count)
            => count <= 0 ? 0 : (v % count + count) % count;

        private int IndexOfFaction(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            for (int i = 0; i < _factionIds.Length; i++)
                if (string.Equals(_factionIds[i], id, StringComparison.Ordinal)) return i;
            return 0;
        }

        private int IndexOfMap(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            for (int i = 0; i < _mapIds.Length; i++)
                if (string.Equals(_mapIds[i], id, StringComparison.Ordinal)) return i;
            return 0;
        }

        private int IndexOfWeather(int value)
        {
            for (int i = 0; i < _weatherValues.Length; i++)
                if (_weatherValues[i] == value) return i;
            return 0;
        }

        // Boot's "" preset means "first preset of this faction"; an unknown name can
        // never survive, so a stale preset is impossible.
        private int IndexOfPreset(int factionIndex, string name)
        {
            FactionDefinition f = Faction(factionIndex);
            if (f == null || f.Presets == null || f.Presets.Count == 0) return 0;
            if (!string.IsNullOrEmpty(name))
                for (int i = 0; i < f.Presets.Count; i++)
                    if (f.Presets[i] != null &&
                        string.Equals(f.Presets[i].PresetName, name, StringComparison.Ordinal)) return i;
            return 0;
        }

        private FactionDefinition Faction(int i)
            => (i >= 0 && i < _factions.Count) ? _factions[i] : null;

        private BattlefieldDefinition Map(int i)
            => (i >= 0 && i < _maps.Count) ? _maps[i] : null;

        private FactionDefinition.ArmyPreset Preset(int factionIndex, int presetIndex)
        {
            FactionDefinition f = Faction(factionIndex);
            if (f == null || f.Presets == null || f.Presets.Count == 0) return null;
            return f.Presets[Mathf.Clamp(presetIndex, 0, f.Presets.Count - 1)];
        }

        private int PresetCount(int factionIndex)
        {
            FactionDefinition f = Faction(factionIndex);
            return (f != null && f.Presets != null) ? f.Presets.Count : 0;
        }

        // ---- validation ----------------------------------------------------

        private string Validate()
        {
            if (!_dataReady) EnsureData();
            if (_factions.Count == 0) return "The faction catalog is empty.";
            if (_maps.Count == 0) return "The battlefield catalog is empty.";
            if (_factionA < 0 || _factionA >= _factions.Count) return "Select a valid faction for Army A.";
            if (_factionB < 0 || _factionB >= _factions.Count) return "Select a valid faction for Army B.";
            if (_map < 0 || _map >= _maps.Count) return "Select a valid battlefield.";
            if (_weather < 0 || _weather >= _weatherValues.Length) return "Select valid weather.";

            // The same faction on both sides is deliberately allowed.
            FactionDefinition fa = _factions[_factionA];
            FactionDefinition fb = _factions[_factionB];
            if (fa.Presets == null || fa.Presets.Count == 0) return "The player faction has no army preset.";
            if (fb.Presets == null || fb.Presets.Count == 0) return "The enemy faction has no army preset.";
            if (_presetA < 0 || _presetA >= fa.Presets.Count || fa.Presets[_presetA] == null)
                return "Select a valid player army preset.";
            if (_presetB < 0 || _presetB >= fb.Presets.Count || fb.Presets[_presetB] == null)
                return "Select a valid enemy army preset.";
            if (string.IsNullOrEmpty(_factionIds[_factionA]) || string.IsNullOrEmpty(_factionIds[_factionB]))
                return "A faction id is missing.";
            if (string.IsNullOrEmpty(fa.Presets[_presetA].PresetName) ||
                string.IsNullOrEmpty(fb.Presets[_presetB].PresetName))
                return "An army preset id is missing.";
            if (string.IsNullOrEmpty(_mapIds[_map])) return "The battlefield id is missing.";
            EnsureArmy(_a, _factionA, _presetA);
            EnsureArmy(_b, _factionB, _presetB);
            if (_a.Formations == 0 || _b.Formations == 0) return "Add at least one formation to each army.";
            int w = _weatherValues[_weather];
            if (w < -1 || (w >= 0 && !Enum.IsDefined(typeof(WeatherState.Preset), w)))
                return "Select valid weather.";
            return null;
        }

        // ---- cached text ---------------------------------------------------

        private void RefreshText()
        {
            if (!_dataReady) EnsureData();
            BattlefieldDefinition m = Map(_map);
            _mapText = m != null ? m.BattlefieldName : Loc.T("(none)");
            _mapDescText = (_map >= 0 && _map < _mapDescriptions.Length) ? _mapDescriptions[_map] : "";

            int wi = Mathf.Clamp(_weather, 0, _weatherLabels.Length - 1);
            _weatherText = _weatherLabels[wi];
        }

        private void EnsureArmy(ArmyEditor editor, int factionIndex, int presetIndex)
        {
            if (editor.FactionIndex != factionIndex || editor.PresetIndex != presetIndex)
                LoadArmy(editor, factionIndex, presetIndex);
        }

        private void LoadArmy(ArmyEditor editor, int factionIndex, int presetIndex,
            IReadOnlyList<FactionDefinition.CompositionEntry> saved = null)
        {
            editor.FactionIndex = factionIndex;
            editor.PresetIndex = presetIndex;
            editor.Edited = saved != null;
            var faction = Faction(factionIndex);
            var composition = saved ?? Preset(factionIndex, presetIndex)?.Composition;
            editor.Counts = new int[faction?.Roster.Count ?? 0];
            if (composition != null)
            {
                foreach (var item in composition)
                for (int i = 0; i < editor.Counts.Length; i++)
                    if (faction.Roster[i].UnitName == item.UnitName) editor.Counts[i] += item.Count;
            }
            UpdateArmyTotals(editor);
        }

        private void UpdateArmyTotals(ArmyEditor editor)
        {
            var roster = Faction(editor.FactionIndex)?.Roster;
            editor.Formations = editor.Soldiers = 0;
            for (int i = 0; i < editor.Counts.Length; i++)
            {
                editor.Formations += editor.Counts[i];
                editor.Soldiers += editor.Counts[i] * roster[i].UnitSize;
            }
        }

        private IReadOnlyList<FactionDefinition.CompositionEntry> EditedRoster(ArmyEditor editor)
        {
            if (!editor.Edited) return null;
            var composition = new List<FactionDefinition.CompositionEntry>();
            var roster = Faction(editor.FactionIndex).Roster;
            for (int i = 0; i < editor.Counts.Length; i++)
                if (editor.Counts[i] > 0)
                    composition.Add(new FactionDefinition.CompositionEntry(roster[i].UnitName, editor.Counts[i]));
            return composition;
        }

        // ---- styles --------------------------------------------------------

        private static Texture2D Solid(Color color)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, color);
            t.Apply();
            return t;
        }

        // 9-slice bronze plate with a lit top/left and shadowed bottom/right bevel, so frames
        // and plaques read as carved metal rather than flat rectangles. `border` = 2 on the
        // using style keeps the bevel crisp.
        private static Texture2D BronzeBevel(int w, int h, Color baseC, Color light, Color dark)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = baseC;
                    if (y >= h - 2) c = dark;
                    else if (y <= 1) c = light;
                    if (x >= w - 2) c = Color.Lerp(c, dark, 0.5f);
                    else if (x <= 1) c = Color.Lerp(c, light, 0.5f);
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
            return t;
        }

        // Warm mottled parchment (aged, tactile). Deterministic, no Random: a low-frequency
        // weave plus a couple of fixed darker stains.
        private static Texture2D Parchment(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color paper = new Color(0.91f, 0.85f, 0.71f, 1f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float fx = x / (float)w, fy = y / (float)h;
                    float weave = Mathf.Sin(fx * 41f) * Mathf.Sin(fy * 29f) * 0.018f;
                    float grain = Mathf.Sin(fx * 133.7f + fy * 97.3f) * 0.012f;
                    Color c = paper + new Color(weave + grain, weave + grain * 0.7f, weave * 0.6f + grain * 0.4f, 0f);
                    // Fixed soft stains for age.
                    float s1 = Mathf.Exp(-(((fx - 0.24f) * (fx - 0.24f)) * 26f + ((fy - 0.70f) * (fy - 0.70f)) * 18f)) * 0.06f;
                    float s2 = Mathf.Exp(-(((fx - 0.80f) * (fx - 0.80f)) * 20f + ((fy - 0.22f) * (fy - 0.22f)) * 28f)) * 0.05f;
                    c.r -= (s1 + s2) * 0.5f;
                    c.g -= (s1 + s2) * 0.7f;
                    c.b -= (s1 + s2) * 0.9f;
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
            return t;
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _frame = BronzeBevel(32, 32, new Color(0.42f, 0.31f, 0.17f), new Color(0.68f, 0.54f, 0.32f), new Color(0.20f, 0.14f, 0.08f));
            _parchment = Parchment(96, 64);
            _header = Solid(new Color(0.27f, 0.19f, 0.11f, 1f));
            _field = Solid(new Color(0.84f, 0.77f, 0.62f, 1f));
            _line = Solid(new Color(0.55f, 0.42f, 0.24f, 1f));
            _normal = BronzeBevel(16, 16, new Color(0.30f, 0.22f, 0.13f), new Color(0.52f, 0.40f, 0.24f), new Color(0.16f, 0.11f, 0.06f));
            _hover = BronzeBevel(16, 16, new Color(0.46f, 0.33f, 0.17f), new Color(0.74f, 0.58f, 0.32f), new Color(0.20f, 0.14f, 0.08f));
            _pressed = BronzeBevel(16, 16, new Color(0.20f, 0.14f, 0.08f), new Color(0.34f, 0.26f, 0.15f), new Color(0.11f, 0.07f, 0.04f));
            _primaryTex = BronzeBevel(16, 16, new Color(0.38f, 0.12f, 0.105f), new Color(0.62f, 0.26f, 0.20f), new Color(0.19f, 0.06f, 0.05f));
            _primaryHoverTex = BronzeBevel(16, 16, new Color(0.52f, 0.18f, 0.14f), new Color(0.78f, 0.36f, 0.26f), new Color(0.24f, 0.08f, 0.06f));

            // Shared Roman artwork, generated once into cached textures (the main menu uses
            // the same generators). No per-frame texture or style creation.

            _serif = Loc.FontFor(32);
            GUISkin skin = GUI.skin;
            Font font = _serif != null ? _serif : (skin != null ? skin.label.font : null);
            GUIStyle labelBase = skin != null ? skin.label : new GUIStyle();
            GUIStyle buttonBase = skin != null ? skin.button : new GUIStyle();

            _title = new GUIStyle(labelBase)
            {
                font = font, fontSize = 46, alignment = TextAnchor.MiddleCenter,
                wordWrap = false, clipping = TextClipping.Clip
            };
            _title.normal.textColor = Cream;

            _section = new GUIStyle(labelBase)
            {
                font = font, fontSize = 27, fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft, wordWrap = false
            };
            _section.normal.textColor = Bronze;

            _caption = new GUIStyle(labelBase)
            {
                fontSize = 18, alignment = TextAnchor.MiddleLeft,
                wordWrap = false, clipping = TextClipping.Clip
            };
            _caption.normal.textColor = Muted;

            _value = new GUIStyle(labelBase)
            {
                font = font, fontSize = 23, alignment = TextAnchor.MiddleCenter,
                wordWrap = false, clipping = TextClipping.Clip
            };
            _value.normal.textColor = Ink;

            _rosterText = new GUIStyle(labelBase)
            {
                fontSize = 22, alignment = TextAnchor.MiddleLeft, padding = new RectOffset()
            };
            _rosterText.normal.textColor = Ink;
            _rosterNumber = new GUIStyle(_rosterText)
            {
                alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold
            };

            _desc = new GUIStyle(labelBase)
            {
                fontSize = 18, alignment = TextAnchor.UpperLeft,
                wordWrap = true, clipping = TextClipping.Clip
            };
            _desc.normal.textColor = Muted;

            _errorStyle = new GUIStyle(labelBase)
            {
                fontSize = 21, alignment = TextAnchor.MiddleCenter,
                wordWrap = true, clipping = TextClipping.Clip
            };
            _errorStyle.normal.textColor = ErrorColor;

            _hint = new GUIStyle(labelBase)
            {
                fontSize = 17, alignment = TextAnchor.MiddleLeft, wordWrap = true
            };
            _hint.normal.textColor = Muted;

            _arrow = new GUIStyle(buttonBase)
            {
                fontSize = 28, alignment = TextAnchor.MiddleCenter, wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0), border = new RectOffset(0, 0, 0, 0)
            };
            _button = new GUIStyle(buttonBase)
            {
                font = font, fontSize = 25, alignment = TextAnchor.MiddleCenter,
                wordWrap = false, padding = new RectOffset(14, 14, 6, 6),
                border = new RectOffset(2, 2, 2, 2)
            };
            ApplyButtonColors(_arrow);
            ApplyButtonColors(_button);
            _rosterButton = new GUIStyle(_arrow) { fontSize = 23 };
            _small = new GUIStyle(_rosterButton) { fontSize = 17 };
            _textField = new GUIStyle(skin != null ? skin.textField : new GUIStyle())
            {
                font = font, fontSize = 18, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(7, 7, 2, 2)
            };
            _textField.normal.textColor = Ink;
            _primaryButton = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _primaryButton.normal.background = _primaryTex;
            _primaryButton.hover.background = _primaryButton.focused.background = _primaryHoverTex;
            _primaryButton.active.background = _primaryTex;
            _primaryButton.normal.textColor = Cream;
            _primaryButton.hover.textColor = Color.white;
            _primaryButton.focused.textColor = Color.white;
            _primaryButton.active.textColor = Cream;

            _stylesReady = true;
        }

        private void ApplyButtonColors(GUIStyle s)
        {
            s.normal.background = _normal;
            s.hover.background = _hover;
            s.focused.background = _hover;
            s.active.background = _pressed;
            s.normal.textColor = Cream;
            s.hover.textColor = Color.white;
            s.focused.textColor = Color.white;
            s.active.textColor = Cream;
        }

        private void OnDestroy()
        {
            if (_boot != null)
            {
                _boot.UnregisterEscapeHandler(this);
                _boot.UnregisterModal(this);
            }
            if (_frame != null) Destroy(_frame);
            if (_parchment != null) Destroy(_parchment);
            if (_header != null) Destroy(_header);
            if (_field != null) Destroy(_field);
            if (_line != null) Destroy(_line);
            if (_normal != null) Destroy(_normal);
            if (_hover != null) Destroy(_hover);
            if (_pressed != null) Destroy(_pressed);
            if (_primaryTex != null) Destroy(_primaryTex);
            if (_primaryHoverTex != null) Destroy(_primaryHoverTex);
            if (_serif != null) Destroy(_serif);
        }

        // ---- drawing -------------------------------------------------------

        private void OnGUI()
        {
            if (!IsOpen) return;
            if (_boot == null) Bind();
            if (_boot == null) return;                    // retry on a later OnGUI
            if (!_boot.MenuVisible)                      // session started elsewhere
            {
                IsOpen = false;
                _error = "";
                _boot.UnregisterModal(this);
                return;
            }
            EnsureData();
            EnsureStyles();
            Loc.ApplyFonts(_title, _section, _caption, _value, _rosterText, _rosterNumber,
                _desc, _errorStyle, _hint, _arrow, _button, _rosterButton, _primaryButton);

            Color savedColor = GUI.color;
            Matrix4x4 savedMatrix = GUI.matrix;
            int savedDepth = GUI.depth;
            bool savedEnabled = GUI.enabled;
            GUISkin savedSkin = GUI.skin;
            Font savedFont = savedSkin != null ? savedSkin.font : null;
            try
            {
                GUI.depth = PanelDepth;
                GUI.color = Color.white;
                GUI.enabled = true;

                if (_clearFocus) { GUI.FocusControl(""); _clearFocus = false; }
                HandleKeys();                            // single activation path, no Update()
                if (!IsOpen) return;

                float scale = Mathf.Min(Screen.width / DesignW, Screen.height / DesignH);
                if (scale <= 0f) return;
                GUI.matrix = Matrix4x4.TRS(
                    new Vector3((Screen.width - DesignW * scale) * 0.5f,
                                (Screen.height - DesignH * scale) * 0.5f, 0f),
                    Quaternion.identity, new Vector3(scale, scale, 1f));
                DrawPanel();
            }
            finally
            {
                GUI.enabled = savedEnabled;
                GUI.depth = savedDepth;
                GUI.matrix = savedMatrix;
                GUI.color = savedColor;
                // No GUI.skin assignment is ever made; this guard only puts the font
                // state back if nested IMGUI code changed it, so there is no lasting
                // global skin mutation.
                if (savedSkin != null && !ReferenceEquals(savedSkin.font, savedFont))
                    savedSkin.font = savedFont;
            }
        }

        // Keyboard is handled here only - there is no Update() path, so a key can never
        // activate an action twice. Enter acts solely on the focused named button, and
        // the event is consumed either way so the hidden main-menu buttons stay inert.
        private void HandleKeys()
        {
            Event e = Event.current;
            if (e == null || e.type != EventType.KeyDown) return;

            // The bootstrap boundary may have consumed this frame's Escape elsewhere.
            if (e.keyCode == KeyCode.Escape && _boot != null && _boot.EscapeConsumedThisFrame)
            {
                e.Use();
                return;
            }

            if (e.keyCode == KeyCode.Escape)
            {
                UiClickSound.Play();
                Close();                                  // no resume, no clock change
                if (_boot != null) _boot.MarkEscapeConsumedThisFrame();
                e.Use();
                return;
            }
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                string focused = GUI.GetNameOfFocusedControl();
                // The focused control is a real button, so mirror its mouse click sound.
                if (focused == StartControl) { UiClickSound.Play(); Submit(); }
                else if (focused == BackControl) { UiClickSound.Play(); Close(); }
                e.Use();
            }
        }

        private void DrawPanel()
        {
            GUI.DrawTexture(new Rect(162, 44, 1596, 992), _frame);
            GUI.DrawTexture(new Rect(170, 52, 1580, 976), _parchment);
            GUI.DrawTexture(new Rect(170, 52, 1580, 78), _header);
            RomanTheme.Frame(new Rect(162, 44, 1596, 992), 2f);
            GUI.Label(new Rect(224, 56, 1472, 68), Loc.T("Custom Battle"), _title);
            RomanTheme.Fill(new Rect(170f, 129f, 1580f, 1.5f), RomanTheme.Gold);

            DrawArmyColumn(224, 0, _a, ref _factionA, ref _presetA);
            DrawArmyColumn(984, 1, _b, ref _factionB, ref _presetB);
            RomanTheme.Fill(new Rect(958, 150, 1.5f, 488), RomanTheme.GoldDim);
            RomanTheme.Fill(new Rect(224f, 648f, 1472f, 1.5f), RomanTheme.GoldDim);
            GUI.Label(new Rect(224, 663, 1472, 32), Loc.T("Battlefield and rules"), _section);

            int nextMap;
            if (_mode == (int)BattleMode.CitySiege)
            {
                var cityIndices = new List<int>(4);
                for (int i = 0; i < _maps.Count; i++)
                    if (_maps[i].HasObjective) cityIndices.Add(i);
                int curPos = cityIndices.IndexOf(_map);
                if (curPos < 0 && cityIndices.Count > 0) { _map = cityIndices[0]; curPos = 0; RefreshText(); }
                int nextPos = Setting(224, 704, 500, Loc.T("City"), Loc.T(_mapText), curPos, cityIndices.Count);
                nextMap = cityIndices.Count > 0 ? cityIndices[nextPos] : _map;
            }
            else if (_mode == (int)BattleMode.HoldGround)
            {
                // Hold Ground only allows open maps with the 4-entrance central fort — no cities.
                var fortIndices = new List<int>(_maps.Count);
                for (int i = 0; i < _maps.Count; i++)
                    if (!_maps[i].HasObjective) fortIndices.Add(i);
                int curPos = fortIndices.IndexOf(_map);
                if (curPos < 0 && fortIndices.Count > 0) { _map = fortIndices[0]; curPos = 0; RefreshText(); }
                int nextPos = Setting(224, 704, 500, Loc.T("Fort Map"), Loc.T(_mapText) + " (Fort)", curPos, fortIndices.Count);
                nextMap = fortIndices.Count > 0 ? fortIndices[nextPos] : _map;
            }
            else
            {
                nextMap = Setting(224, 704, 500, Loc.T("Map"), Loc.T(_mapText), _map, _maps.Count);
            }
            int nextWeather = Setting(744, 704, 340, Loc.T("Weather"), Loc.T(_weatherText), _weather, _weatherLabels.Length);
            if (nextMap != _map || nextWeather != _weather)
            {
                _map = nextMap;
                _weather = nextWeather;
                _error = "";
                RefreshText();
            }
            DrawMapPreview(new Rect(1114, 700, 582, 150));

            int prevMode = _mode;
            _mode = Setting(224, 793, 336, Loc.T("Battle mode"), Loc.T(Modes[_mode]), _mode, Modes.Length);
            if (_mode != prevMode && _mode == (int)BattleMode.CitySiege)
            {
                var currentMap = Map(_map);
                if (currentMap == null || !currentMap.HasObjective)
                {
                    _map = IndexOfMap("walledcity");
                    RefreshText();
                }
            }
            else if (_mode != prevMode && _mode == (int)BattleMode.HoldGround)
            {
                var currentMap = Map(_map);
                if (currentMap == null || currentMap.HasObjective)
                {
                    _map = IndexOfMap("grassland");
                    RefreshText();
                }
            }
            bool timed = _mode == (int)BattleMode.Timed;
            if (timed && _time == 0) _time = 2;
            int firstTime = timed ? 1 : 0;
            _time = firstTime + Setting(580, 793, 312, Loc.T("Battle time"), Loc.T(TimeLabels[_time]),
                _time - firstTime, TimeLimits.Length - firstTime);
            _difficulty = Setting(912, 793, 277, Loc.T("CPU difficulty"), Loc.T(Difficulties[_difficulty]),
                _difficulty, Difficulties.Length);
            string rules = _mode switch
            {
                (int)BattleMode.Timed => "At the deadline, the army with the greater share of combat-ready troops wins.",
                (int)BattleMode.HoldGround => "Capture and hold the 4-entrance central fort alone for 40 seconds, or defeat all enemy units.",
                (int)BattleMode.CitySiege => "Attackers breach gates (max 2 rams) and hold the plaza for 3 min, or wipe defenders. Defenders win by routing/destroying attackers.",
                _ => "Defeat or rout the opposing army. If a time limit expires first, the battle is a draw."
            };
            GUI.Label(new Rect(224, 869, 1460, 20), Loc.T(rules), _desc);

            RomanTheme.Fill(new Rect(224f, 891f, 1472f, 2f), RomanTheme.GoldDim);
            if (_error.Length > 0)
                GUI.Label(new Rect(224, 900, 1472, 38), Loc.T(_error), _errorStyle);
            GUI.Label(new Rect(224, 948, 350, 46), Loc.T("Esc to go back"), _hint);
            GUI.SetNextControlName(BackControl);
            if (GUI.Button(new Rect(1098, 942, 218, 58), Loc.T("Back"), _button))
            {
                UiClickSound.Play();
                Close();
            }
            GUI.SetNextControlName(StartControl);
            if (GUI.Button(new Rect(1336, 942, 360, 58), Loc.T("Deploy Armies"), _primaryButton))
            {
                UiClickSound.Play();
                Submit();
            }
        }

        private int Setting(float x, float y, float width, string caption, string value, int index, int count,
            Texture2D icon = null)
        {
            GUI.Label(new Rect(x, y, width, 24), caption, _caption);
            return DrawSelector(x, y + 25, width, value, index, count, 49f, icon);
        }

        // Battlefield preview thumbnail (top-right of the rules section) with the map
        // description captioned over its lower edge. Falls back to the plain caption
        // label when no preview texture ships for the selected map.
        private void DrawMapPreview(Rect rect)
        {
            string id = (_map >= 0 && _map < _mapIds.Length) ? _mapIds[_map] : null;
            Texture2D tex = GetMapPreview(id);
            if (tex != null)
            {
                GUI.DrawTexture(rect, tex, ScaleMode.ScaleAndCrop, false);
                RomanTheme.Frame(rect, 1.5f);
                // Caption strip over the image's lower edge so the description stays
                // readable without claiming layout space.
                var strip = new Rect(rect.x, rect.yMax - 34f, rect.width, 34f);
                Color saved = GUI.color;
                GUI.color = new Color(0.08f, 0.06f, 0.04f, 0.62f);
                GUI.DrawTexture(strip, Texture2D.whiteTexture);
                GUI.color = saved;
                var caption = new GUIStyle(_desc) { alignment = TextAnchor.MiddleLeft, fontSize = 15 };
                Color savedText = GUI.color;
                GUI.color = new Color(0.96f, 0.92f, 0.82f);
                GUI.Label(new Rect(rect.x + 10f, strip.y, rect.width - 20f, strip.height), Loc.T(_mapDescText), caption);
                GUI.color = savedText;
            }
            else
            {
                GUI.Label(new Rect(rect.x, rect.y + 23, rect.width, 53), Loc.T(_mapDescText), _desc);
            }
        }

        private Texture2D GetMapPreview(string mapId)
        {
            if (string.IsNullOrEmpty(mapId)) return null;
            if (_mapPreviews.TryGetValue(mapId, out Texture2D cached)) return cached;
            Texture2D loaded = Resources.Load<Texture2D>("MapPreviews/" + mapId);
            _mapPreviews[mapId] = loaded; // null is cached too: never re-load per frame
            return loaded;
        }

        private void DrawArmyColumn(float x, int team, ArmyEditor editor, ref int factionIndex, ref int presetIndex)
        {
            const float width = 712;
            string roleSuffix = _mode == (int)BattleMode.CitySiege
                ? (team == _siegeAttackerTeam ? " — ATTACKER" : " — DEFENDER")
                : "";
            GUI.Label(new Rect(x, 148, 380, 38), Loc.T(team == 0 ? "Army A" : "Army B") + roleSuffix, _section);
            if (_mode == (int)BattleMode.CitySiege)
            {
                string roleBtn = team == _siegeAttackerTeam
                    ? $"Attacker ({_siegeRams} Rams)"
                    : "Defender (Inside)";
                if (GUI.Button(new Rect(x + 250, 149, 188, 40), roleBtn, _small))
                {
                    UiClickSound.Play();
                    if (team == _siegeAttackerTeam)
                        _siegeRams = (_siegeRams + 1) % (BattleRules.MaxSiegeRams + 1);
                    else
                        _siegeAttackerTeam = team;
                }
            }
            int player = _playerTeam == team ? 0 : 1;
            int nextPlayer = DrawSelector(x + 446, 147, 266, Loc.T(player == 0 ? "Player" : "CPU"), player, 2, 44);
            if (nextPlayer != player)
                _playerTeam = nextPlayer == 0 ? team : -1;

            var faction = Faction(factionIndex);
            int nextFaction = Setting(x, 200, 240, Loc.T("Faction"), Loc.T(faction?.FactionName ?? "Unavailable"),
                factionIndex, _factions.Count, FactionFlagTextures.Get(faction?.FactionId));
            if (factionIndex != nextFaction)
            {
                factionIndex = nextFaction;
                presetIndex = 0;
                faction = Faction(factionIndex);
                LoadArmy(editor, factionIndex, presetIndex);
                _error = "";
            }
            var preset = Preset(factionIndex, presetIndex);
            int nextPreset = Setting(x + 260, 200, 452, Loc.T("Army preset"), Loc.T(preset?.PresetName ?? "Unavailable"),
                presetIndex, PresetCount(factionIndex));
            if (presetIndex != nextPreset)
            {
                presetIndex = nextPreset;
                LoadArmy(editor, factionIndex, presetIndex);
                _error = "";
            }

            GUI.Label(new Rect(x + 12, 290, 280, 26), Loc.T(editor.Edited ? "Custom roster" : "Preset roster"), _caption);
            GUI.Label(new Rect(x + 318, 290, 168, 26), Loc.T("Troops per unit"), _caption);
            GUI.Label(new Rect(x + 551, 290, 87, 26), Loc.T("Count"), _caption);
            GUI.DrawTexture(new Rect(x, 320, width, 252), _field);
            // Rome has ten roster entries while other factions have eight. Compress the rows
            // to the available height instead of letting the last two spill over the totals
            // and the Battlefield and rules section.
            int rowCount = Mathf.Max(1, editor.Counts.Length);
            float rowHeight = Mathf.Min(35f, 252f / rowCount);
            int textSize = _rosterText.fontSize, numberSize = _rosterNumber.fontSize;
            if (rowHeight < 31f)
            {
                _rosterText.fontSize = 18;
                _rosterNumber.fontSize = 18;
                _rosterText.font = Loc.FontFor(18);
                _rosterNumber.font = Loc.FontFor(18);
            }
            float buttonHeight = Mathf.Min(28f, rowHeight - 4f);
            for (int i = 0; i < editor.Counts.Length; i++)
            {
                float y = 320 + i * rowHeight;
                var unit = faction.Roster[i];
                if (i > 0) GUI.DrawTexture(new Rect(x + 12, y, width - 24, 1f), _line);
                GUI.Label(new Rect(x + 12, y, 306, rowHeight), Loc.T(unit.UnitName), _rosterText);
                GUI.Label(new Rect(x + 324, y, 99, rowHeight), unit.UnitSize.ToString(), _rosterNumber);

                bool enabled = GUI.enabled;
                float buttonY = y + (rowHeight - buttonHeight) * 0.5f;
                GUI.enabled = enabled && editor.Counts[i] > 0;
                bool remove = GUI.Button(new Rect(x + 498, buttonY, 40, buttonHeight), "−", _rosterButton);
                GUI.enabled = enabled && editor.Formations < BattleRules.MaxFormationsPerSide;
                bool add = GUI.Button(new Rect(x + 627, buttonY, 40, buttonHeight), "+", _rosterButton);
                GUI.enabled = enabled;
                GUI.Label(new Rect(x + 546, y, 72, rowHeight), editor.Counts[i].ToString(), _rosterNumber);
                if (remove || add)
                {
                    UiClickSound.Play();
                    editor.Counts[i] += add ? 1 : -1;
                    editor.Edited = true;
                    _error = "";
                    UpdateArmyTotals(editor);
                }
            }
            _rosterText.fontSize = textSize;
            _rosterNumber.fontSize = numberSize;
            _rosterText.font = Loc.FontFor(textSize);
            _rosterNumber.font = Loc.FontFor(numberSize);
            GUI.Label(new Rect(x + 12, 581, 506, 38),
                $"{editor.Formations} / {BattleRules.MaxFormationsPerSide} {Loc.T("formations")}    ·    {editor.Soldiers} {Loc.T("soldiers")}", _rosterText);
            if (editor.Edited && GUI.Button(new Rect(x + 510, 583, 202, 36), Loc.T("Reset to preset"), _rosterButton))
            {
                UiClickSound.Play();
                LoadArmy(editor, factionIndex, presetIndex);
                _error = "";
            }

            // ---- saved compositions ---------------------------------------------------
            if (faction == null) return;
            List<ArmyCompositionStore.SavedArmy> saved = ArmyCompositionStore.ForFaction(_saved, faction.FactionId);
            if (string.IsNullOrEmpty(editor.SaveName))
                editor.SaveName = faction.FactionName + " " + (saved.Count + 1);
            const float saveY = 621f;
            GUI.DrawTexture(new Rect(x, saveY - 3f, width, 1f), _line);
            editor.SaveName = GUI.TextField(new Rect(x, saveY, 292, 22), editor.SaveName, _textField);
            if (GUI.Button(new Rect(x + 298, saveY, 86, 22), Loc.T("Save"), _small))
            {
                UiClickSound.Play();
                ArmyCompositionStore.Upsert(_saved, ArmyCompositionStore.Capture(
                    editor.SaveName, faction.FactionId, faction.Roster, editor.Counts));
                ArmyCompositionStore.Save(_saved);
                editor.SavedIndex = 0;
                _error = "";
            }
            if (saved.Count > 0)
            {
                editor.SavedIndex = Wrap(editor.SavedIndex, saved.Count);
                if (GUI.Button(new Rect(x + 392, saveY, 40, 22), "<", _small))
                {
                    UiClickSound.Play();
                    editor.SavedIndex = Wrap(editor.SavedIndex - 1, saved.Count);
                }
                GUI.Label(new Rect(x + 436, saveY, 168, 22), saved[editor.SavedIndex].Name, _caption);
                if (GUI.Button(new Rect(x + 608, saveY, 40, 22), ">", _small))
                {
                    UiClickSound.Play();
                    editor.SavedIndex = Wrap(editor.SavedIndex + 1, saved.Count);
                }
                if (GUI.Button(new Rect(x + 652, saveY, 60, 22), Loc.T("Load"), _small))
                {
                    UiClickSound.Play();
                    editor.Counts = ArmyCompositionStore.ToCounts(saved[editor.SavedIndex], faction.Roster);
                    editor.Edited = true;
                    UpdateArmyTotals(editor);
                    _error = "";
                }
            }
        }

        private int DrawSelector(float x, float y, float w, string label, int index, int count,
            float h = 49f, Texture2D icon = null)
        {
            const float arrow = 46f;
            int result = index;
            GUI.DrawTexture(new Rect(x, y, w, h), _field);
            if (GUI.Button(new Rect(x, y, arrow, h), "<", _arrow)) { UiClickSound.Play(); result = Wrap(index - 1, count); }
            float textX = x + arrow + 6f;
            float textW = w - 2f * (arrow + 6f);
            if (icon != null)
            {
                float iconW = 30f, iconH = 20f;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(textX, y + (h - iconH) * 0.5f, iconW, iconH),
                    icon, ScaleMode.ScaleAndCrop, false);
                textX += iconW + 7f;
                textW -= iconW + 7f;
            }
            GUI.Label(new Rect(textX, y, textW, h), label, _value);
            if (GUI.Button(new Rect(x + w - arrow, y, arrow, h), ">", _arrow)) { UiClickSound.Play(); result = Wrap(index + 1, count); }
            return result;
        }
    }
}
