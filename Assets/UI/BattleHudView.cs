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

        private GUIStyle _textStyle, _smallStyle, _btnStyle, _beginStyle, _hintStyle, _tipStyle;
        private Texture2D _btnBgTex, _btnHoverTex, _beginBgTex, _beginHoverTex;
        private int _localeVersion = -1;
        private string _hoverTooltip = "";
        private readonly GUIContent _tipContent = new GUIContent();
        private GUIContent _rallyContent;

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
            ui.AddComponent<BattleEventNotifier>();

            boot.BlocksWorldInput = p =>
            {
                if (boot.MenuVisible || boot.UiModalOpen) return true;
                if (boot.Flow == null || boot.Flow.IsEnd()) return true;
                if (pause != null && pause.IsOpen) return true;
                if (boot.HudHidden) return false;
                if (commands != null && commands.BlocksPointer(p)) return true;
                if (minimap != null && minimap.BlocksPointer(p)) return true;
                if (cards != null && cards.BlocksPointer(p)) return true;
                Vector2 gui = new Vector2(p.x, Screen.height - p.y);
                if (new Rect(0f, 0f, Screen.width, BarH + 2f).Contains(gui)) return true; // top bar
                return false;
            };
        }

        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        // Keep RtsCamera aware whenever the pointer rests over ANY battle HUD panel (top bar,
        // cards, detail panel, command dock, minimap) so scrolling/hovering HUD chrome never
        // zooms or edge-scrolls the battlefield.
        private void Update()
        {
            if (_b == null || _b.Camera == null) return;
            bool over = false;
            if (!_b.MenuVisible && !_b.UiModalOpen && !_b.HudHidden && _b.Flow != null && !_b.Flow.IsEnd()
                && _b.BlocksWorldInput != null)
            {
                Vector3 m = Input.mousePosition;
                over = _b.BlocksWorldInput(new Vector2(m.x, m.y));
            }
            _b.Camera.HudPointerActive = over;
        }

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
            if (_b.HudHidden) return;

            EnsureStyles();
            Loc.ApplyFonts(_textStyle, _smallStyle, _btnStyle, _beginStyle, _hintStyle, _tipStyle);
            if (_localeVersion != Loc.StyleVersion)
            {
                _localeVersion = Loc.StyleVersion;
                _sideNameA = _sideNameB = null;
                _lastFactionA = _lastFactionB = null;
                _battleInfo = "";
                _rulesText = "";
                _buttonContent = null;
                _rallyContent = null;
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
                DrawTooltipIfAny();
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
            // Rome II obsidian-stone & bronze header bar with engraved gold bottom rail.
            RomanTheme.Fill(new Rect(0f, 0f, Screen.width, BarH), new Color(0.085f, 0.075f, 0.064f, 0.90f));
            RomanTheme.Fill(new Rect(0f, BarH - 2f, Screen.width, 1.5f), new Color(RomanTheme.Gold.r, RomanTheme.Gold.g, RomanTheme.Gold.b, 0.72f));
            RomanTheme.Fill(new Rect(0f, 0f, Screen.width, 1f), new Color(RomanTheme.GoldDim.r, RomanTheme.GoldDim.g, RomanTheme.GoldDim.b, 0.45f));
            GUI.color = Color.white;

            bool deploy = _b.Flow.IsDeploy();
            bool battle = _b.Flow.IsBattle();
            bool paused = _b.Clock.IsPaused();
            bool compact = HudCompact(Screen.width);

            // Top-left Rome II faction plaque with bronze plate trim and crimson spine.
            Rect leftBlock = HudLeftBlockRect(Screen.width);
            RomanTheme.Plate(leftBlock, new Color(0.135f, 0.105f, 0.075f, 0.98f));
            RomanTheme.Fill(new Rect(leftBlock.xMax - 2f, 0f, 2f, BarH), RomanTheme.GoldDim);
            RomanTheme.Fill(new Rect(0f, 0f, 3f, BarH), Team0Red);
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

            bool wasEnabled = GUI.enabled;
            if (_b.UiModalOpen) GUI.enabled = false;

            EnsureButtonContent(deploy, battle, paused, compact);
            int count = _buttonContent.Length;
            for (int i = 0; i < count; i++)
            {
                GUIStyle style = deploy && i == 0 ? _beginStyle : _btnStyle;
                if (GUI.Button(HudButtonRect(i, Screen.width, deploy, battle), _buttonContent[i], style))
                    Activate(i, deploy, battle);
            }
            GUI.enabled = wasEnabled;

            if (battle)
            {
                float gapStart = leftBlock.xMax + 8f;
                float gapWidth = HudButtonsStartX(Screen.width, deploy, battle) - gapStart - 8f;
                if (gapWidth >= 140f)
                {
                    DrawRome2BalanceAndClock(gapStart, gapWidth);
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

            if (Event.current != null && Event.current.type == EventType.Repaint)
                _hoverTooltip = Cursor.lockState == CursorLockMode.Locked ? "" : (GUI.tooltip ?? "");
        }

        // Rome II Top-Center Balance-of-Power bar + battle clock + weather/army morale readout.
        // Adapts cleanly even at 1024x768 so critical battle telemetry never vanishes.
        private void DrawRome2BalanceAndClock(float gapStart, float gapWidth)
        {
            bool hasRally = _b.Sim != null && _b.Sim.Morale != null
                && !_b.Sim.Morale.GeneralAbilityUsed(_b.PlayerTeam)
                && _b.Sim.Morale.GeneralFormation(_b.PlayerTeam) >= 0;
            float rallyW = hasRally ? (gapWidth >= 260f ? RallyReserve : 74f) : 0f;
            float avail = Mathf.Max(0f, gapWidth - rallyW);
            if (avail < 90f) return;

            // Compute Balance of Power (weighted alive strength & morale).
            float pPower = 0f, ePower = 0f;
            var forms = _b.Sim.FormationSystem.Formations;
            for (int i = 0; i < forms.Count; i++)
            {
                int alive = _b.Sim.AliveCount(i);
                if (alive <= 0) continue;
                float morale = _b.Sim.Morale != null && i < _b.Sim.Morale.formationMorale.Length
                    ? Mathf.Lerp(0.45f, 1.15f, Mathf.Clamp01(_b.Sim.Morale.formationMorale[i]))
                    : 1f;
                float w = alive * morale;
                if (_b.IsPlayerTeam(forms[i].Team)) pPower += w;
                else ePower += w;
            }
            float frac = (pPower + ePower) > 0.01f ? Mathf.Clamp01(pPower / (pPower + ePower)) : 0.5f;

            // Top thin Rome II Balance-of-Power bar inside the center gap.
            float bopW = Mathf.Min(avail - 8f, 310f);
            float bopX = gapStart + (avail - bopW) * 0.5f;
            var bopRect = new Rect(bopX, 5f, bopW, 10f);
            RomanTheme.Fill(bopRect, new Color(0.14f, 0.11f, 0.08f, 0.96f));
            RomanTheme.Fill(new Rect(bopRect.x + 1f, bopRect.y + 1f, (bopRect.width - 2f) * frac, bopRect.height - 2f),
                new Color(0.76f, 0.58f, 0.22f, 0.96f)); // player Roman gold
            RomanTheme.Fill(new Rect(bopRect.x + 1f + (bopRect.width - 2f) * frac, bopRect.y + 1f,
                (bopRect.width - 2f) * (1f - frac), bopRect.height - 2f),
                new Color(0.68f, 0.20f, 0.16f, 0.96f)); // enemy crimson
            RomanTheme.Frame(bopRect, 1f);
            // Center 50% balance tick & live divider needle
            RomanTheme.Fill(new Rect(bopRect.center.x - 0.5f, bopRect.y - 1f, 1f, bopRect.height + 2f), RomanTheme.Cream);
            float needleX = bopRect.x + 1f + (bopRect.width - 2f) * frac;
            RomanTheme.Fill(new Rect(needleX - 1f, bopRect.y - 1f, 2f, bopRect.height + 2f), RomanTheme.Gold);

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
            int armyKey = _b.Sim != null && _b.Sim.Morale != null
                ? Mathf.RoundToInt(_b.Sim.Morale.ArmyMorale(_b.PlayerTeam) * 20f) : -1;
            if (second != _lastSecond || weatherKey != _lastWeatherKey || armyKey != _lastArmyKey)
            {
                _lastSecond = second;
                _lastWeatherKey = weatherKey;
                _lastArmyKey = armyKey;
                _clockText = $"{second / 60}:{second % 60:00}";
                _battleInfo = avail >= 320f
                    ? _mapText + " · " + _clockText
                      + (weather != null ? " · " + WeatherTag(weather) : "")
                      + (armyKey >= 0 ? " · " + Loc.T("Army") + " " + (armyKey * 5) + "%" : "")
                    : _clockText + (armyKey >= 0 ? " · " + Loc.T("Army") + " " + (armyKey * 5) + "%" : "");
            }
            GUI.Label(new Rect(gapStart, 17f, avail, 20f), _battleInfo, _hintStyle);
        }

        private void DrawTooltipIfAny()
        {
            if (Cursor.lockState == CursorLockMode.Locked || string.IsNullOrEmpty(_hoverTooltip) || _b.UiModalOpen) return;
            Vector2 mp = Event.current != null ? Event.current.mousePosition : Vector2.zero;
            _tipContent.text = _hoverTooltip;
            Vector2 sz = _tipStyle.CalcSize(_tipContent);
            float w = Mathf.Min(340f, sz.x + 18f);
            float h = Mathf.Max(26f, _tipStyle.CalcHeight(_tipContent, w - 14f) + 10f);
            float x = Mathf.Clamp(mp.x + 14f, 8f, Screen.width - w - 8f);
            float y = mp.y + 20f;
            if (y + h > Screen.height - 8f) y = mp.y - h - 10f;
            var r = new Rect(x, y, w, h);
            RomanTheme.Panel(r, new Color(0.09f, 0.08f, 0.07f, 0.96f));
            GUI.Label(new Rect(r.x + 8f, r.y + 4f, r.width - 16f, r.height - 8f), _tipContent, _tipStyle);
        }

        // One rally per battle: always stays reachable (even at 1024x768) until spent or general falls.
        private const float RallyWidth = 94f;
        private const float RallyReserve = RallyWidth + 8f;
        private void DrawRallyButton(float gapStart, float gapWidth)
        {
            if (_b.Sim == null || _b.Sim.Morale == null || gapWidth < 140f) return;
            int team = _b.PlayerTeam;
            var morale = _b.Sim.Morale;
            if (morale.GeneralAbilityUsed(team) || morale.GeneralFormation(team) < 0) return;
            if (_rallyContent == null)
                _rallyContent = new GUIContent(Loc.T("Rally"), Loc.T("General's Rally: boost nearby friendly morale"));
            float w = gapWidth >= 260f ? RallyWidth : 68f;
            var r = new Rect(gapStart + gapWidth - w, BtnY, w, BtnH);
            if (GUI.Button(r, _rallyContent, _beginStyle))
                morale.TryUseGeneralAbility(team);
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
            var chip = new Rect((Screen.width - width) * 0.5f, BarH + 6f, width, 30f);
            RomanTheme.Fill(chip, new Color(0.095f, 0.082f, 0.068f, 0.88f));
            RomanTheme.Frame(chip, 1f);
            // Rome II live capture progress fill bar along the bottom edge of the objective chip.
            if (objective)
            {
                float targetSec = siege ? BattleFlow.CaptureSeconds : BattleFlow.ObjectiveSeconds;
                float progA = Mathf.Clamp01(flow.ControlSeconds(0) / Mathf.Max(1f, targetSec));
                float progB = Mathf.Clamp01(flow.ControlSeconds(1) / Mathf.Max(1f, targetSec));
                float barY = chip.yMax - 4f;
                if (progA > 0f)
                    RomanTheme.Fill(new Rect(chip.x + 2f, barY, (chip.width - 4f) * progA, 3f), RomanTheme.Gold);
                if (progB > 0f)
                    RomanTheme.Fill(new Rect(chip.xMax - 2f - (chip.width - 4f) * progB, barY, (chip.width - 4f) * progB, 3f), Team0Red);
            }
            // Live gate integrity pips on the left end of City Siege chip.
            if (siege && _b.Sim != null && _b.Sim.Siege != null && _b.Sim.Services?.Structures != null)
            {
                var st = _b.Sim.Services.Structures;
                float px = chip.x + 8f;
                for (int gi = 0; gi < st.Count; gi++)
                {
                    if (!st.IsGate(gi)) continue;
                    int stage = _b.Sim.Siege.GateStage(gi);
                    Color gc = stage == 3 ? new Color(0.45f, 0.90f, 0.45f)
                             : stage == 2 ? new Color(0.95f, 0.30f, 0.22f)
                             : stage == 1 ? new Color(0.95f, 0.72f, 0.24f)
                             : RomanTheme.Gold;
                    RomanTheme.Fill(new Rect(px, chip.y + 8f, 10f, 10f), gc);
                    RomanTheme.Frame(new Rect(px, chip.y + 8f, 10f, 10f), 1f);
                    px += 14f;
                }
            }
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
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip
            };
            _hintStyle.normal.textColor = TextCream;

            _tipStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft
            };
            _tipStyle.normal.textColor = TextCream;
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
