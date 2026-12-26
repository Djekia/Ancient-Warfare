using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    // Tactical command dock above the unit cards. Three tabs keep only the relevant controls on
    // screen: Unit Formation (seven direct layout selectors, files +/-, unit vs group facing),
    // Army Arrangement (six labelled army shapes, disabled until two or more units are selected)
    // and Groups (1-9 recall/add/store). A prominent HALT is visible on every tab, and the
    // selection summary always names the primary formation with its live strength.
    //
    // Presentation-only: reads sim/selection, every action goes through BattleBootstrap.
    // Geometry lives in TacticalDockLayout so the drawn rectangle and BlocksPointer can never
    // disagree, and the dock is placed above the *actual* card grid (which already reserves the
    // minimap column) instead of being computed from the full screen width.
    public sealed class FormationCommandView : MonoBehaviour
    {
        private BattleBootstrap _b;

        // Warm parchment/bronze dock palette.
        private static readonly Color PanelBg = new Color(0.145f, 0.115f, 0.080f, 0.96f);
        private static readonly Color PanelEdge = new Color(0.85f, 0.68f, 0.32f, 0.85f);
        private static readonly Color TextCream = new Color(0.94f, 0.89f, 0.78f);
        private static readonly Color MutedCream = new Color(0.74f, 0.66f, 0.52f);
        private static readonly Color Parchment = new Color(0.84f, 0.76f, 0.60f);
        private static readonly Color ParchmentHover = new Color(0.95f, 0.89f, 0.74f);
        private static readonly Color Ink = new Color(0.15f, 0.10f, 0.05f);
        private static readonly Color GoldAccent = new Color(0.90f, 0.72f, 0.34f);
        private static readonly Color BronzeDim = new Color(0.44f, 0.37f, 0.27f);
        private static readonly Color HaltFill = new Color(0.62f, 0.24f, 0.15f);
        private static readonly Color HaltHover = new Color(0.78f, 0.32f, 0.20f);

        private static readonly Layout[] LayoutOrder =
            { Layout.Line, Layout.Column, Layout.Square, Layout.Wedge, Layout.Loose,
              Layout.Phalanx, Layout.Testudo };

        private static readonly string[] LayoutLabels =
            { "Line", "Column", "Square", "Wedge", "Loose", "Phalanx", "Testudo" };

        private static readonly ArmyFormation[] ArmyKinds =
        {
            ArmyFormation.Line, ArmyFormation.EchelonLeft, ArmyFormation.EchelonRight,
            ArmyFormation.Column, ArmyFormation.Wedge, ArmyFormation.DoubleLine
        };

        private static readonly string[] ArmyLabels =
            { "Line", "Echelon L", "Echelon R", "Column", "Wedge", "Double Line" };

        private static readonly string[] TabLabels = { "Formation", "Army", "Groups" };

        private static readonly string[] TabHints =
        {
            "Pick a layout, set the number of files, or turn this unit or the whole line.",
            "Arrange the selected army as one shape. Needs two or more units.",
            "Click a group to recall it, Shift to add it, Ctrl to store the current selection."
        };

        private int _tab;                 // 0 = unit formation, 1 = army, 2 = groups
        private bool _collapsed;          // collapses dock to a single slim header strip
        private bool _interactive = true; // false while a modal panel owns the pointer

        // Cached IMGUI styles/textures (created once; no global skin edits).
        private GUIStyle _labelStyle, _tinyStyle, _valueStyle, _summaryStyle,
            _captionStyle, _hintStyle, _btn, _btnSmall, _btnActive, _tabOn, _tabOff, _halt,
            _tooltipStyle, _tooltipTitle;
        private int _hoverLayout = -1;
        private Texture2D _bgTex, _parchTex, _parchHoverTex, _goldTex, _dimTex, _haltTex, _haltHoverTex;

        // Cached GUIContents: labels and tooltips are stable, so OnGUI never rebuilds them.
        private GUIContent[] _tabContent, _layoutContent, _armyContent, _groupContent;
        private GUIContent _haltContent, _filesMinusContent, _filesPlusContent;
        private GUIContent _turnUnitLeftContent, _turnUnitRightContent,
            _turnGroupLeftContent, _turnGroupRightContent;
        private GUIContent _equipRamContent, _dropRamContent, _mountWallContent, _dismountWallContent;
        private int _facingStepKey = -1;
        private int _facingLocaleVersion = -1;
        private int _localeVersion = -1;

        // Cached strings: rebuilt only when the underlying values change.
        private string _summaryText = "";
        private int _sumSelected = -1, _sumPrimary = -2, _sumAlive = -1, _sumTotal = -1, _sumShape = -1;
        private int _groupSignature = int.MinValue;

        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        // ---- lifecycle ----------------------------------------------------------------

        private bool CanDraw()
        {
            if (_b == null || _b.Sim == null || _b.Sim.FormationSystem == null) return false;
            if (_b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd()) return false;
            return CountLiveSelected() > 0;
        }

        private void OnGUI()
        {
            if (!CanDraw()) return;
            EnsureStyles();
            if (_localeVersion != Loc.StyleVersion)
            {
                _localeVersion = Loc.StyleVersion;
                RefreshLocalizedContent();
            }
            Loc.ApplyFonts(_labelStyle, _tinyStyle, _valueStyle, _summaryStyle,
                _captionStyle, _hintStyle, _btn, _btnSmall, _btnActive, _tabOn, _tabOff, _halt,
                _tooltipStyle, _tooltipTitle);

            Color prevColor = GUI.color;
            int prevDepth = GUI.depth;
            bool prevEnabled = GUI.enabled;
            Matrix4x4 prevMatrix = GUI.matrix;
            _interactive = !_b.UiModalOpen;
            GUI.depth = 0;
            if (!_interactive) GUI.enabled = false; // draw-only under a modal, never interactive
            try
            {
                DrawPanel();
            }
            finally
            {
                GUI.matrix = prevMatrix;
                GUI.color = prevColor;
                GUI.depth = prevDepth;
                GUI.enabled = prevEnabled;
                _interactive = true;
            }
        }

        /// <summary>Whether this dock intercepts the given screen point (screen coords, Y from
        /// the bottom). Uses the same geometry as DrawPanel. While any modal panel is open the
        /// whole screen stays blocked, so the world can never be clicked behind it.</summary>
        public bool BlocksPointer(Vector2 screenPoint)
        {
            if (_b == null || _b.MenuVisible || _b.HudHidden || _b.Flow == null || _b.Flow.IsEnd()) return false;
            if (_b.Sim == null || _b.Sim.FormationSystem == null) return false;
            if (_b.UiModalOpen) return true;
            if (CountLiveSelected() == 0) return false;

            Rect panel = TacticalDockLayout.ComputeDock(Screen.width, Screen.height, CountLivingOwn(),
                BattleHudView.BarH, _collapsed);
            Vector2 gui = new Vector2(screenPoint.x, Screen.height - screenPoint.y);
            if (panel.Contains(gui)) return true;
            if (TryGetSiegeActionStripRect(panel, out Rect strip) && strip.Contains(gui)) return true;
            return false;
        }

        private bool HasMountableStructures()
        {
            var st = _b != null && _b.Sim != null && _b.Sim.Services != null ? _b.Sim.Services.Structures : null;
            if (st == null) return false;
            for (int i = 0; i < st.Count; i++)
                if (st.IsMountable(i)) return true;
            return false;
        }

        private bool TryGetSiegeActionStripRect(Rect panel, out Rect strip)
        {
            bool showWall = _b != null && _b.HasSelectedMissileFormation() && HasMountableStructures();
            bool showRam = _b != null && (_b.HasSelectedRamCrew() || (_b.HasSelectedInfantryFormation() && _b.HasAvailableFriendlyRam()));
            if (!showWall && !showRam) { strip = Rect.zero; return false; }
            int buttons = (showWall ? 1 : 0) + (showRam ? 1 : 0);
            float w = buttons * 108f + (buttons - 1) * 6f + 12f;
            float y = Mathf.Max(BattleHudView.BarH + 6f, panel.y - 32f);
            strip = new Rect(panel.xMax - w, y, w, 28f);
            return true;
        }

        // ---- panel --------------------------------------------------------------------

        private void DrawPanel()
        {
            if (_b.HudHidden) return;
            Rect panel = TacticalDockLayout.ComputeDock(Screen.width, Screen.height, CountLivingOwn(),
                BattleHudView.BarH, _collapsed);

            RomanTheme.Fill(panel, new Color(0.092f, 0.082f, 0.070f, 0.94f));
            RomanTheme.Frame(panel, 1.5f);
            GUI.color = Color.white;

            int selected = CountLiveSelected();
            int primary = PrimarySelected();
            FormationData planned = primary >= 0 ? _b.PlannedFormation(primary) : null;

            // Tabs: clicking a tab while collapsed also expands the dock.
            for (int i = 0; i < TabLabels.Length; i++)
            {
                Rect r = TacticalDockLayout.TabRect(panel, i);
                bool active = !_collapsed && _tab == i;
                if (GUI.Button(r, _tabContent[i], active ? _tabOn : _tabOff))
                {
                    _tab = i;
                    _collapsed = false;
                }
            }

            // Inline compact selection badge in the header strip (never overlapped by siege buttons!).
            if (TacticalDockLayout.HasSummary(panel))
                GUI.Label(TacticalDockLayout.SummaryRect(panel), Summary(selected, primary, planned),
                    _summaryStyle);

            Rect halt = TacticalDockLayout.HaltRect(panel);
            if (GUI.Button(halt, _haltContent, _halt)) _b.OrderHalt();

            // Non-overlapping floating Rome II Siege Action Strip directly above the dock's right edge.
            // Both Wall/Tower AND Battering Ram controls can appear together for mixed selections!
            if (TryGetSiegeActionStripRect(panel, out Rect strip))
            {
                RomanTheme.Fill(strip, new Color(0.10f, 0.085f, 0.068f, 0.94f));
                RomanTheme.Frame(strip, 1f);
                GUI.color = Color.white;
                float bx = strip.x + 6f;
                if (_b.HasSelectedRamCrew() || (_b.HasSelectedInfantryFormation() && _b.HasAvailableFriendlyRam()))
                {
                    bool crewed = _b.HasSelectedRamCrew();
                    var ramBtn = new Rect(bx, strip.y + 2f, 108f, 24f);
                    if (_equipRamContent == null)
                    {
                        _equipRamContent = new GUIContent(Loc.T("Equip Ram"), Loc.T("Crew or drop a siege battering ram to break city gates"));
                        _dropRamContent = new GUIContent(Loc.T("Drop Ram"), Loc.T("Crew or drop a siege battering ram to break city gates"));
                    }
                    if (GUI.Button(ramBtn, crewed ? _dropRamContent : _equipRamContent,
                        crewed ? _btnActive : _btnSmall))
                    {
                        if (crewed) _b.OrderDropRam();
                        else _b.OrderEquipNearestRam();
                    }
                    bx += 114f;
                }
                if (_b.HasSelectedMissileFormation() && HasMountableStructures())
                {
                    bool mounted = _b.HasSelectedMountedFormation();
                    var wallBtn = new Rect(bx, strip.y + 2f, 108f, 24f);
                    if (_mountWallContent == null)
                    {
                        _mountWallContent = new GUIContent(Loc.T("Wall/Tower"), Loc.T("Mount or dismount archers on walls and watchtowers"));
                        _dismountWallContent = new GUIContent(Loc.T("Return"), Loc.T("Mount or dismount archers on walls and watchtowers"));
                    }
                    if (GUI.Button(wallBtn, mounted ? _dismountWallContent : _mountWallContent,
                        mounted ? _btnActive : _btnSmall))
                    {
                        if (mounted) _b.OrderDismountWall();
                        else _b.OrderMountNearestWall();
                    }
                }
            }

            Rect toggle = TacticalDockLayout.CollapseRect(panel);
            if (GUI.Button(toggle, _collapsed ? "\u25b4" : "\u25be", _tabOff))
                _collapsed = !_collapsed;

            if (_collapsed) return;

            switch (_tab)
            {
                case 1: DrawArmyTab(panel, selected); break;
                case 2: DrawGroupsTab(panel); break;
                default: DrawUnitTab(panel, planned); break;
            }
        }

        // ---- tab 0: unit formation ------------------------------------------------------

        private void DrawUnitTab(Rect panel, FormationData planned)
        {
            Layout current = planned != null ? planned.Layout : Layout.Line;
            int files = planned != null ? planned.Files : 10;
            int maxFiles = planned != null ? Mathf.Max(1, planned.MemberCount) : 1;

            Rect rowA = TacticalDockLayout.ContentRow(panel, 0);
            GUI.Label(new Rect(rowA.x, rowA.y + 4f, 44f, 16f), Loc.T("FORM"), _tinyStyle);
            _hoverLayout = -1;
            for (int i = 0; i < LayoutOrder.Length; i++)
            {
                bool active = LayoutOrder[i] == current;
                Rect button = TacticalDockLayout.LayoutButtonRect(panel, i);
                if (GUI.Button(button, _layoutContent[i], active ? _btnActive : _btn))
                    _b.SetSelectionLayout(LayoutOrder[i], files);
                if (button.Contains(Event.current.mousePosition)) _hoverLayout = (int)LayoutOrder[i];
            }

            Rect rowB = TacticalDockLayout.ContentRow(panel, 1);
            GUI.Label(new Rect(rowB.x, rowB.y + 4f, 38f, 16f), Loc.T("FILES"), _tinyStyle);

            GUI.enabled = _interactive && files > 1;
            if (GUI.Button(TacticalDockLayout.FilesMinusRect(panel), _filesMinusContent, _btnSmall))
                _b.SetSelectionLayout(current, files - 1);
            GUI.enabled = _interactive;

            GUI.Label(TacticalDockLayout.FilesValueRect(panel), files.ToString(), _valueStyle);

            GUI.enabled = _interactive && files < maxFiles;
            if (GUI.Button(TacticalDockLayout.FilesPlusRect(panel), _filesPlusContent, _btnSmall))
                _b.SetSelectionLayout(current, files + 1);
            GUI.enabled = _interactive;

            // Compact layout-aware readout (never clips).
            if (TacticalDockLayout.HasReadout(panel) && planned != null)
            {
                int front = FormationLayout.EffectiveFiles(current, planned.MemberCount, files);
                int ranks = Mathf.Max(1, Mathf.CeilToInt(planned.MemberCount / (float)front));
                GUI.Label(TacticalDockLayout.FilesReadoutRect(panel),
                    front + "\u00d7" + ranks + " (" + planned.MemberCount + ")", _labelStyle);
            }

            EnsureFacingContent();
            float step = GameSettings.GroupRotateRadians;
            string deg = GameSettings.GroupRotateStep + "\u00b0";

            GUI.Label(TacticalDockLayout.TurnUnitLabelRect(panel), Loc.T("TURN"), _tinyStyle);
            if (GUI.Button(TacticalDockLayout.TurnUnitLeftRect(panel), _turnUnitLeftContent, _btnSmall))
                _b.RotateSelection(-step, false);
            if (GUI.Button(TacticalDockLayout.TurnUnitRightRect(panel), _turnUnitRightContent, _btnSmall))
                _b.RotateSelection(step, false);

            GUI.Label(TacticalDockLayout.TurnGroupLabelRect(panel), Loc.T("GROUP"), _tinyStyle);
            if (GUI.Button(TacticalDockLayout.TurnGroupLeftRect(panel), _turnGroupLeftContent, _btnSmall))
                _b.RotateSelection(-step, true);
            if (GUI.Button(TacticalDockLayout.TurnGroupRightRect(panel), _turnGroupRightContent, _btnSmall))
                _b.RotateSelection(step, true);

            GUI.Label(TacticalDockLayout.TurnDegreesRect(panel), deg, _valueStyle);

            if (_hoverLayout >= 0) DrawDrillTooltip((Layout)_hoverLayout);
        }

        // ---- tab 1: army arrangement ----------------------------------------------------

        private void DrawArmyTab(Rect panel, int selected)
        {
            bool available = ArmyArrangementEnabled(selected);

            Rect rowA = TacticalDockLayout.ContentRow(panel, 0);
            GUI.Label(new Rect(rowA.x, rowA.y + 6f, 52f, 16f), Loc.T("SHAPE"), _tinyStyle);
            for (int i = 0; i < ArmyKinds.Length; i++)
            {
                GUI.enabled = _interactive && available;
                if (GUI.Button(TacticalDockLayout.ArmyButtonRect(panel, i), _armyContent[i], _btn))
                    _b.ApplyArmyFormation(ArmyKinds[i]);
                GUI.enabled = _interactive;
            }

            Rect rowB = TacticalDockLayout.ContentRow(panel, 1);
            GUI.Label(rowB, available
                    ? Loc.F("{0} units selected \u00b7 each keeps its own layout and files", selected)
                    : Loc.T("Army arrangement needs two or more units selected"),
                available ? _labelStyle : _hintStyle);
        }

        // ---- tab 2: control groups -------------------------------------------------------

        private void DrawGroupsTab(Rect panel)
        {
            RefreshGroupLabels();
            for (int g = 1; g <= 9; g++)
            {
                if (GUI.Button(TacticalDockLayout.GroupButtonRect(panel, g - 1),
                        _groupContent[g - 1], _btn))
                    ApplyGroupAction(g, ShiftHeld(), CtrlHeld());
            }

            Rect rowB = TacticalDockLayout.ContentRow(panel, 1);
            GUI.Label(rowB, Loc.T("Click recall \u00b7 Shift add to selection \u00b7 Ctrl store selection"),
                _hintStyle);
        }

        /// <summary>Group button dispatch: Ctrl stores, Shift adds to the selection, a plain
        /// click replaces it. Uses the existing bootstrap control-group API.</summary>
        internal void ApplyGroupAction(int group, bool additive, bool store)
        {
            if (_b == null || group < 1 || group > 9) return;
            if (store) _b.AssignControlGroup(group);
            else _b.RecallControlGroup(group, additive);
        }

        /// <summary>Army shapes need at least two formations; single selection stays disabled.</summary>
        public static bool ArmyArrangementEnabled(int selectedCount) => selectedCount > 1;

        private static bool ShiftHeld()
            => Event.current != null && (Event.current.modifiers & EventModifiers.Shift) != 0;

        private static bool CtrlHeld()
            => Event.current != null && (Event.current.modifiers & EventModifiers.Control) != 0;

        // ---- cached strings ---------------------------------------------------------------

        private string Summary(int selected, int primary, FormationData planned)
        {
            int alive = primary >= 0 ? _b.Sim.AliveCount(primary) : 0;
            int total = planned != null ? planned.MemberCount : 0;
            int shape = planned != null ? (int)planned.Layout * 1000 + planned.Files : -1;
            if (selected == _sumSelected && primary == _sumPrimary && alive == _sumAlive
                && total == _sumTotal && shape == _sumShape)
                return _summaryText;

            _sumSelected = selected;
            _sumPrimary = primary;
            _sumAlive = alive;
            _sumTotal = total;
            _sumShape = shape;

            var sb = new System.Text.StringBuilder(64);
            if (selected > 1) sb.Append(selected).Append(" \u00b7 ");
            if (primary >= 0)
            {
                sb.Append(UnitName(primary)).Append(' ').Append(alive).Append('/').Append(total);
            }
            _summaryText = sb.ToString();
            return _summaryText;
        }

        private string UnitName(int fid)
        {
            var defs = _b.Sim.FormationDefs;
            if (defs != null && fid >= 0 && fid < defs.Count && defs[fid] != null)
            {
                string name = defs[fid].UnitName;
                if (!string.IsNullOrEmpty(name))
                {
                    name = Loc.T(name);
                    return name.Length > 18 ? name.Substring(0, 18) : name;
                }
            }
            return Loc.T("Unit ") + fid;
        }

        private void RefreshGroupLabels()
        {
            int signature = 17;
            for (int g = 1; g <= 9; g++)
            {
                var group = _b.ControlGroup(g);
                int count = group != null ? group.Count : 0;
                signature = signature * 31 + count;
                if (count > 0) signature = signature * 31 + group[0] + group[count - 1];
            }
            if (signature == _groupSignature) return;
            _groupSignature = signature;

            for (int g = 1; g <= 9; g++)
            {
                var group = _b.ControlGroup(g);
                int count = group != null ? group.Count : 0;
                _groupContent[g - 1].text = count > 0 ? g + " \u00b7 " + count : g.ToString();
            }
        }

        // Facing tooltips quote the configured rotate step, so they refresh when Settings changes
        // it or when Settings changes the language.
        private void EnsureFacingContent()
        {
            if (_facingStepKey == GameSettings.GroupRotateStep
                && _facingLocaleVersion == Loc.StyleVersion) return;
            _facingStepKey = GameSettings.GroupRotateStep;
            _facingLocaleVersion = Loc.StyleVersion;
            string deg = GameSettings.GroupRotateStep + "\u00b0";
            _turnUnitLeftContent = new GUIContent("\u2190",
                Loc.F("Turn each unit {0} left, in place", deg));
            _turnUnitRightContent = new GUIContent("\u2192",
                Loc.F("Turn each unit {0} right, in place", deg));
            _turnGroupLeftContent = new GUIContent("\u2190",
                Loc.F("Pivot the whole line {0} left around its centre", deg));
            _turnGroupRightContent = new GUIContent("\u2192",
                Loc.F("Pivot the whole line {0} right around its centre", deg));
        }

        // ---- selection helpers ----------------------------------------------------------

        private int CountLivingOwn()
        {
            if (_b.Sim == null || _b.Sim.FormationSystem == null) return 0;
            var fs = _b.Sim.FormationSystem.Formations;
            if (fs == null || fs.Count == 0) return 0;
            int count = 0;
            for (int i = 0; i < fs.Count; i++)
                if (fs[i] != null && _b.IsPlayerTeam(fs[i].Team) && _b.Sim.AliveCount(fs[i].Id) > 0) count++;
            return count;
        }

        private int CountLiveSelected()
        {
            if (_b.Sim == null) return 0;
            var sel = _b.SelectedFormations;
            int count = 0;
            for (int i = 0; i < sel.Count; i++)
                if (IsLiveOwn(sel[i])) count++;
            return count;
        }

        private bool IsLiveOwn(int fid)
        {
            if (_b.Sim == null || _b.Sim.FormationSystem == null) return false;
            var fs = _b.Sim.FormationSystem.Formations;
            if (fs == null) return false;
            return fid >= 0 && fid < fs.Count && fs[fid] != null && _b.IsPlayerTeam(fs[fid].Team)
                   && _b.Sim.AliveCount(fid) > 0;
        }

        private int PrimarySelected()
        {
            if (IsLiveOwn(_b.SelectedFormation)) return _b.SelectedFormation;
            var sel = _b.SelectedFormations;
            for (int i = 0; i < sel.Count; i++)
                if (IsLiveOwn(sel[i])) return sel[i];
            return -1;
        }

        // ---- styles ---------------------------------------------------------------------

        private void EnsureStyles()
        {
            if (_btn != null) return;

            _bgTex = SolidTexture(PanelBg);
            _parchTex = SolidTexture(Parchment);
            _parchHoverTex = SolidTexture(ParchmentHover);
            _goldTex = SolidTexture(GoldAccent);
            _dimTex = SolidTexture(BronzeDim);
            _haltTex = SolidTexture(HaltFill);
            _haltHoverTex = SolidTexture(HaltHover);

            // Labels/tooltips are cached, but refreshed when the language changes.
            _tabContent = new GUIContent[TabLabels.Length];
            _layoutContent = new GUIContent[LayoutLabels.Length];
            _armyContent = new GUIContent[ArmyLabels.Length];
            _groupContent = new GUIContent[9];
            RefreshLocalizedContent();

            _labelStyle = new GUIStyle
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                normal = { textColor = TextCream },
            };

            _tinyStyle = new GUIStyle
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                normal = { textColor = MutedCream },
            };

            _valueStyle = new GUIStyle
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = GoldAccent },
            };

            _summaryStyle = new GUIStyle
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                normal = { textColor = TextCream },
            };

            _captionStyle = new GUIStyle
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                normal = { textColor = MutedCream },
            };

            _tooltipTitle = new GUIStyle
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                normal = { textColor = GoldAccent },
            };

            _tooltipStyle = new GUIStyle
            {
                fontSize = 11,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                normal = { textColor = TextCream },
            };

            _hintStyle = new GUIStyle
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                normal = { textColor = MutedCream },
            };

            _btn = ParchmentButton(11);
            _btnSmall = ParchmentButton(13);
            _btnActive = new GUIStyle(_btn);
            _btnActive.normal.background = _goldTex;
            _btnActive.hover.background = _goldTex;
            _btnActive.active.background = _goldTex;
            _btnActive.normal.textColor = Ink;

            _tabOn = ParchmentButton(11);
            _tabOn.normal.background = _goldTex;
            _tabOn.hover.background = _goldTex;
            _tabOn.active.background = _goldTex;

            _tabOff = ParchmentButton(11);
            _tabOff.normal.background = _dimTex;
            _tabOff.hover.background = _parchHoverTex;
            _tabOff.active.background = _parchHoverTex;
            _tabOff.normal.textColor = TextCream;

            _halt = ParchmentButton(11);
            _halt.normal.background = _haltTex;
            _halt.hover.background = _haltHoverTex;
            _halt.active.background = _haltHoverTex;
            _halt.normal.textColor = TextCream;
            _halt.hover.textColor = Color.white;
        }

        // Rebuild only the cached text when the locale changes. Styles/textures stay alive so
        // switching languages never leaks a second set of IMGUI resources.
        private void RefreshLocalizedContent()
        {
            for (int i = 0; i < TabLabels.Length; i++)
                _tabContent[i] = new GUIContent(Loc.T(TabLabels[i]), Loc.T(TabHints[i]));

            for (int i = 0; i < LayoutLabels.Length; i++)
            {
                string label = Loc.T(LayoutLabels[i]);
                // v1.8: the tooltip now states the real combat trade-off, so the player can see
                // that Testudo is missile cover and Square is an anti-charge hedgehog.
                string drill = Loc.T(FormationTactics.DrillDescription((Layout)i));
                _layoutContent[i] = new GUIContent(label,
                    Loc.F("Set the selection to {0} formation", label) + "\n" + drill);
            }

            for (int i = 0; i < ArmyLabels.Length; i++)
            {
                string label = Loc.T(ArmyLabels[i]);
                _armyContent[i] = new GUIContent(label,
                    Loc.F("Arrange the selected army as {0}", label));
            }

            for (int g = 1; g <= 9; g++)
                _groupContent[g - 1] = new GUIContent(g.ToString(),
                    Loc.F("Group {0}: click to recall · Shift to add · Ctrl to store", g));

            _haltContent = new GUIContent(Loc.T("HALT"),
                Loc.T("Stop every selected unit where it stands"));
            _filesMinusContent = new GUIContent("-",
                Loc.T("One file fewer (a narrower front)"));
            _filesPlusContent = new GUIContent("+",
                Loc.T("One file more (a wider front)"));
            _equipRamContent = null;
            _dropRamContent = null;
            _mountWallContent = null;
            _dismountWallContent = null;

            _groupSignature = int.MinValue;
            _sumSelected = -1;
            _sumPrimary = -2;
            _sumAlive = -1;
            _sumTotal = -1;
            _sumShape = -1;
            EnsureFacingContent();
        }

        // Hover detail for a drill button: what the drill actually multiplies, not just prose.
        private void DrawDrillTooltip(Layout layout)
        {
            Vector2 mouse = Event.current.mousePosition;
            const float w = 340f, h = 96f;
            float x = Mathf.Clamp(mouse.x + 16f, 4f, Screen.width - w - 4f);
            float y = Mathf.Clamp(mouse.y - h - 14f, 4f, Screen.height - h - 4f);
            var rect = new Rect(x, y, w, h);

            GUI.color = new Color(0.08f, 0.065f, 0.05f, 0.97f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.75f);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, 1f, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(rect.x + 9f, rect.y + 4f, w - 18f, 16f),
                Loc.T(LayoutLabels[(int)layout]), _tooltipTitle);
            GUI.Label(new Rect(rect.x + 9f, rect.y + 21f, w - 18f, 26f),
                Loc.T(FormationTactics.DrillDescription(layout)), _tooltipStyle);
            GUI.Label(new Rect(rect.x + 9f, rect.y + 48f, w - 18f, h - 52f),
                FormationTactics.DrillModifierLines(layout), _tooltipStyle);
        }

        private GUIStyle ParchmentButton(int fontSize)
        {
            var style = new GUIStyle
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip,
                border = new RectOffset(2, 2, 2, 2),
            };
            style.normal.background = _parchTex;
            style.normal.textColor = Ink;
            style.hover.background = _parchHoverTex;
            style.hover.textColor = Ink;
            style.active.background = _parchHoverTex;
            style.active.textColor = Ink;
            style.focused.background = _parchTex;
            style.focused.textColor = Ink;
            return style;
        }

        private void OnDestroy()
        {
            if (_bgTex != null) Destroy(_bgTex);
            if (_parchTex != null) Destroy(_parchTex);
            if (_parchHoverTex != null) Destroy(_parchHoverTex);
            if (_goldTex != null) Destroy(_goldTex);
            if (_dimTex != null) Destroy(_dimTex);
            if (_haltTex != null) Destroy(_haltTex);
            if (_haltHoverTex != null) Destroy(_haltHoverTex);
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

    // Pure, resolution-driven geometry for the command dock. Drawing, pointer blocking and the
    // PlayMode layout checks all call these functions, so the blocked rectangle always equals the
    // drawn one. The dock is placed above the card grid's real top edge (UnitCardsView reserves
    // the minimap column) and is width-limited to the space left of the detail panel, so it can
    // never cover cards, the detail panel or the minimap.
    public static class TacticalDockLayout
    {
        public const int Height = 92;
        public const int CollapsedHeight = 32;
        public const int MinHeight = 84;
        public const int PreferredWidth = 580;
        public const int Gap = 5;
        public const int LeftMargin = 8;
        public const int TabWidth = 82;
        public const int TabGap = 4;
        public const int HaltWidth = 56;
        public const int CollapseWidth = 24;
        public const int RowHeight = 24;

        private const float LabelColumn = 44f;
        private const float ButtonGap = 3f;
        private const float ReadoutMinWidth = 480f;

        public static Rect Compute(int screenWidth, int screenHeight, int livingOwn, float topBarHeight)
            => ComputeDock(screenWidth, screenHeight, livingOwn, topBarHeight, false);

        public static Rect ComputeDock(int screenWidth, int screenHeight, int livingOwn, float topBarHeight,
            bool collapsed)
        {
            float gridTop = livingOwn > 0
                ? UnitCardsView.ComputeCardGridRect(screenWidth, screenHeight, livingOwn).y
                : screenHeight - UnitCardsView.BottomMargin - UnitCardsView.CardH;
            if (gridTop <= 0f) gridTop = screenHeight - UnitCardsView.BottomMargin - UnitCardsView.CardH;

            // Reserve the minimap column (and the detail panel stacked above it) on the right.
            Rect detail = UnitCardsView.ComputeDetailRect(screenWidth, screenHeight);
            float rightLimit = detail.x - 8f;
            float width = Mathf.Clamp(rightLimit - LeftMargin, 240f, PreferredWidth);
            float x = LeftMargin + Mathf.Max(0f, (rightLimit - LeftMargin - width) * 0.5f);

            int targetH = collapsed ? CollapsedHeight : Height;
            float y = gridTop - Gap - targetH;
            float minY = topBarHeight + 6f;
            if (y < minY) y = minY; // never slide under the top bar
            float h = Mathf.Min(targetH, gridTop - Gap - y);
            if (!collapsed && h < MinHeight) h = MinHeight;
            return new Rect(x, y, width, h);
        }

        public static bool HasSummary(Rect panel) => panel.width >= 430f;
        public static bool HasCaption(Rect panel) => false;
        public static bool HasReadout(Rect panel) => panel.width >= ReadoutMinWidth;

        public static Rect TabRect(Rect panel, int index)
            => new Rect(panel.x + 8f + index * (TabWidth + TabGap), panel.y + 4f, TabWidth, RowHeight);

        public static Rect CollapseRect(Rect panel)
            => new Rect(panel.xMax - 8f - CollapseWidth, panel.y + 4f, CollapseWidth, RowHeight);

        public static Rect HaltRect(Rect panel)
            => new Rect(panel.xMax - 8f - CollapseWidth - 4f - HaltWidth, panel.y + 4f, HaltWidth, RowHeight);

        public static Rect SummaryRect(Rect panel)
        {
            float x = panel.x + 8f + 3f * (TabWidth + TabGap) + 6f;
            float maxX = HaltRect(panel).x - 6f;
            return new Rect(x, panel.y + 4f, Mathf.Max(0f, maxX - x), RowHeight);
        }

        public static Rect CaptionRect(Rect panel)
            => new Rect(panel.x + 8f, panel.yMax - 4f, panel.width - 16f, 0f);

        // Content rows: compact 2-row stack beneath the 32px header.
        public static Rect ContentRow(Rect panel, int row)
        {
            float bottom = panel.yMax - 5f;
            float y = bottom - RowHeight - (1 - row) * (RowHeight + 4f);
            return new Rect(panel.x + 8f, y, panel.width - 16f, RowHeight);
        }

        public static Rect LayoutButtonRect(Rect panel, int index)
        {
            Rect row = ContentRow(panel, 0);
            float w = Mathf.Clamp((row.width - LabelColumn - 6f * ButtonGap) / 7f, 44f, 76f);
            return new Rect(row.x + LabelColumn + index * (w + ButtonGap), row.y, w, RowHeight);
        }

        public static Rect ArmyButtonRect(Rect panel, int index)
        {
            Rect row = ContentRow(panel, 0);
            float w = Mathf.Clamp((row.width - LabelColumn - 5f * ButtonGap) / 6f, 56f, 88f);
            return new Rect(row.x + LabelColumn + index * (w + ButtonGap), row.y, w, RowHeight);
        }

        public static Rect GroupButtonRect(Rect panel, int index)
        {
            Rect row = ContentRow(panel, 0);
            float w = Mathf.Clamp((row.width - 8f * 4f) / 9f, 34f, 60f);
            return new Rect(row.x + index * (w + 4f), row.y, w, RowHeight);
        }

        // Compact Files + Facing row.
        public static Rect FilesMinusRect(Rect panel) => RowB(panel, 40f, 24f);
        public static Rect FilesValueRect(Rect panel) => RowB(panel, 66f, 26f);
        public static Rect FilesPlusRect(Rect panel) => RowB(panel, 94f, 24f);
        public static Rect FilesReadoutRect(Rect panel) => RowB(panel, 124f, 84f);

        public static Rect TurnUnitLabelRect(Rect panel) => RowB(panel, FacingX(panel), 38f);
        public static Rect TurnUnitLeftRect(Rect panel) => RowB(panel, FacingX(panel) + 40f, 24f);
        public static Rect TurnUnitRightRect(Rect panel) => RowB(panel, FacingX(panel) + 67f, 24f);
        public static Rect TurnGroupLabelRect(Rect panel) => RowB(panel, FacingX(panel) + 100f, 44f);
        public static Rect TurnGroupLeftRect(Rect panel) => RowB(panel, FacingX(panel) + 146f, 24f);
        public static Rect TurnGroupRightRect(Rect panel) => RowB(panel, FacingX(panel) + 173f, 24f);
        public static Rect TurnDegreesRect(Rect panel) => RowB(panel, FacingX(panel) + 201f, 34f);

        private static float FacingX(Rect panel) => HasReadout(panel) ? 218f : 126f;

        private static Rect RowB(Rect panel, float offset, float width)
        {
            Rect row = ContentRow(panel, 1);
            return new Rect(row.x + offset, row.y, width, RowHeight);
        }
    }
}
