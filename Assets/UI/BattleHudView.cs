using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    // In-battle HUD: one slim top bar. The left info block is a high-contrast warm panel holding
    // the two faction names. During deployment
    // BEGIN BATTLE is anchored top-center (HudBeginBattleRect) with a one-line deployment hint
    // beneath it; the remaining contextual controls (Pause, Slower/Faster with the speed readout,
    // Restart, Main Menu, Quit, Settings) stay right-aligned with an FPS readout in the last slot.
    // Geometry is pure and resolution-driven (HudButtonRect) so every control stays inside the
    // bar and never overlaps its neighbour at 1024x768, 1280x720 or 1920x1080. Presentation-only
    // MonoBehaviour: reads sim/flow/clock; every action goes through BattleBootstrap commands.
    public class BattleHudView : MonoBehaviour
    {
        private BattleBootstrap _b;

        public const float BarH = 40f;
        private const float BtnY = 5f;
        private const float BtnH = 30f;
        private const float BtnGap = 4f;
        private const float RightPad = 8f;
        private const float FpsWidth = 66f;
        private const float LeftBlockWidth = 278f;
        private const float CompactBelow = 1140f;

        // Aged walnut / bronze / parchment: the same warm Rome palette as the main menu, with
        // no cold tints, glow effects or translucent dashboard panels in the battle chrome.
        private static readonly Color BarBg = new Color(0.055f, 0.045f, 0.032f, 0.74f);
        private static readonly Color GoldAccent = new Color(0.88f, 0.70f, 0.34f);
        private static readonly Color BronzeEdge = new Color(0.58f, 0.42f, 0.20f);
        private static readonly Color TextCream = new Color(0.99f, 0.95f, 0.86f);
        private static readonly Color Team0Red = new Color(0.86f, 0.30f, 0.22f); // oxblood
        private static readonly Color Team1Bronze = new Color(0.90f, 0.70f, 0.32f); // warm bronze
        private static readonly Color BtnBg = new Color(0.18f, 0.135f, 0.085f, 0.94f);
        private static readonly Color BtnHover = new Color(0.36f, 0.27f, 0.14f, 1f);
        // Dark walnut plaque behind the info block: cream type reads at a glance on it.
        private static readonly Color InfoPanelBg = new Color(0.125f, 0.082f, 0.042f, 0.96f);
        private static readonly Color HintChipBg = new Color(0.12f, 0.085f, 0.045f, 0.84f);
        // The top-center BEGIN BATTLE button gets its own gold "primary action" style.
        private static readonly Color BeginBg = new Color(0.85f, 0.66f, 0.30f, 0.98f);
        private static readonly Color BeginHover = new Color(1.00f, 0.82f, 0.45f, 1f);
        private static readonly Color BeginInk = new Color(0.16f, 0.11f, 0.05f, 1f);

        private GUIStyle _textStyle, _smallStyle, _btnStyle, _beginStyle, _hintStyle;
        private Texture2D _btnBgTex, _btnHoverTex, _beginBgTex, _beginHoverTex;
        private int _localeVersion = -1;

        // Cached strings (rebuilt only when the underlying values change).
        private string _lastFactionA = null, _lastFactionB = null;
        private string _sideNameA = "Player", _sideNameB = "Enemy";
        private string _speedText = "1x";
        private float _lastSpeedKey = -1f;
        private string _fpsText = "";
        private int _lastFps = -1;
        private int _lastSecond = -1;
        private int _lastWeatherKey = int.MinValue;
        private int _lastArmyKey = int.MinValue;
        private string _clockText = "0:00";
        private BattlefieldDefinition _lastMap;
        private string _mapText = "";
        private string _battleInfo = "";
        private BattleFlow _rulesFlow;
        private int _rulesTime, _controlA, _controlB, _gateBreaches;
        private string _rulesText;
        // Button labels/tooltips only change with the phase, pause state and compact mode, so the
        // GUIContents are rebuilt on that key instead of every OnGUI pass.
        private GUIContent[] _buttonContent;
        private int _buttonKey = int.MinValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => BattleBootstrap.Created += Attach;

        private static void Attach(BattleBootstrap boot)
        {
            var ui = new GameObject("Battle UI");
            ui.transform.SetParent(boot.transform, false);
            ui.AddComponent<BattleHudView>();
            var cards = ui.AddComponent<UnitCardsView>();
            var minimap = ui.AddComponent<MinimapView>();
            ui.AddComponent<ResultScreenView>();
            ui.AddComponent<SettingsView>(); // the HUD's Settings entry opens this instance
            ui.AddComponent<CustomBattleSetupView>();
            ui.AddComponent<MultiplayerLobbyView>();
            ui.AddComponent<MainMenuView>();
            var pause = ui.AddComponent<PauseMenuView>();
            var commands = ui.AddComponent<FormationCommandView>();

            boot.BlocksWorldInput = p =>
            {
                // A modal panel owns the entire screen, not just its box: the world stays
                // unclickable even where the panel is transparent.
                if (boot.MenuVisible || boot.UiModalOpen) return true;
                if (boot.Flow == null || boot.Flow.IsEnd()) return true;
                if (pause != null && pause.IsOpen) return true;
                if (commands != null && commands.BlocksPointer(p)) return true;
                if (minimap != null && minimap.BlocksPointer(p)) return true;
                if (cards != null && cards.BlocksPointer(p)) return true;
                Vector2 gui = new Vector2(p.x, Screen.height - p.y);
                if (new Rect(0f, 0f, Screen.width, BarH + 2f).Contains(gui)) return true; // top bar
                return false;
            };
        }

        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        // ---- layout geometry (pure; drawing and the tests share it) ---------------------

        public static bool HudCompact(int screenWidth) => screenWidth < CompactBelow;

        public static Rect HudLeftBlockRect(int screenWidth)
            => new Rect(0f, 0f, Mathf.Min(LeftBlockWidth, screenWidth * 0.44f), BarH);

        // BEGIN BATTLE's own anchor during deployment: horizontally centered in the top bar
        // (the high, middle of the screen), clamped so it always clears the left info block.
        // It is deploy button index 0, so HudButtonRect(0, w, true, false) returns this rect.
        public static Rect HudBeginBattleRect(int screenWidth)
        {
            bool compact = HudCompact(screenWidth);
            float w = HudButtonWidth(0, true, false, compact);
            float x = Mathf.Max(screenWidth * 0.5f - w * 0.5f,
                HudLeftBlockRect(screenWidth).xMax + 6f);
            return new Rect(x, BtnY, w, BtnH);
        }

        // One-line deployment instruction, centered just under the top bar next to BEGIN BATTLE.
        public static Rect HudDeployHintRect(int screenWidth)
        {
            float w = Mathf.Min(620f, screenWidth * 0.6f);
            return new Rect(screenWidth * 0.5f - w * 0.5f, BarH + 5f, w, 18f);
        }

        public static int HudButtonCount(bool deploy, bool battle)
        {
            if (deploy) return 5;  // Begin, Restart, Main Menu, Quit, Settings
            if (battle) return 7;  // Pause, Slower, Faster, Restart, Main Menu, Quit, Settings
            return 4;              // Restart, Main Menu, Quit, Settings
        }

        public static Rect HudButtonRect(int index, int screenWidth, bool deploy, bool battle)
        {
            if (deploy && index == 0) return HudBeginBattleRect(screenWidth);
            bool compact = HudCompact(screenWidth);
            float x = HudButtonsStartX(screenWidth, deploy, battle);
            int count = HudButtonCount(deploy, battle);
            for (int i = deploy ? 1 : 0; i < index && i < count; i++)
            {
                x += HudButtonWidth(i, deploy, battle, compact) + BtnGap;
                if (battle && i == 2) x += HudSpeedWidth(compact) + BtnGap; // speed readout slot
            }
            return new Rect(x, BtnY, HudButtonWidth(index, deploy, battle, compact), BtnH);
        }

        public static Rect HudSpeedRect(int screenWidth, bool deploy, bool battle)
        {
            if (!battle) return new Rect(0f, 0f, 0f, 0f);
            bool compact = HudCompact(screenWidth);
            float x = HudButtonsStartX(screenWidth, deploy, battle);
            for (int i = 0; i < 3; i++) x += HudButtonWidth(i, deploy, battle, compact) + BtnGap;
            return new Rect(x, BtnY, HudSpeedWidth(compact), BtnH);
        }

        public static Rect HudFpsRect(int screenWidth)
            => new Rect(screenWidth - RightPad - FpsWidth + 4f, 11f, FpsWidth - 4f, 18f);

        private static float HudSpeedWidth(bool compact) => compact ? 42f : 46f;

        private static float HudButtonWidth(int index, bool deploy, bool battle, bool compact)
        {
            if (deploy)
            {
                switch (index)
                {
                    case 0: return compact ? 104f : 118f; // Begin battle
                    case 1: return compact ? 66f : 80f;   // Restart
                    case 2: return compact ? 74f : 92f;   // Main menu
                    case 3: return compact ? 50f : 60f;   // Quit
                    default: return compact ? 70f : 84f;  // Settings
                }
            }
            if (battle)
            {
                switch (index)
                {
                    case 0: return compact ? 68f : 84f;   // Pause / Resume
                    case 1: return compact ? 34f : 66f;   // Slower
                    case 2: return compact ? 34f : 66f;   // Faster
                    case 3: return compact ? 66f : 80f;   // Restart
                    case 4: return compact ? 74f : 92f;   // Main menu
                    case 5: return compact ? 50f : 60f;   // Quit
                    default: return compact ? 70f : 84f;  // Settings
                }
            }
            switch (index)
            {
                case 0: return compact ? 66f : 80f;
                case 1: return compact ? 74f : 92f;
                case 2: return compact ? 50f : 60f;
                default: return compact ? 70f : 84f;
            }
        }

        private static float HudButtonsStartX(int screenWidth, bool deploy, bool battle)
        {
            bool compact = HudCompact(screenWidth);
            int count = HudButtonCount(deploy, battle);
            int first = deploy ? 1 : 0; // BEGIN BATTLE is top-center, not part of the right cluster
            float total = 0f;
            for (int i = first; i < count; i++) total += HudButtonWidth(i, deploy, battle, compact);
            total += BtnGap * (count - first - 1);
            if (battle) total += HudSpeedWidth(compact) + BtnGap;

            // The FPS slot is always reserved so toggling the counter never reflows the buttons.
            float right = screenWidth - RightPad - FpsWidth;
            float start = right - total;
            float minStart = HudLeftBlockRect(screenWidth).xMax + 6f;
            return Mathf.Max(minStart, start);
        }

        // ---- draw ------------------------------------------------------------------------

        private void OnGUI()
        {
            if (_b == null || _b.Sim == null || _b.Flow == null || _b.Clock == null) return;
            if (_b.MenuVisible || _b.Flow.IsEnd()) return;

            EnsureStyles();
            Loc.ApplyFonts(_textStyle, _smallStyle, _btnStyle, _beginStyle, _hintStyle);
            if (_localeVersion != Loc.StyleVersion)
            {
                _localeVersion = Loc.StyleVersion;
                _sideNameA = _sideNameB = null;
                _lastFactionA = _lastFactionB = null;
                _battleInfo = "";
                _rulesText = "";
                _buttonContent = null;
                _lastSecond = -1;
                _lastSpeedKey = -1f;
                _rulesFlow = null;
            }

            Color prevColor = GUI.color;
            int prevDepth = GUI.depth;
            bool prevEnabled = GUI.enabled;
            try
            {
                DrawBar();
            }
            finally
            {
                GUI.color = prevColor;
                GUI.depth = prevDepth;
                GUI.enabled = prevEnabled;
            }
        }

        private void DrawBar()
        {
            // Translucent full-width strip with a gold hairline underneath.
            GUI.color = BarBg;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, BarH), Texture2D.whiteTexture);
            GUI.color = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.55f);
            GUI.DrawTexture(new Rect(0f, BarH - 1f, Screen.width, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            bool deploy = _b.Flow.IsDeploy();
            bool battle = _b.Flow.IsBattle();
            bool paused = _b.Clock.IsPaused();
            bool compact = HudCompact(Screen.width);

            // Top-left info plaque: dark walnut with a bronze frame and an oxblood spine. The names
            // are vertically centered inside the bar.
            Rect leftBlock = HudLeftBlockRect(Screen.width);
            GUI.color = InfoPanelBg;
            GUI.DrawTexture(leftBlock, Texture2D.whiteTexture);
            GUI.color = BronzeEdge;
            GUI.DrawTexture(new Rect(0f, 0f, leftBlock.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0f, BarH - 1f, leftBlock.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(leftBlock.xMax - 2f, 0f, 2f, BarH), Texture2D.whiteTexture);
            GUI.color = Team0Red;
            GUI.DrawTexture(new Rect(0f, 0f, 3f, BarH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (_b.FactionA != _lastFactionA)
            {
                _lastFactionA = _b.FactionA;
                _sideNameA = FactionTitle(_b.FactionA, "Player");
            }
            if (_b.FactionB != _lastFactionB)
            {
                _lastFactionB = _b.FactionB;
                _sideNameB = FactionTitle(_b.FactionB, "Enemy");
            }

            float sideWidth = leftBlock.width * 0.5f;
            const float inset = 12f;
            GUI.color = Team0Red;
            GUI.DrawTexture(new Rect(inset, (BarH - 8f) * 0.5f, 8f, 8f), Texture2D.whiteTexture);
            GUI.color = Team1Bronze;
            GUI.DrawTexture(new Rect(sideWidth + inset, (BarH - 8f) * 0.5f, 8f, 8f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            float flagW = 24f, flagH = 15f;
            DrawFlag(_b.FactionA, new Rect(inset + 15f, (BarH - flagH) * 0.5f, flagW, flagH));
            DrawFlag(_b.FactionB, new Rect(sideWidth + inset + 15f, (BarH - flagH) * 0.5f, flagW, flagH));
            GUI.Label(new Rect(inset + 15f + flagW + 6f, 0f, sideWidth - 31f - flagW - 6f, BarH),
                Loc.T(_sideNameA), _textStyle);
            GUI.Label(new Rect(sideWidth + inset + 15f + flagW + 6f, 0f, sideWidth - 31f - flagW - 6f, BarH),
                Loc.T(_sideNameB), _textStyle);

            // A modal panel owns the pointer and the keyboard: only the buttons go inert; the
            // readouts keep their full contrast instead of being drawn greyed out.
            bool wasEnabled = GUI.enabled;
            if (_b.UiModalOpen) GUI.enabled = false;

            EnsureButtonContent(deploy, battle, paused, compact);
            int count = _buttonContent.Length;
            for (int i = 0; i < count; i++)
            {
                // The top-center BEGIN BATTLE button is the one gold primary action.
                GUIStyle style = deploy && i == 0 ? _beginStyle : _btnStyle;
                if (GUI.Button(HudButtonRect(i, Screen.width, deploy, battle), _buttonContent[i], style))
                    Activate(i, deploy, battle);
            }
            GUI.enabled = wasEnabled;

            if (battle)
            {
                float gapStart = leftBlock.xMax + 8f;
                float gapWidth = HudButtonsStartX(Screen.width, deploy, battle) - gapStart - 8f;
                if (gapWidth >= 220f)
                {
                    if (_lastMap != _b.MapDef)
                    {
                        _lastMap = _b.MapDef;
                        _mapText = _lastMap != null ? Loc.T(_lastMap.BattlefieldName) : "";
                        _lastSecond = -1;
                    }
                    int second = Mathf.FloorToInt(_b.Flow.ElapsedSeconds);
                    WeatherSystem weather = _b.Sim != null ? _b.Sim.Services.Weather : null;
                    int weatherKey = weather != null
                        ? Mathf.FloorToInt(weather.TimeOfDay) * 10000
                          + Mathf.RoundToInt(weather.WindStrength()) * 100
                          + Mathf.RoundToInt(weather.Mud * 10f)
                        : int.MinValue;
                    // Army morale displayed as a 5% bucket so the pool is legible without
                    // rebuilding the line every frame.
                    int armyKey = _b.Sim != null && _b.Sim.Morale != null
                        ? Mathf.RoundToInt(_b.Sim.Morale.ArmyMorale(_b.PlayerTeam) * 20f) : -1;
                    if (second != _lastSecond || weatherKey != _lastWeatherKey || armyKey != _lastArmyKey)
                    {
                        _lastSecond = second;
                        _lastWeatherKey = weatherKey;
                        _lastArmyKey = armyKey;
                        _clockText = $"{second / 60}:{second % 60:00}";
                        _battleInfo = _mapText + "   ·   " + _clockText
                            + (weather != null ? "   ·   " + WeatherTag(weather) : "")
                            + (armyKey >= 0 ? "   ·   " + Loc.T("Army") + " " + (armyKey * 5).ToString() + "%" : "");
                    }
                    var info = new Rect(gapStart, 0f, Mathf.Max(0f, gapWidth - RallyReserve), BarH);
                    GUI.Label(info, _battleInfo, _hintStyle);
                }
                DrawRallyButton(gapStart, gapWidth);
                DrawBattleRules();
                float speedKey = _b.Clock.GameSpeed;
                if (!Mathf.Approximately(speedKey, _lastSpeedKey))
                {
                    _lastSpeedKey = speedKey;
                    _speedText = Loc.T(GameSettings.SpeedLabel(speedKey));
                }
                GUI.Label(HudSpeedRect(Screen.width, deploy, battle), _speedText, _smallStyle);
            }

            // FPS in its own right-hand slot (respects the persisted setting).
            if (GameSettings.ShowFps)
            {
                int fps = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime));
                if (fps != _lastFps)
                {
                    _lastFps = fps;
                    _fpsText = "FPS " + fps.ToString();
                }
                GUI.Label(HudFpsRect(Screen.width), _fpsText, _smallStyle);
            }
        }

        // One rally per battle: the general's morale boost, next to the battle clock. Hidden
        // once spent or when the general has fallen, so the button never lies about its state.
        private const float RallyWidth = 104f;
        private const float RallyReserve = RallyWidth + 8f;
        private void DrawRallyButton(float gapStart, float gapWidth)
        {
            if (_b.Sim == null || _b.Sim.Morale == null || gapWidth < 220f) return;
            int team = _b.PlayerTeam;
            var morale = _b.Sim.Morale;
            if (morale.GeneralAbilityUsed(team) || morale.GeneralFormation(team) < 0) return;
            var r = new Rect(gapStart + gapWidth - RallyWidth, BtnY, RallyWidth, BtnH);
            if (GUI.Button(r, Loc.T("Rally"), _btnStyle)) morale.TryUseGeneralAbility(team);
        }

        // Compact legibility for the environmental mechanics: hour, wind strength and ground
        // state, so a player can see why missiles drift or legs are heavy.
        private static string WeatherTag(WeatherSystem weather)
        {
            int hour = Mathf.FloorToInt(weather.TimeOfDay);
            string ground = weather.Mud < 0.15f ? Loc.T("dry") : weather.Mud < 0.45f ? Loc.T("soft") : Loc.T("mud");
            return hour.ToString("00") + "h   ·   " + Loc.T("wind") + " "
                + Mathf.RoundToInt(weather.WindStrength()) + "   ·   " + ground;
        }

        private static void DrawFlag(string factionId, Rect r)
        {
            Texture2D tex = FactionFlagTextures.Get(factionId);
            if (tex == null) return;
            GUI.color = Color.white;
            GUI.DrawTexture(r, tex, ScaleMode.ScaleAndCrop, false);
        }

        private void DrawBattleRules()
        {
            var flow = _b.Flow;
            bool hold = flow.Rules.Mode == BattleMode.HoldGround;
            bool siege = flow.Rules.Mode == BattleMode.CitySiege;
            bool objective = hold || siege;
            if (!objective && flow.Rules.TimeLimitSeconds <= 0) return;
            int time = Mathf.Max(0, Mathf.CeilToInt(flow.Rules.TimeLimitSeconds - flow.ElapsedSeconds));
            int a = Mathf.FloorToInt(flow.ControlSeconds(0));
            int b = Mathf.FloorToInt(flow.ControlSeconds(1));
            int gates = siege && _b.Sim != null && _b.Sim.Siege != null ? _b.Sim.Siege.BreachedCount : 0;
            if (_rulesFlow != flow || time != _rulesTime || a != _controlA || b != _controlB || gates != _gateBreaches)
            {
                _rulesFlow = flow;
                _rulesTime = time;
                _controlA = a;
                _controlB = b;
                _gateBreaches = gates;
                string timer = Loc.T("Time left  ") + $"{time / 60}:{time % 60:00}";
                string control = siege
                    ? Loc.F("City Siege   ·   Gates {0} breached   ·   A {1}s / B {2}s   ·   Target {3}s",
                        gates, a, b, BattleFlow.CaptureSeconds)
                    : Loc.F("Hold Ground   ·   A {0}s / B {1}s   ·   Target {2}s",
                        a, b, BattleFlow.ObjectiveSeconds);
                _rulesText = objective ? control : timer;
                if (objective && flow.Rules.TimeLimitSeconds > 0) _rulesText += "   ·   " + timer;
            }
            float width = Mathf.Min(Screen.width - 16f, siege ? 700f : objective ? 540f : 205f);
            var chip = new Rect((Screen.width - width) * 0.5f, BarH + 7f, width, 29f);
            GUI.color = HintChipBg;
            GUI.DrawTexture(chip, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(chip, _rulesText, _hintStyle);
        }

        private void EnsureButtonContent(bool deploy, bool battle, bool paused, bool compact)
        {
            int key = (deploy ? 1 : 0) | (battle ? 2 : 0) | (paused ? 4 : 0) | (compact ? 8 : 0);
            int count = HudButtonCount(deploy, battle);
            if (key == _buttonKey && _buttonContent != null && _buttonContent.Length == count) return;

            _buttonKey = key;
            if (_buttonContent == null || _buttonContent.Length != count)
                _buttonContent = new GUIContent[count];
            for (int i = 0; i < count; i++)
                _buttonContent[i] = new GUIContent(Loc.T(ButtonLabel(i, deploy, battle, paused, compact)),
                    Loc.T(ButtonTip(i, deploy, battle, paused)));
        }

        private static string ButtonLabel(int index, bool deploy, bool battle, bool paused, bool compact)
        {
            if (deploy)
            {
                switch (index)
                {
                    case 0: return "BEGIN BATTLE";
                    case 1: return "Restart";
                    case 2: return compact ? "Menu" : "Main Menu";
                    case 3: return "Quit";
                    default: return "Settings";
                }
            }
            if (battle)
            {
                switch (index)
                {
                    case 0: return paused ? "Resume" : "Pause";
                    case 1: return compact ? "-" : "Slower";
                    case 2: return compact ? "+" : "Faster";
                    case 3: return "Restart";
                    case 4: return compact ? "Menu" : "Main Menu";
                    case 5: return "Quit";
                    default: return "Settings";
                }
            }
            switch (index)
            {
                case 0: return "Restart";
                case 1: return compact ? "Menu" : "Main Menu";
                case 2: return "Quit";
                default: return "Settings";
            }
        }

        private static string ButtonTip(int index, bool deploy, bool battle, bool paused)
        {
            if (deploy && index == 0) return "Start the fight (deployment ends)";
            if (battle && index == 0) return paused ? "Resume the battle" : "Pause the battle";
            if (battle && index == 1) return "Slower game speed";
            if (battle && index == 2) return "Faster game speed";
            int restartIndex = deploy ? 1 : battle ? 3 : 0;
            int menuIndex = restartIndex + 1;
            int quitIndex = restartIndex + 2;
            if (index == restartIndex) return "Restart this battle from deployment";
            if (index == menuIndex) return "Return to the main menu (battle is kept)";
            if (index == quitIndex) return "Quit the game";
            return "Settings";
        }

        private void Activate(int index, bool deploy, bool battle)
        {
            if (deploy)
            {
                switch (index)
                {
                    case 0:
                        _b.BeginBattle();
                        // BEGIN BATTLE always starts the fight RUNNING: if the persisted
                        // start-paused preference left the clock frozen after the transition,
                        // resume it through the bootstrap boundary (Space/pause still work).
                        if (_b.Flow != null && _b.Flow.IsBattle() && _b.Clock != null
                            && _b.Clock.IsPaused())
                            _b.TogglePause();
                        return;
                    case 1: _b.Restart(); return;
                    case 2: _b.ReturnToMenu(); return;
                    case 3: Application.Quit(); return;
                    default: OpenSettings(); return;
                }
            }
            if (battle)
            {
                switch (index)
                {
                    case 0: _b.TogglePause(); return;
                    case 1: _b.SpeedDown(); return;
                    case 2: _b.SpeedUp(); return;
                    case 3: _b.Restart(); return;
                    case 4: _b.ReturnToMenu(); return;
                    case 5: Application.Quit(); return;
                    default: OpenSettings(); return;
                }
            }
            switch (index)
            {
                case 0: _b.Restart(); return;
                case 1: _b.ReturnToMenu(); return;
                case 2: Application.Quit(); return;
                default: OpenSettings(); return;
            }
        }

        private void OpenSettings()
        {
            var sv = GetComponent<SettingsView>();
            if (sv == null) sv = gameObject.AddComponent<SettingsView>();
            sv.Open();
        }

        private static string FactionTitle(string factionId, string fallback)
        {
            if (string.IsNullOrEmpty(factionId)) return fallback;
            var faction = ArmyPresets.GetFaction(factionId);
            return faction != null && !string.IsNullOrEmpty(faction.FactionName) ? faction.FactionName : fallback;
        }

        private void EnsureStyles()
        {
            if (_textStyle != null) return;

            _btnBgTex = SolidTexture(BtnBg);
            _btnHoverTex = SolidTexture(BtnHover);
            _beginBgTex = SolidTexture(BeginBg);
            _beginHoverTex = SolidTexture(BeginHover);

            // Info-block readouts are deliberately one step larger than the bar buttons so the
            // dark walnut plaque reads at a glance; every field keeps its place inside the block.
            _textStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip
            };
            _textStyle.normal.textColor = TextCream;

            _smallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip
            };
            _smallStyle.normal.textColor = GoldAccent;

            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip,
                padding = new RectOffset(4, 4, 2, 2),
                margin = new RectOffset(0, 0, 0, 0)
            };
            _btnStyle.normal.background = _btnBgTex;
            _btnStyle.normal.textColor = TextCream;
            _btnStyle.hover.background = _btnHoverTex;
            _btnStyle.hover.textColor = GoldAccent;
            _btnStyle.active.background = _btnHoverTex;
            _btnStyle.active.textColor = GoldAccent;
            _btnStyle.focused.background = _btnBgTex;
            _btnStyle.focused.textColor = TextCream;
            _btnStyle.onNormal.background = _btnBgTex;
            _btnStyle.onNormal.textColor = TextCream;
            _btnStyle.border = new RectOffset(2, 2, 2, 2);

            // Gold primary-action style for the top-center BEGIN BATTLE button.
            _beginStyle = new GUIStyle(_btnStyle)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
            _beginStyle.normal.background = _beginBgTex;
            _beginStyle.normal.textColor = BeginInk;
            _beginStyle.hover.background = _beginHoverTex;
            _beginStyle.hover.textColor = BeginInk;
            _beginStyle.active.background = _beginHoverTex;
            _beginStyle.active.textColor = BeginInk;
            _beginStyle.focused.background = _beginBgTex;
            _beginStyle.focused.textColor = BeginInk;
            _beginStyle.onNormal.background = _beginBgTex;
            _beginStyle.onNormal.textColor = BeginInk;

            // Centered deployment instruction line under the top bar.
            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip
            };
            _hintStyle.normal.textColor = TextCream;
        }

        private void OnDestroy()
        {
            if (_btnBgTex != null) Destroy(_btnBgTex);
            if (_btnHoverTex != null) Destroy(_btnHoverTex);
            if (_beginBgTex != null) Destroy(_beginBgTex);
            if (_beginHoverTex != null) Destroy(_beginHoverTex);
        }

        private static Texture2D SolidTexture(Color color)
        {
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color32[16];
            var c32 = (Color32)color;
            for (int i = 0; i < px.Length; i++) px[i] = c32;
            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return tex;
        }
    }
}
