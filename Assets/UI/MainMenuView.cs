using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;
using Action = AncientWarfare.Presentation.GameSettings.GameAction;

namespace AncientWarfare.UI
{
    // Main menu and field manual share the same responsive design coordinates and input paths.
    public sealed class MainMenuView : MonoBehaviour
    {
        private BattleBootstrap _battle;
        private CustomBattleSetupView _setup;
        private MultiplayerLobbyView _multiplayer;
        private SettingsView _settings;
        private Texture2D _background;
        private Texture2D _authorLogo;
        private Texture2D _bronzeNormal;
        private Texture2D _bronzeHover;
        private Texture2D _bronzePressed;
        private Texture2D _vignette;
        private Font _serif;
        private GUIStyle _title;
        private GUIStyle _manualTitle, _manualSection, _manualKey, _manualNavActive, _manualNav;
        private GUIStyle _button;
        private GUIStyle _primary;
        private GUIStyle _tabLabel, _tabNumeral, _spqr;
        private Texture2D _primaryTexture;
        private Texture2D _primaryHover;
        private GUIStyle _manual;
        private GUIStyle _footer;
        private GUIStyle _footerRight;
        private GUIStyle _creditCaption, _creditName, _creditSeal;
        private bool _controls;
        // Pointer position in 1920x1080 menu-local space, refreshed each OnGUI frame.
        private float _mouseLocalX, _mouseLocalY;
        private int _selected;
        private bool _keyboardNavigation;
        private Vector2 _lastPointer;
        private int _manualTab;
        private string _versionTag = "";    // cached: the footer label is otherwise re-joined
        private readonly Color _goldBright = new Color(0.87f, 0.74f, 0.44f);
        private readonly Color _cream = new Color(0.92f, 0.87f, 0.74f);
        private static readonly Color CarvedShadow = new Color(0.30f, 0.22f, 0.14f, 0.92f);

        // 1920x1080 design space. The menu is laid out in these units and scaled with a
        // centred GUI.matrix, so it fills 1280x720, 1600x900 and 1920x1080 alike without any
        // element leaving the frame.
        private const float Cw = 1920f;
        private const float Ch = 1080f;
        private const float ChipH = 64f;
        private const int ChipVisible = 5;


        private void Awake()
        {
            _battle = GetComponentInParent<BattleBootstrap>();
            _setup = GetComponent<CustomBattleSetupView>();
            _background = Resources.Load<Texture2D>("Menu/river-at-dawn")
                ?? Resources.Load<Texture2D>("Menu/roman-empire-bg");
            _authorLogo = Resources.Load<Texture2D>("Menu/author_logo");
            // Serif display wordmark with a locale-aware fallback chain for Cyrillic and
            // Azerbaijani-specific Latin glyphs.
            _serif = Loc.FontFor(88);
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            _bronzeNormal = Bronze(0f);
            _bronzeHover = Bronze(0.35f);
            _bronzePressed = Bronze(-0.08f);
            _vignette = MakeVignette();
            string build = Application.version;
            _versionTag = (!string.IsNullOrEmpty(build) && build.Length <= 15) ? "v" + build : "";
            _title = new GUIStyle(GUI.skin.label)
            {
                font = _serif != null ? _serif : GUI.skin.label.font,
                fontSize = 98,
                fontStyle = FontStyle.Normal,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0)
            };
            _title.normal.textColor = _cream;
            _manualTitle = new GUIStyle(_title) { fontSize = 57, alignment = TextAnchor.MiddleLeft };
            _manual = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(),
            };
            _manual.normal.textColor = _cream;
            _manualSection = new GUIStyle(_manual) { fontSize = 34, fontStyle = FontStyle.Bold };
            _manualKey = new GUIStyle(_manual) { fontSize = 19, alignment = TextAnchor.MiddleCenter };
            _manualKey.normal.textColor = new Color(0.96f, 0.88f, 0.67f);
            _footer = new GUIStyle(GUI.skin.label) { fontSize = 17 };
            _footer.normal.textColor = new Color(0.81f, 0.78f, 0.71f);
            _footerRight = new GUIStyle(_footer) { alignment = TextAnchor.MiddleRight };
            _button = new GUIStyle(GUI.skin.button)
            {
                fontSize = 26,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(32, 20, 10, 10),
                border = new RectOffset(0, 0, 0, 0)
            };
            _button.normal.background = _bronzeNormal;
            _button.hover.background = _bronzeHover;
            _button.focused.background = _bronzeHover;
            _button.active.background = _bronzePressed;
            _button.normal.textColor = _cream;
            _button.hover.textColor = Color.white;
            _button.focused.textColor = Color.white;
            _button.active.textColor = _cream;
            _primaryTexture = MenuButtonTexture(new Color(0.36f, 0.105f, 0.09f, 0.98f), true);
            _primaryHover = MenuButtonTexture(new Color(0.50f, 0.16f, 0.125f, 1f), true);
            _primary = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _primary.normal.background = _primaryTexture;
            _primary.hover.background = _primary.focused.background = _primaryHover;
            _primary.active.background = _primaryTexture;
            _manualNav = new GUIStyle(_button) { fontSize = 22 };
            _manualNavActive = new GUIStyle(_primary) { fontSize = 22 };

            // Roman tab furniture: engraved numeral on a bronze coin, spaced caption, and the
            // SPQR line under the wordmark. Purely decorative; the button underneath keeps input.
            _tabLabel = new GUIStyle(GUI.skin.label)
            {
                font = _serif != null ? _serif : GUI.skin.label.font,
                fontSize = 26, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(), clipping = TextClipping.Clip,
            };
            _tabLabel.normal.textColor = _cream;
            _tabNumeral = new GUIStyle(_tabLabel)
            {
                fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
            };
            _tabNumeral.normal.textColor = new Color(0.16f, 0.12f, 0.07f);
            _spqr = new GUIStyle(_tabLabel) { fontSize = 17 };
            _spqr.normal.textColor = new Color(_goldBright.r, _goldBright.g, _goldBright.b, 0.72f);

            _creditCaption = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(),
            };
            _creditCaption.normal.textColor = new Color(0.78f, 0.70f, 0.55f);
            _creditName = new GUIStyle(_title) { fontSize = 34, alignment = TextAnchor.MiddleLeft };
            _creditName.normal.textColor = new Color(0.97f, 0.95f, 0.90f);
            _creditSeal = new GUIStyle(GUI.skin.label)
            {
                font = _serif != null ? _serif : GUI.skin.label.font,
                fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(),
            };
            _creditSeal.normal.textColor = new Color(0.93f, 0.80f, 0.52f);
        }

        private void HandleKeyboard()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return;

            // Another view (e.g. Settings on top of the menu) may already have resolved this
            // frame's Escape through the bootstrap boundary; never act on it twice.
            if (e.keyCode == KeyCode.Escape && _battle.EscapeConsumedThisFrame)
            {
                e.Use();
                return;
            }

            if (_controls)
            {
                if (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.RightArrow)
                    _manualTab = (_manualTab + ManualTabs.Length + 1) % ManualTabs.Length;
                else if (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.LeftArrow)
                    _manualTab = (_manualTab + ManualTabs.Length - 1) % ManualTabs.Length;
                else if (e.keyCode == KeyCode.Escape)
                    _controls = false;
                else return;
                e.Use();
                return;
            }

            int count = _battle.CanResumeBattle ? 6 : 5;
            _selected = Mathf.Clamp(_selected, 0, count - 1);
            if (e.keyCode == KeyCode.UpArrow)
            {
                _selected = (_selected + count - 1) % count;
                _keyboardNavigation = true;
            }
            else if (e.keyCode == KeyCode.DownArrow)
            {
                _selected = (_selected + 1) % count;
                _keyboardNavigation = true;
            }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Activate(_selected);
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                if (_battle.CanResumeBattle) _battle.ResumeBattle();
                else return;
            }
            else return;
            e.Use();
        }

        private string Label(int index)
        {
            if (_battle.CanResumeBattle)
            {
                if (index == 0) return Loc.T("RESUME BATTLE");
                index--;
            }
            return Loc.T(index == 0 ? "CUSTOM BATTLE"
                : index == 1 ? "MULTIPLAYER (LAN / VPN)"
                : index == 2 ? "CONTROLS"
                : index == 3 ? "SETTINGS"
                : "QUIT");
        }

        private void Activate(int index)
        {
            UiClickSound.Play();
            if (_battle.CanResumeBattle)
            {
                if (index == 0) { _battle.ResumeBattle(); return; }
                index--;
            }
            switch (index)
            {
                case 0: _setup.Open(); break;
                case 1: if (_multiplayer != null) _multiplayer.Open(); break;
                case 2: _controls = true; _manualTab = 0; break;
                case 3: if (_settings != null) _settings.Open(); break;
                case 4: Application.Quit(); break;
            }
        }

        private void OnGUI()
        {
            if (_battle == null) return;
            if (!_battle.MenuVisible)
            {
                _selected = 0;
                _controls = false;
                return;
            }
            if (_setup == null) _setup = GetComponent<CustomBattleSetupView>();
            if (_multiplayer == null)
            {
                _multiplayer = GetComponent<MultiplayerLobbyView>();
                if (_multiplayer == null) _multiplayer = gameObject.AddComponent<MultiplayerLobbyView>();
            }
            if (_settings == null)
            {
                _settings = GetComponent<SettingsView>();
                if (_settings == null) _settings = gameObject.AddComponent<SettingsView>();
            }
            bool setupOpen = _setup != null && _setup.IsOpen;
            bool mpOpen = _multiplayer != null && _multiplayer.IsOpen;
            bool settingsOpen = _settings != null && _settings.IsOpen;
            if (!setupOpen && !mpOpen && !settingsOpen) HandleKeyboard();
            if (!_battle.MenuVisible) return;
            EnsureStyles();
            Loc.ApplyFonts(_title, _manualTitle, _manual, _manualSection, _manualKey,
                _manualNav, _manualNavActive, _button, _primary, _footer, _footerRight,
                _creditCaption, _creditName, _creditSeal, _tabLabel, _tabNumeral, _spqr);

            Color color = GUI.color;
            Matrix4x4 matrix = GUI.matrix;
            int depth = GUI.depth;
            bool enabled = GUI.enabled;
            try
            {
                GUI.depth = -20;
                GUI.color = Color.white;
                if (_background != null)
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _background, ScaleMode.ScaleAndCrop);
                if (_vignette != null)
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignette);
                if (setupOpen || mpOpen || settingsOpen) return; // the top panel draws itself

                // Shared by the composition draw and the pointer->local-space conversion below.
                float scale = Mathf.Min(Screen.width / Cw, Screen.height / Ch);
                float originX = (Screen.width - Cw * scale) * 0.5f;
                float originY = (Screen.height - Ch * scale) * 0.5f;
                GUI.matrix = Matrix4x4.TRS(new Vector3(originX, originY, 0f), Quaternion.identity,
                    new Vector3(scale, scale, 1f));

                // Pointer -> local menu space (GUI space is Y-down; the matrix scales and centres).
                // Stored in fields because DrawMenuComposition (separate method) does hit-testing.
                float toLocal = scale > 0f ? 1f / scale : 0f;
                _mouseLocalX = (Input.mousePosition.x - originX) * toLocal;
                _mouseLocalY = (Screen.height - Input.mousePosition.y - originY) * toLocal;

                if (_controls) DrawManualComposition();
                else DrawMenuComposition();
                DrawFooter();
            }
            finally
            {
                GUI.enabled = enabled;
                GUI.depth = depth;
                GUI.matrix = matrix;
                GUI.color = color;
            }
        }

        // Title, primary command and keyboard-navigable menu.
        private void DrawMenuComposition()
        {
            // Carved marble title: dark offset pass, then the cream pass on top.
            GUI.color = CarvedShadow;
            GUI.Label(new Rect(124, 119, 700, 250), Loc.T("ANCIENT\nWARFARE"), _title);
            GUI.color = Color.white;
            GUI.Label(new Rect(120, 115, 700, 250), Loc.T("ANCIENT\nWARFARE"), _title);

            GUI.color = _goldBright;
            GUI.DrawTexture(new Rect(125, 387, 110, 2), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(125, 397, 460, 26), "S · P · Q · R", _spqr);

            bool resume = _battle.CanResumeBattle;
            int count = resume ? 6 : 5;
            var pointer = new Vector2(_mouseLocalX, _mouseLocalY);
            if ((pointer - _lastPointer).sqrMagnitude > 0.01f) _keyboardNavigation = false;
            _lastPointer = pointer;
            int focus = Mathf.Clamp(_selected, 0, count - 1);

            // Rows sit at an 80px pitch inside a fixed viewport; the list scrolls to keep the
            // focused row visible, so 4 or 5 entries never overrun the frame.
            var viewport = new Rect(125f, 445f, 480f, (ChipVisible - 1) * 80f + ChipH);
            float contentH = (count - 1) * 80f + ChipH;
            float maxScroll = Mathf.Max(0f, contentH - viewport.height);
            float scrollY = 0f;
            if (maxScroll > 0f)
                scrollY = Mathf.Clamp(focus * 80f + ChipH * 0.5f - viewport.height * 0.5f, 0f, maxScroll);

            // Pointer-over test uses the shared local-space conversion computed in OnGUI.
            bool over = _mouseLocalX >= viewport.x && _mouseLocalX <= viewport.xMax && _mouseLocalY >= viewport.y && _mouseLocalY <= viewport.yMax;

            var rowScroll = new Vector2(0f, scrollY);
            rowScroll = GUI.BeginScrollView(viewport, rowScroll, new Rect(0f, 0f, 452f, contentH));
            int hover = -1;
            for (int i = 0; i < count; i++)
            {
                var rect = new Rect(0f, i * 80f, 452f, ChipH);
                bool clicked = !_battle.UiModalOpen && GUI.Button(rect, GUIContent.none, i == 0 ? _primary : _button);
                DrawMenuTab(rect, i, i == focus);
                if (clicked) Activate(i);
                if (over)
                {
                    // Pointer Y inside the scroll content = local Y - viewport top + scroll.
                    float localY = _mouseLocalY - viewport.y + rowScroll.y;
                    if (localY >= rect.y && localY <= rect.yMax && _mouseLocalX >= viewport.x && _mouseLocalX <= viewport.x + 452f)
                        hover = i;
                }
            }
            GUI.EndScrollView(false);
            // A stationary pointer must not undo keyboard navigation on later repaints.
            if (hover >= 0 && !_keyboardNavigation) focus = hover;
            _selected = focus;

            // Shimmer on the focused row (drawn in screen space, so shift by the row scroll).
            float selY = viewport.y + focus * 80f - rowScroll.y;
            if (focus >= 0 && selY + ChipH > viewport.y - 2f && selY < viewport.yMax)
            {
                var selRect = new Rect(viewport.x, selY, 452f, ChipH);
                DrawShimmer(selRect);
            }

            DrawCredit();
        }

        // Roman tab furniture drawn over the button: a numeral coin, the label in spaced caps,
        // a gold margin on the focused row and a laurel sprig at its right edge.
        private static readonly string[] TabNumerals = { "I", "II", "III", "IV", "V" };

        // Laconic ancient Roman tab: dark engraved stone slab, thin left crimson bar on focus,
        // minimal Roman numeral in muted gold, and crisp serif caption.
        private void DrawMenuTab(Rect rect, int index, bool focused)
        {
            Color gold = focused
                ? _goldBright
                : new Color(_goldBright.r, _goldBright.g, _goldBright.b, 0.55f);

            // Minimal left architectural bar: crimson on primary/focused, muted bronze otherwise.
            RomanTheme.Fill(new Rect(rect.x, rect.y + 10f, 3f, rect.height - 20f),
                focused ? new Color(0.76f, 0.18f, 0.14f, 0.96f) : gold);

            // Engraved Roman numeral (no heavy box) + subtle vertical separator.
            var numRect = new Rect(rect.x + 14f, rect.y, 34f, rect.height);
            _tabNumeral.normal.textColor = gold;
            GUI.Label(numRect, index < TabNumerals.Length ? TabNumerals[index] : "", _tabNumeral);
            RomanTheme.Fill(new Rect(rect.x + 52f, rect.y + 18f, 1f, rect.height - 36f),
                new Color(_goldBright.r, _goldBright.g, _goldBright.b, focused ? 0.45f : 0.22f));

            // Clean carved serif label.
            var textRect = new Rect(rect.x + 66f, rect.y, rect.width - 84f, rect.height);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.Label(new Rect(textRect.x + 1.5f, textRect.y + 1.5f, textRect.width, textRect.height), Label(index), _tabLabel);
            GUI.color = Color.white;
            GUI.Label(textRect, Label(index), _tabLabel);
        }

        // Author logo in the bottom-left corner: renders the bronze Roman eagle emblem ("BY QAFARZADE CELIL")
        // using its true 562:429 aspect ratio (immune to NPOT import padding) and sized cleanly below QUIT.
        private void DrawCredit()
        {
            if (_authorLogo != null)
            {
                const float logoH = 164f;
                const float trueAspect = 562f / 429f;
                float logoW = logoH * trueAspect;
                var rect = new Rect(125f, 1054f - logoH, logoW, logoH);
                GUI.color = Color.white;
                GUI.DrawTexture(rect, _authorLogo, ScaleMode.StretchToFill, true);
                return;
            }
            var block = new Rect(112f, 926f, 560f, 100f);
            RomanTheme.Fill(block, new Color(0.045f, 0.042f, 0.040f, 0.62f));
            RomanTheme.Fill(new Rect(block.x, block.y, 3f, block.height), RomanTheme.Gold);
            GUI.Label(new Rect(block.x + 28f, block.y + 20f, 420f, 22f), Loc.T("C R E A T E D   B Y"), _creditCaption);
            GUI.Label(new Rect(block.x + 28f, block.y + 41f, 440f, 42f), "Qafarzade Celil", _creditName);
        }

        private void DrawManualComposition()
        {
            var panel = new Rect(193f, 106f, 1534f, 868f);
            RomanTheme.Panel(panel, RomanTheme.Stone);
            RomanTheme.Laurel(new Rect(198f, 134f, 44f, 62f), false, 0.9f, 6);
            GUI.Label(new Rect(241f, 127f, 1250f, 76f), Loc.T("Controls"), _manualTitle);
            RomanTheme.Rule(new Rect(241f, 221f, 1438f, 10f));

            for (int i = 0; i < ManualTabs.Length; i++)
            {
                var tab = new Rect(241f, 257f + i * 66f, 252f, 54f);
                if (GUI.Button(tab, Loc.T(ManualTabs[i]), i == _manualTab ? _manualNavActive : _manualNav))
                {
                    UiClickSound.Play();
                    _manualTab = i;
                }
                if (i == _manualTab)
                    RomanTheme.Medallion(new Rect(tab.x + 9f, tab.center.y - 6f, 12f, 12f), RomanTheme.Gold);
            }

            RomanTheme.Fill(new Rect(520f, 256f, 1f, 592f), RomanTheme.GoldDim);
            GUI.Label(new Rect(549f, 249f, 1100f, 45f), Loc.T(ManualTabs[_manualTab]), _manualSection);
            var items = ManualContents[_manualTab];
            // Fit all rows cleanly above the bottom divider (y=863) without overflowing or clipping.
            const float listTop = 304f;
            const float listBottom = 852f;
            float avail = listBottom - listTop;
            float step = items.Length > 0 ? Mathf.Min(52f, avail / items.Length) : 52f;
            float rowH = Mathf.Max(34f, step - 5f);
            float keyH = Mathf.Min(32f, rowH - 8f);
            for (int i = 0; i < items.Length; i++)
            {
                var row = new Rect(549f, listTop + i * step, 1130f, rowH);
                RomanTheme.Fill(row, i % 2 == 0 ? RomanTheme.StoneRow : RomanTheme.StoneRowAlt);
                RomanTheme.Fill(new Rect(row.x, row.y, 3f, row.height), RomanTheme.GoldDim);
                GUI.Label(new Rect(row.x + 16f, row.y, 708f, row.height), Loc.T(items[i].Description), _manual);

                var key = new Rect(row.xMax - 344f, row.y + (rowH - keyH) * 0.5f, 326f, keyH);
                RomanTheme.Plate(key, new Color(0.200f, 0.160f, 0.110f, 1f));
                string keyText;
                if (items[i].Binding.HasValue)
                {
                    KeyCode bound = GameSettings.KeyFor(items[i].Binding.Value);
                    keyText = bound == KeyCode.None
                        ? Loc.T("Unbound (rebind in Settings)")
                        : GameSettings.KeyLabel(items[i].Binding.Value);
                }
                else
                {
                    keyText = Loc.T(items[i].Key);
                }
                GUI.Label(key, keyText, _manualKey);
            }

            RomanTheme.Rule(new Rect(241f, 863f, 1438f, 10f));
            if (GUI.Button(new Rect(241f, 893f, 171f, 48f), Loc.T("Back"), _manualNav))
            {
                UiClickSound.Play();
                _controls = false;
            }
            GUI.Label(new Rect(431f, 898f, 420f, 36f), Loc.T("Esc to go back"), _footer);
            if (GUI.Button(new Rect(1448f, 893f, 231f, 48f), Loc.T("Rebind keys"), _manualNavActive))
            {
                UiClickSound.Play();
                _settings.OpenControls();
            }
        }

        private static void FillManual(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void DrawFooter()
        {
            GUI.color = Color.white;
            if (_versionTag.Length > 0)
                GUI.Label(new Rect(Cw - 465f, 1006, 340f, 28), _versionTag, _footerRight);
        }

        private void DrawShimmer(Rect r)
        {
            float t = Time.unscaledTime * 0.9f;
            float pulse = GameSettings.MenuMotion ? 0.5f + 0.5f * Mathf.Sin(t * 1.6f) : 0.8f;
            GUI.color = new Color(_goldBright.r, _goldBright.g, _goldBright.b, 0.30f + 0.35f * pulse);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, 2f, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - 2f, r.y, 2f, r.height), Texture2D.whiteTexture);

            if (!GameSettings.MenuMotion) { GUI.color = Color.white; return; }
            // Travelling sheen: a soft vertical band that sweeps left-to-right and wraps.
            float sweep = Mathf.Repeat(t * 0.35f, 1.4f) - 0.2f;
            float sx = r.x + sweep * r.width;
            var band = new Rect(sx, r.y + 2f, Mathf.Min(70f, r.width), r.height - 4f);
            if (band.xMax > r.x && band.x < r.xMax)
            {
                var clipped = new Rect(Mathf.Max(band.x, r.x), band.y,
                    Mathf.Min(band.xMax, r.xMax) - Mathf.Max(band.x, r.x), band.height);
                GUI.color = new Color(1f, 0.92f, 0.7f, 0.12f * pulse + 0.05f);
                GUI.DrawTexture(clipped, Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }

        private readonly struct ManualEntry
        {
            public readonly string Description;
            public readonly string Key;
            public readonly Action? Binding;

            public ManualEntry(string description, string key)
            {
                Description = description;
                Key = key;
                Binding = null;
            }

            public ManualEntry(string description, Action binding)
            {
                Description = description;
                Key = null;
                Binding = binding;
            }
        }

        private static readonly string[] ManualTabs = { "Camera", "Selection", "Orders", "Army layouts", "Battle" };
        private static readonly ManualEntry[][] ManualContents =
        {
            new[]
            {
                new ManualEntry("Pan across the battlefield", "W A S D  /  Arrow keys (Shift fast)"),
                new ManualEntry("Orbit camera / pan with mouse", "Middle drag  /  Shift+Middle drag"),
                new ManualEntry("Zoom in or out", "Mouse wheel"),
                new ManualEntry("Rotate the camera", "Q  /  E"),
                new ManualEntry("Tilt the camera up or down", "V  /  C"),
                new ManualEntry("Raise or lower the camera", "X  /  Z"),
                new ManualEntry("Toggle free camera mode", Action.ToggleFreeCam),
                new ManualEntry("Cinematic unit camera", Action.CinematicCam),
                new ManualEntry("Telescopic camera zoom", Action.TelescopicZoom),
                new ManualEntry("Jump to the latest battle event", Action.IntelligentZoom),
                new ManualEntry("Tactical map view", Action.ToggleTacticalMap),
                new ManualEntry("Save / recall camera bookmark", "Ctrl+F1–F4  /  F1–F4"),
            },
            new[]
            {
                new ManualEntry("Select a formation or draw a selection box", "Left click  /  Left drag"),
                new ManualEntry("Toggle a formation or add a selection box", "Shift + Left click  /  Drag"),
                new ManualEntry("Select all friendly formations", Action.SelectAll),
                new ManualEntry("Cycle through formations", Action.CycleSelection),
                new ManualEntry("Select the next friendly formation", Action.SelectNext),
                new ManualEntry("Select the previous friendly formation", Action.SelectPrev),
                new ManualEntry("Pan to the general", Action.PanToGeneral),
                new ManualEntry("Pan to the selected formation", Action.PanToUnit),
                new ManualEntry("Recall a group. Press twice to focus the camera.", "1–9"),
                new ManualEntry("Recall a group into the current selection", "Shift + 1–9"),
                new ManualEntry("Save the selection as a group", "Ctrl + 1–9"),
                new ManualEntry("Add the selection to a saved group", "Ctrl + Shift + 1–9"),
                new ManualEntry("Remove the selection from a saved group", "Ctrl + Alt + 1–9"),
            },
            new[]
            {
                new ManualEntry("Move to the ground point or attack an enemy", "Right click"),
                new ManualEntry("Rally routing formations to a point", "Right click"),
                new ManualEntry("Preview the destination", "Hold right mouse"),
                new ManualEntry("Set formation width and facing", "Right drag"),
                new ManualEntry("Turn selected formations right", Action.RotateRight),
                new ManualEntry("Turn selected formations left", Action.RotateLeft),
                new ManualEntry("Turn the selected group right", Action.GroupRotateRight),
                new ManualEntry("Turn the selected group left", Action.GroupRotateLeft),
                new ManualEntry("Change layout or number of files", "Formation panel"),
                new ManualEntry("Stop selected formations", Action.Halt),
                new ManualEntry("Cancel orders (halt)", Action.OrderCancel),
                new ManualEntry("About face (turn 180 degrees)", Action.AboutFace),
            },
            new[]
            {
                new ManualEntry("Deploy the selected army in a line", Action.ArmyFormation1),
                new ManualEntry("Deploy in a left echelon", Action.ArmyFormation2),
                new ManualEntry("Deploy in a right echelon", Action.ArmyFormation3),
                new ManualEntry("Deploy in a column", Action.ArmyFormation4),
                new ManualEntry("Deploy in a wedge", Action.ArmyFormation5),
                new ManualEntry("Deploy in two lines", Action.ArmyFormation6),
            },
            new[]
            {
                new ManualEntry("Begin battle, pause or resume", Action.BeginPause),
                new ManualEntry("Increase battle speed", Action.SpeedUp),
                new ManualEntry("Decrease battle speed", Action.SpeedDown),
                new ManualEntry("Restart the battle", Action.Restart),
                new ManualEntry("Cancel an order gesture or open pause", "Esc"),
            },
        };

        // Laconic ancient Roman stone-and-bronze button plate: subtle weathered stone grain
        // with a clean engraved gold border (no clutter or visual noise).
        private static Texture2D Bronze(float light)
            => MenuButtonTexture(new Color(0.095f + light * 0.12f, 0.088f + light * 0.09f,
                0.080f + light * 0.06f, 0.92f), false);

        private static Texture2D MenuButtonTexture(Color fill, bool primary = false)
        {
            const int w = 128, h = 32;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color goldEdge = primary
                ? new Color(0.84f, 0.68f, 0.36f, 1f)
                : new Color(0.68f, 0.56f, 0.34f, 1f);

            for (int y = 0; y < h; y++)
            {
                float fy = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float fx = x / (float)(w - 1);
                    float grad = (fy - 0.5f) * 0.09f;
                    float stone = Mathf.Sin(fx * 53f + fy * 17f) * 0.008f;
                    Color c = new Color(
                        Mathf.Clamp01(fill.r + grad + stone),
                        Mathf.Clamp01(fill.g + grad * 0.90f + stone),
                        Mathf.Clamp01(fill.b + grad * 0.80f + stone),
                        fill.a);

                    if (y == h - 1 || y == 0 || x == 0 || x == w - 1)
                        c = Color.Lerp(c, goldEdge, primary ? 0.72f : 0.45f);

                    texture.SetPixel(x, y, c);
                }
            }
            texture.Apply();
            return texture;
        }

        private static Texture2D MakeVignette()
        {
            int w = 256, h = 144;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1) - 0.5f) * 2f;
                    float ny = (y / (float)(h - 1) - 0.5f) * 2f;
                    float d = nx * nx + ny * ny;
                    float a = Mathf.Clamp01((d - 0.55f) / 0.75f) * 0.6f;
                    t.SetPixel(x, y, new Color(0.02f, 0.015f, 0.01f, a));
                }
            }
            t.Apply();
            return t;
        }

        private void OnDestroy()
        {
            if (_bronzeNormal != null) Destroy(_bronzeNormal);
            if (_bronzeHover != null) Destroy(_bronzeHover);
            if (_bronzePressed != null) Destroy(_bronzePressed);
            if (_vignette != null) Destroy(_vignette);
            if (_primaryTexture != null) Destroy(_primaryTexture);
            if (_primaryHover != null) Destroy(_primaryHover);
            if (_serif != null) Destroy(_serif);
        }
    }
}
