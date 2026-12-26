using System;
using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using AncientWarfare.Sim;
using AncientWarfare.Sim.Net;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    // Direct-IP / LAN / VPN (Hamachi & Radmin VPN) Multiplayer Lobby and in-battle status chip.
    public sealed class MultiplayerLobbyView : MonoBehaviour
    {
        private const float DesignW = 1920f;
        private const float DesignH = 1080f;
        private const int PanelDepth = -30;

        private static readonly Color Cream = new Color(0.95f, 0.89f, 0.76f);
        private static readonly Color Ink = new Color(0.11f, 0.15f, 0.17f);
        private static readonly Color Muted = new Color(0.27f, 0.33f, 0.34f);
        private static readonly Color ErrorColor = new Color(0.58f, 0.13f, 0.10f);
        private static readonly Color ReadyGreen = new Color(0.14f, 0.44f, 0.20f);

        private static readonly string[] Modes = { "Field Battle", "Timed Battle", "Hold Ground", "City Siege" };
        private static readonly string[] TimeLabels = { "Unlimited", "2 min", "5 min", "10 min", "20 min" };
        private static readonly int[] TimeLimits = { 0, 120, 300, 600, 1200 };

        private BattleBootstrap _boot;
        public bool IsOpen { get; private set; }

        private string _joinIp = "127.0.0.1";
        private string _portText = LanMultiplayerSession.DefaultPort.ToString();
        private string _playerName = "Commander";
        private string _localIpsText = "";

        private bool _dataReady;
        private List<FactionDefinition> _factions;
        private List<BattlefieldDefinition> _maps;
        private int[] _weatherValues;
        private string[] _weatherLabels;

        private bool _stylesReady;
        private Font _serif;
        private Texture2D _frame, _parchment, _header, _field, _normal, _hover, _pressed, _primaryTex, _primaryHoverTex;
        private GUIStyle _title, _statusTitle, _section, _caption, _value, _arrow, _button, _primaryButton, _desc, _errorStyle, _textField, _readyStyle;

        private void Awake()
        {
            Bind();
            if (_boot != null)
                _boot.RegisterEscapeHandler(this, BattleBootstrap.EscapePrioritySetup, HandleEscape, true);
        }

        private bool HandleEscape()
        {
            if (!IsOpen) return false;
            Close();
            return true;
        }

        private void Bind()
        {
            if (_boot != null) return;
            _boot = GetComponentInParent<BattleBootstrap>();
            if (_boot == null) _boot = FindAnyObjectByType<BattleBootstrap>();
        }

        public void Open()
        {
            Bind();
            EnsureData();
            var ips = LanMultiplayerSession.GetLocalIPv4Addresses();
            _localIpsText = string.Join("   |   ", ips);
            if (_joinIp == "127.0.0.1" && ips.Count > 0)
            {
                string first = ips[0].Split(' ')[0];
                if (!string.IsNullOrEmpty(first)) _joinIp = first;
            }
            IsOpen = true;
            if (_boot != null) _boot.RegisterModal(this);
        }

        public void Close()
        {
            if (_boot != null && _boot.Multiplayer != null && !_boot.IsMultiplayer)
                _boot.Multiplayer.Disconnect();
            IsOpen = false;
            if (_boot != null) _boot.UnregisterModal(this);
        }

        private void EnsureData()
        {
            if (_dataReady) return;
            _factions = new List<FactionDefinition>(ArmyPresets.AllFactions() ?? new List<FactionDefinition>());
            _factions.RemoveAll(f => f == null || string.IsNullOrEmpty(f.FactionId));
            _maps = new List<BattlefieldDefinition>(BattlefieldCatalog.AllBattlefields() ?? new List<BattlefieldDefinition>());
            _maps.RemoveAll(m => m == null || string.IsNullOrEmpty(m.Id));

            var presets = (WeatherState.Preset[])Enum.GetValues(typeof(WeatherState.Preset));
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

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _serif = Loc.FontFor(36);
            _frame = Solid(new Color(0.20f, 0.14f, 0.08f, 0.98f));
            _parchment = Solid(new Color(0.93f, 0.87f, 0.74f, 0.98f));
            _header = Solid(new Color(0.23f, 0.16f, 0.09f, 0.98f));
            _field = Solid(new Color(0.86f, 0.79f, 0.64f, 0.95f));
            _normal = Solid(new Color(0.29f, 0.21f, 0.12f, 0.96f));
            _hover = Solid(new Color(0.41f, 0.30f, 0.16f, 1f));
            _pressed = Solid(new Color(0.22f, 0.15f, 0.08f, 1f));
            _primaryTex = Solid(new Color(0.42f, 0.12f, 0.10f, 0.98f));
            _primaryHoverTex = Solid(new Color(0.56f, 0.18f, 0.14f, 1f));

            var labelBase = GUI.skin != null ? GUI.skin.label : new GUIStyle();
            var btnBase = GUI.skin != null ? GUI.skin.button : new GUIStyle();
            Font f = _serif != null ? _serif : labelBase.font;

            _title = new GUIStyle(labelBase) { font = f, fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _title.normal.textColor = Cream;
            _section = new GUIStyle(labelBase) { font = f, fontSize = 27, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _section.normal.textColor = Ink;
            _caption = new GUIStyle(labelBase) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
            _caption.normal.textColor = Muted;
            _value = new GUIStyle(labelBase) { font = f, fontSize = 22, alignment = TextAnchor.MiddleCenter };
            _value.normal.textColor = Ink;
            _desc = new GUIStyle(labelBase) { fontSize = 19, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            _desc.normal.textColor = Muted;
            _errorStyle = new GUIStyle(labelBase) { fontSize = 21, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _errorStyle.normal.textColor = ErrorColor;
            _readyStyle = new GUIStyle(labelBase) { font = f, fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _readyStyle.normal.textColor = ReadyGreen;

            _arrow = new GUIStyle(btnBase) { fontSize = 26, alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
            ApplyBtn(_arrow);
            _button = new GUIStyle(btnBase) { font = f, fontSize = 23, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(12, 12, 6, 6) };
            ApplyBtn(_button);
            _primaryButton = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _primaryButton.normal.background = _primaryTex;
            _primaryButton.hover.background = _primaryButton.focused.background = _primaryHoverTex;
            _primaryButton.active.background = _primaryTex;
            _primaryButton.normal.textColor = Cream;
            _primaryButton.hover.textColor = Color.white;

            _textField = new GUIStyle(GUI.skin != null ? GUI.skin.textField : new GUIStyle())
            {
                font = f, fontSize = 22, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 6, 6)
            };
            _textField.normal.textColor = Ink;
            _statusTitle = new GUIStyle(_title) { fontSize = 20 };
            _stylesReady = true;
        }

        private void ApplyBtn(GUIStyle s)
        {
            s.normal.background = _normal;
            s.hover.background = s.focused.background = _hover;
            s.active.background = _pressed;
            s.normal.textColor = Cream;
            s.hover.textColor = s.focused.textColor = Color.white;
            s.active.textColor = Cream;
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private void OnGUI()
        {
            if (_boot == null) Bind();
            if (_boot == null) return;

            var mp = _boot.Multiplayer;
            // In-battle connection status chip when playing multiplayer.
            if (!_boot.MenuVisible && mp != null && (mp.DesyncDetected || mp.WaitingForPeer || mp.Phase == MpPhase.Disconnected))
            {
                EnsureStyles();
                float w = 440f, h = 44f;
                var rect = new Rect((Screen.width - w) * 0.5f, 48f, w, h);
                GUI.DrawTexture(rect, _header);
                string msg = mp.DesyncDetected
                    ? $"DESYNC at turn {mp.DesyncTurn} (Press Esc for Menu)"
                    : mp.Phase == MpPhase.Disconnected
                    ? "Peer disconnected (Press Esc for Menu)"
                    : "Waiting for friend...";
                GUI.Label(rect, msg, _title.fontSize > 20 ? _statusTitle : _title);
                return;
            }

            if (!IsOpen) return;
            if (!_boot.MenuVisible)
            {
                IsOpen = false;
                _boot.UnregisterModal(this);
                return;
            }

            EnsureData();
            EnsureStyles();

            Color savedColor = GUI.color;
            Matrix4x4 savedMatrix = GUI.matrix;
            GUI.depth = PanelDepth;
            try
            {
                GUI.color = Color.white;
                if (Event.current != null && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
                {
                    Close();
                    Event.current.Use();
                    return;
                }
                float scale = Mathf.Min(Screen.width / DesignW, Screen.height / DesignH);
                if (scale <= 0f) return;
                GUI.matrix = Matrix4x4.TRS(
                    new Vector3((Screen.width - DesignW * scale) * 0.5f, (Screen.height - DesignH * scale) * 0.5f, 0f),
                    Quaternion.identity, new Vector3(scale, scale, 1f));
                DrawPanel(mp);
            }
            finally
            {
                GUI.matrix = savedMatrix;
                GUI.color = savedColor;
            }
        }

        private void DrawPanel(LanMultiplayerSession mp)
        {
            GUI.DrawTexture(new Rect(210, 64, 1500, 952), _frame);
            GUI.DrawTexture(new Rect(218, 72, 1484, 936), _parchment);
            GUI.DrawTexture(new Rect(218, 72, 1484, 78), _header);
            RomanTheme.Frame(new Rect(210, 64, 1500, 952), 2f);
            GUI.Label(new Rect(240, 76, 1440, 68), Loc.T("MULTIPLAYER — LAN / RADMIN VPN / HAMACHI"), _title);
            RomanTheme.Fill(new Rect(218f, 149f, 1484f, 1.5f), RomanTheme.Gold);

            if (mp.Phase == MpPhase.Idle || mp.Phase == MpPhase.Disconnected)
                DrawConnectView(mp);
            else if (mp.Phase == MpPhase.Listening || mp.Phase == MpPhase.Connecting)
                DrawWaitingView(mp);
            else if (mp.Phase == MpPhase.Lobby)
                DrawLobbyView(mp);

            if (!string.IsNullOrEmpty(mp.StatusMessage))
                GUI.Label(new Rect(260, 882, 1400, 38), mp.StatusMessage,
                    mp.Phase == MpPhase.Disconnected || mp.DesyncDetected ? _errorStyle : _value);

            RomanTheme.Fill(new Rect(260f, 926f, 1400f, 1.5f), RomanTheme.GoldDim);
            if (GUI.Button(new Rect(260, 938, 220, 54), Loc.T("Back"), _button))
            {
                UiClickSound.Play();
                Close();
            }
        }

        private void DrawConnectView(LanMultiplayerSession mp)
        {
            GUI.Label(new Rect(260, 174, 1400, 44),
                "Connect both PCs to the same Radmin VPN or Hamachi network (or local LAN). Host shares their IP below; Friend joins it.",
                _desc);

            GUI.DrawTexture(new Rect(260, 226, 1400, 62), _field);
            GUI.Label(new Rect(280, 230, 260, 52), "Your VPN / LAN IP:", _section);
            GUI.Label(new Rect(550, 230, 1080, 52), _localIpsText, _value);

            // Left column: HOST
            GUI.DrawTexture(new Rect(260, 316, 670, 520), _field);
            GUI.Label(new Rect(290, 336, 610, 42), "HOST BATTLE (Army A)", _section);
            GUI.Label(new Rect(290, 396, 200, 32), "Host Name", _caption);
            _playerName = GUI.TextField(new Rect(290, 430, 610, 46), _playerName, 24, _textField);
            GUI.Label(new Rect(290, 496, 200, 32), "TCP Port (default 7777)", _caption);
            _portText = GUI.TextField(new Rect(290, 530, 240, 46), _portText, 6, _textField);
            GUI.Label(new Rect(290, 594, 610, 74),
                "Host chooses the map, battle mode (Field, Hold Ground Fort, City Siege), weather, and siege roles.",
                _desc);
            if (GUI.Button(new Rect(290, 746, 610, 62), "HOST BATTLE", _primaryButton))
            {
                UiClickSound.Play();
                int port = ParsePort();
                var cfg = new MpMatchConfig
                {
                    FactionA = _factions[0].FactionId,
                    PresetA = _factions[0].Presets.Count > 0 ? _factions[0].Presets[0].PresetName : "",
                    FactionB = _factions.Count > 1 ? _factions[1].FactionId : _factions[0].FactionId,
                    PresetB = _factions.Count > 1 && _factions[1].Presets.Count > 0 ? _factions[1].Presets[0].PresetName : "",
                    MapId = "grassland",
                    Mode = (int)BattleMode.Field,
                    HostName = string.IsNullOrWhiteSpace(_playerName) ? "Host" : _playerName.Trim(),
                };
                mp.StartHost(port, cfg);
            }

            // Right column: JOIN
            GUI.DrawTexture(new Rect(990, 316, 670, 520), _field);
            GUI.Label(new Rect(1020, 336, 610, 42), "JOIN BATTLE (Army B)", _section);
            GUI.Label(new Rect(1020, 396, 400, 32), "Host IP (Radmin 26.x.x.x / Hamachi 25.x.x.x)", _caption);
            _joinIp = GUI.TextField(new Rect(1020, 430, 610, 46), _joinIp, 45, _textField);
            GUI.Label(new Rect(1020, 496, 200, 32), "TCP Port (default 7777)", _caption);
            _portText = GUI.TextField(new Rect(1020, 530, 240, 46), _portText, 6, _textField);
            GUI.Label(new Rect(1020, 594, 610, 74),
                "Enter your friend's Radmin VPN or Hamachi IPv4 address and click Join Battle.",
                _desc);
            if (GUI.Button(new Rect(1020, 746, 610, 62), "JOIN BATTLE", _primaryButton))
            {
                UiClickSound.Play();
                mp.StartClient(_joinIp, ParsePort(), _playerName);
            }
        }

        private void DrawWaitingView(LanMultiplayerSession mp)
        {
            GUI.DrawTexture(new Rect(360, 260, 1200, 480), _field);
            GUI.Label(new Rect(400, 300, 1120, 54),
                mp.Role == MpRole.Host ? "WAITING FOR FRIEND TO CONNECT..." : "CONNECTING TO HOST...",
                _section);
            if (mp.Role == MpRole.Host)
            {
                GUI.Label(new Rect(400, 380, 1120, 36), "Share your Radmin VPN / Hamachi IPv4 address with your friend:", _caption);
                GUI.Label(new Rect(400, 426, 1120, 54), _localIpsText + "   (Port " + mp.Port + ")", _value);
            }
            if (GUI.Button(new Rect(760, 620, 400, 58), "CANCEL", _button))
            {
                UiClickSound.Play();
                mp.Disconnect();
            }
        }

        private void DrawLobbyView(LanMultiplayerSession mp)
        {
            bool isHost = mp.Role == MpRole.Host;
            var cfg = mp.Config;
            bool dirty = false;

            // Army A (Host)
            GUI.DrawTexture(new Rect(260, 178, 670, 280), _field);
            string roleA = cfg.Mode == (int)BattleMode.CitySiege ? (cfg.SiegeAttackerTeam == 0 ? " — ATTACKER" : " — DEFENDER") : "";
            GUI.Label(new Rect(284, 194, 620, 38), $"HOST ({cfg.HostName}) — Army A{roleA}", _section);
            int fA = IndexOfFaction(cfg.FactionA);
            int pA = IndexOfPreset(fA, cfg.PresetA);
            if (isHost)
            {
                int nfA = Selector(284, 246, 620, "Faction", _factions[fA].FactionName, fA, _factions.Count);
                if (nfA != fA) { fA = nfA; pA = 0; cfg.FactionA = _factions[fA].FactionId; cfg.PresetA = PresetName(fA, 0); dirty = true; }
                int npA = Selector(284, 338, 620, "Army Preset", PresetName(fA, pA), pA, PresetCount(fA));
                if (npA != pA) { cfg.PresetA = PresetName(fA, npA); dirty = true; }
            }
            else
            {
                GUI.Label(new Rect(284, 260, 620, 40), "Faction: " + _factions[fA].FactionName, _value);
                GUI.Label(new Rect(284, 326, 620, 40), "Preset: " + PresetName(fA, pA), _value);
            }

            // Army B (Client)
            GUI.DrawTexture(new Rect(990, 178, 670, 280), _field);
            string roleB = cfg.Mode == (int)BattleMode.CitySiege ? (cfg.SiegeAttackerTeam == 1 ? " — ATTACKER" : " — DEFENDER") : "";
            GUI.Label(new Rect(1014, 194, 620, 38), $"FRIEND ({cfg.ClientName}) — Army B{roleB}", _section);
            int fB = IndexOfFaction(cfg.FactionB);
            int pB = IndexOfPreset(fB, cfg.PresetB);
            if (!isHost)
            {
                bool clientDirty = false;
                int nfB = Selector(1014, 246, 620, "Faction", _factions[fB].FactionName, fB, _factions.Count);
                if (nfB != fB) { fB = nfB; pB = 0; cfg.FactionB = _factions[fB].FactionId; cfg.PresetB = PresetName(fB, 0); clientDirty = true; }
                int npB = Selector(1014, 338, 620, "Army Preset", PresetName(fB, pB), pB, PresetCount(fB));
                if (npB != pB) { cfg.PresetB = PresetName(fB, npB); clientDirty = true; }
                if (clientDirty) mp.SendClientChoice(cfg.FactionB, cfg.PresetB, cfg.ClientReady);
            }
            else
            {
                GUI.Label(new Rect(1014, 260, 620, 40), "Faction: " + _factions[fB].FactionName, _value);
                GUI.Label(new Rect(1014, 326, 620, 40), "Preset: " + PresetName(fB, pB), _value);
                GUI.Label(new Rect(1014, 396, 620, 40), cfg.ClientReady ? "STATUS: READY" : "STATUS: PICKING ARMY...",
                    cfg.ClientReady ? _readyStyle : _caption);
            }

            // Match settings
            GUI.DrawTexture(new Rect(260, 484, 1400, 370), _field);
            GUI.Label(new Rect(284, 500, 600, 38), "BATTLE SETTINGS (Host Controlled)", _section);

            var validMaps = ValidMapsForMode(cfg.Mode);
            int curMapIdx = IndexOfMap(cfg.MapId);
            int validPos = validMaps.IndexOf(curMapIdx);
            if (validPos < 0 && validMaps.Count > 0)
            {
                curMapIdx = validMaps[0];
                validPos = 0;
                cfg.MapId = _maps[curMapIdx].Id;
                if (isHost) dirty = true;
            }
            string mapLabel = _maps[curMapIdx].BattlefieldName + (cfg.Mode == (int)BattleMode.HoldGround ? " (Fort)" : "");
            int wIdx = Math.Max(0, Array.IndexOf(_weatherValues, cfg.Weather));
            int tIdx = Math.Max(0, Array.IndexOf(TimeLimits, cfg.TimeLimitSeconds));

            if (isHost)
            {
                int nMode = Selector(284, 554, 420, "Battle Mode", Modes[Mathf.Clamp(cfg.Mode, 0, Modes.Length - 1)], cfg.Mode, Modes.Length);
                if (nMode != cfg.Mode)
                {
                    cfg.Mode = nMode;
                    var vm = ValidMapsForMode(cfg.Mode);
                    if (vm.Count > 0 && !vm.Contains(IndexOfMap(cfg.MapId))) cfg.MapId = _maps[vm[0]].Id;
                    dirty = true;
                }

                int nValidPos = Selector(734, 554, 460,
                    cfg.Mode == (int)BattleMode.CitySiege ? "City" : cfg.Mode == (int)BattleMode.HoldGround ? "Fort Map" : "Map",
                    mapLabel, validPos, validMaps.Count);
                if (nValidPos != validPos && validMaps.Count > 0)
                {
                    cfg.MapId = _maps[validMaps[nValidPos]].Id;
                    dirty = true;
                }

                int nWeather = Selector(1224, 554, 400, "Weather", _weatherLabels[wIdx], wIdx, _weatherLabels.Length);
                if (nWeather != wIdx) { cfg.Weather = _weatherValues[nWeather]; dirty = true; }

                int nTime = Selector(284, 654, 420, "Battle Time", TimeLabels[tIdx], tIdx, TimeLabels.Length);
                if (nTime != tIdx) { cfg.TimeLimitSeconds = TimeLimits[nTime]; dirty = true; }

                if (cfg.Mode == (int)BattleMode.CitySiege)
                {
                    int nAtk = Selector(734, 654, 460, "Siege Attacker",
                        cfg.SiegeAttackerTeam == 0 ? "Host (Army A)" : "Friend (Army B)",
                        cfg.SiegeAttackerTeam, 2);
                    if (nAtk != cfg.SiegeAttackerTeam) { cfg.SiegeAttackerTeam = nAtk; dirty = true; }

                    int nRams = Selector(1224, 654, 400, "Battering Rams", cfg.SiegeRams + " Rams",
                        cfg.SiegeRams, BattleRules.MaxSiegeRams + 1);
                    if (nRams != cfg.SiegeRams) { cfg.SiegeRams = nRams; dirty = true; }
                }

                if (dirty) mp.SendLobbyState();

                if (GUI.Button(new Rect(1220, 938, 440, 54), "START MULTIPLAYER BATTLE", _primaryButton))
                {
                    UiClickSound.Play();
                    mp.HostStartBattle();
                }
            }
            else
            {
                GUI.Label(new Rect(284, 566, 420, 44), "Mode: " + Modes[Mathf.Clamp(cfg.Mode, 0, Modes.Length - 1)], _value);
                GUI.Label(new Rect(734, 566, 460, 44), "Map: " + mapLabel, _value);
                GUI.Label(new Rect(1224, 566, 400, 44), "Weather: " + _weatherLabels[wIdx], _value);
                GUI.Label(new Rect(284, 636, 420, 44), "Time: " + TimeLabels[tIdx], _value);
                if (cfg.Mode == (int)BattleMode.CitySiege)
                {
                    GUI.Label(new Rect(734, 636, 890, 44),
                        $"Attacker: {(cfg.SiegeAttackerTeam == 0 ? "Host" : "Friend")}   |   Rams: {cfg.SiegeRams}", _value);
                }

                if (GUI.Button(new Rect(1220, 938, 440, 54), cfg.ClientReady ? "READY (Click to Unready)" : "CLICK WHEN READY",
                    cfg.ClientReady ? _button : _primaryButton))
                {
                    UiClickSound.Play();
                    mp.SendClientChoice(cfg.FactionB, cfg.PresetB, !cfg.ClientReady);
                }
            }
        }

        private int Selector(float x, float y, float w, string caption, string val, int index, int count)
        {
            GUI.Label(new Rect(x, y, w, 24), caption, _caption);
            float btnW = 46f;
            float rowY = y + 26f;
            int next = index;
            if (GUI.Button(new Rect(x, rowY, btnW, 44f), "<", _arrow) && count > 0)
            {
                UiClickSound.Play();
                next = (index - 1 + count) % count;
            }
            GUI.Label(new Rect(x + btnW, rowY, w - btnW * 2f, 44f), val, _value);
            if (GUI.Button(new Rect(x + w - btnW, rowY, btnW, 44f), ">", _arrow) && count > 0)
            {
                UiClickSound.Play();
                next = (index + 1) % count;
            }
            return next;
        }

        private List<int> ValidMapsForMode(int mode)
        {
            var list = new List<int>(_maps.Count);
            for (int i = 0; i < _maps.Count; i++)
            {
                if (mode == (int)BattleMode.CitySiege && !_maps[i].HasObjective) continue;
                if (mode == (int)BattleMode.HoldGround && _maps[i].HasObjective) continue;
                list.Add(i);
            }
            return list;
        }

        private int ParsePort()
        {
            return int.TryParse(_portText, out int p) && p > 0 && p <= 65535 ? p : LanMultiplayerSession.DefaultPort;
        }

        private int IndexOfFaction(string id)
        {
            for (int i = 0; i < _factions.Count; i++)
                if (string.Equals(_factions[i].FactionId, id, StringComparison.Ordinal)) return i;
            return 0;
        }

        private int PresetCount(int factionIdx) => Mathf.Max(1, _factions[factionIdx].Presets.Count);

        private int IndexOfPreset(int factionIdx, string name)
        {
            var presets = _factions[factionIdx].Presets;
            for (int i = 0; i < presets.Count; i++)
                if (string.Equals(presets[i].PresetName, name, StringComparison.Ordinal)) return i;
            return 0;
        }

        private string PresetName(int factionIdx, int presetIdx)
        {
            var presets = _factions[factionIdx].Presets;
            if (presets.Count == 0) return "";
            return presets[Mathf.Clamp(presetIdx, 0, presets.Count - 1)].PresetName;
        }

        private int IndexOfMap(string id)
        {
            for (int i = 0; i < _maps.Count; i++)
                if (string.Equals(_maps[i].Id, id, StringComparison.Ordinal)) return i;
            return 0;
        }
    }
}
