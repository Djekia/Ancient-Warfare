using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Tactical input: left-drag box selection (>=6px), left-click select with shift toggle,
    // double-click (<=0.35s on the same own formation) selects every living friendly formation
    // of the same UnitDefinition, and right-drag move/frontage gesture with a live ghost preview.
    // Plain right-click on an enemy orders a group attack. Keyboard: Space begin/pause, Tab cycle
    // (also focuses the camera), H halt, F5 restart, [ / ] speed, Ctrl+1..9 save control groups,
    // 1..9 recall (double-tap focus), Shift+1..9 recall-add, Ctrl+Shift+1..9 add to group,
    // Ctrl+Alt+1..9 remove from group, Ctrl+A select all, R/Shift+R turn in place,
    // Ctrl+R/Ctrl+Shift+R rigid group rotate, Alt+1..6 army formations,
    // Rome II additions: . / ,  step through friendlies, Backspace cancels orders, J about
    // face, Home/End pan to the general/selection, N jumps to the latest battle event and
    // the tactical map view uses its rebindable key.
    // Esc cancels an active gesture first, otherwise toggles the pause menu.
    public class SimpleBattleInput : MonoBehaviour
    {
        private BattleBootstrap _game;

        private const float SelectPixelThreshold = 6f;
        private const float MinWorldLength = 0.5f;
        private const float DoubleTapSeconds = 0.35f;

        private bool _lmbDown;
        private Vector3 _lmbDownScreen;
        private bool _lmbDragging;

        private int _lastClickFid = -1;
        private float _lastClickTime = -999f;

        private bool _rmbDown;
        private Vector3 _rmbDownScreen;
        private Vector3 _rmbStartWorld;
        private bool _rmbDragging;
        private bool _rmbValidGround;

        private readonly float[] _lastRecallTap = new float[10];
        private readonly int[] _lastRecallNumber = new int[10];

        private void Awake() => _game = GetComponent<BattleBootstrap>();
        private void OnEnable()
        {
            if (_game == null) return;
            _game.OnBattleChanged += CancelGestures;
            // Gesture cancellation has the highest Escape priority: an active gesture consumes
            // Escape first, otherwise the pause menu toggles.
            _game.RegisterEscapeHandler(this, BattleBootstrap.EscapePriorityGesture, HandleEscape);
        }
        private void OnDisable()
        {
            if (_game != null)
            {
                _game.OnBattleChanged -= CancelGestures;
                _game.UnregisterEscapeHandler(this);
                CancelGestures();
            }
        }

        private bool HandleEscape()
        {
            if (!_lmbDown && !_rmbDown && !_game.FormationGestureActive) return false;
            CancelGestures();
            return true;
        }

        private void Update()
        {
            if (_game == null || _game.Sim == null) return;
            if (_game.MenuVisible || _game.Flow == null || _game.Flow.IsEnd()) { CancelGestures(); return; }
            if (!Application.isFocused) { CancelGestures(); return; }

            // Single Escape boundary. Resolving before any mouse/hotkey work makes the result
            // independent of Update ordering, and Escape never also clears the selection.
            _game.HandleEscapeOnce();
            if (_game.EscapeConsumedThisFrame || _game.UiModalOpen) { CancelGestures(); return; }

            bool overUi = _game.BlocksWorldInput != null && _game.BlocksWorldInput(Input.mousePosition);

            HandleLeftButton(overUi);
            HandleRightButton(overUi);
            // A live mouse gesture owns the pointer; applying a hotkey mid-gesture can restart the
            // battle, change selection, or move the camera before the mouse-up commits its order.
            if (!_lmbDown && !_rmbDown) HandleHotkeys();

            _game.FormationGestureActive = _lmbDown || _rmbDown;
        }

        // ---- Left button: click select / drag box ----

        private void HandleLeftButton(bool overUi)
        {
            if (_rmbDown) return; // right gesture owns the pointer

            if (Input.GetMouseButtonDown(0))
            {
                if (overUi) return; // UI-blocked start ignored
                _lmbDown = true;
                _lmbDownScreen = Input.mousePosition;
                _lmbDragging = false;
            }

            if (_lmbDown && Input.GetMouseButton(0))
            {
                if (!_lmbDragging && (Input.mousePosition - _lmbDownScreen).magnitude >= SelectPixelThreshold)
                    _lmbDragging = true;
            }

            if (Input.GetMouseButtonUp(0))
            {
                if (!_lmbDown) return;
                if (_lmbDragging)
                {
                    if (!overUi) CommitBoxSelection(_lmbDownScreen, Input.mousePosition, ShiftHeld());
                }
                else
                {
                    if (!overUi) ClickSelect();
                }
                _lmbDown = false;
                _lmbDragging = false;
            }
        }

        private void ClickSelect()
        {
            if (!_game.RaycastGround(Input.mousePosition, out Vector3 world)) return;
            int fid = _game.FormationAtWorld(world);
            // Left-clicking a crewed friendly battering ram selects its pushing crew directly.
            if (fid < 0 && _game.Sim != null && _game.Sim.Siege != null)
            {
                int rid = _game.RamAtWorld(world, onlyUncrewed: false);
                if (rid >= 0 && rid < _game.Sim.Siege.Rams.Count)
                {
                    int crew = _game.Sim.Siege.Rams[rid].CrewFormationId;
                    if (crew >= 0 && _game.Sim.AliveCount(crew) > 0) fid = crew;
                }
            }
            if (fid < 0)
            {
                if (!ShiftHeld()) { _lastClickFid = -1; _game.SelectFormation(-1); }
                return;
            }

            if (ShiftHeld())
            {
                _lastClickFid = -1;
                var ids = new List<int>(_game.SelectedFormations);
                if (ids.Contains(fid)) ids.Remove(fid);
                else ids.Add(fid);
                ids.Sort();
                _game.SelectFormations(ids, false);
                return;
            }

            // Double-click on the same own formation: select every living friendly formation
            // built from the same UnitDefinition reference (RTW "select all of type").
            float now = Time.unscaledTime;
            bool doubleClick = _lastClickFid == fid && now - _lastClickTime <= DoubleTapSeconds;
            _lastClickTime = now;
            _lastClickFid = fid;
            if (doubleClick && SelectAllOfSameType(fid)) return;

            _game.SelectFormation(fid);
        }

        private bool SelectAllOfSameType(int fid)
        {
            var sim = _game.Sim;
            var forms = sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count || fid >= sim.FormationDefs.Count) return false;
            if (!_game.IsPlayerTeam(forms[fid].Team)) return false;
            var def = sim.FormationDefs[fid];
            if (def == null) return false;

            var ids = new List<int>();
            for (int i = 0; i < forms.Count; i++)
            {
                if (!_game.IsPlayerTeam(forms[i].Team)) continue;
                if (i >= sim.FormationDefs.Count || !ReferenceEquals(sim.FormationDefs[i], def)) continue;
                if (sim.AliveCount(i) <= 0) continue;
                ids.Add(i);
            }
            if (ids.Count == 0) return false;
            _game.SelectFormations(ids, false);
            return true;
        }

        private void CommitBoxSelection(Vector3 start, Vector3 end, bool additive)
        {
            Rect rect = ScreenRect(start, end);
            // Shift+box is add-only: even an empty/accidental box never clears the selection.
            if (rect.width < 1f && rect.height < 1f) { if (!additive) _game.SelectFormation(-1); return; }

            var ids = new List<int>();
            var forms = _game.Sim.FormationSystem.Formations;
            for (int fid = 0; fid < forms.Count; fid++)
            {
                if (!_game.IsPlayerTeam(forms[fid].Team)) continue;
                if (_game.Sim.AliveCount(fid) <= 0) continue;
                if (FormationHasSoldierInRect(fid, rect)) ids.Add(fid);
            }

            if (!additive && ids.Count == 0) { _game.SelectFormation(-1); return; }
            _game.SelectFormations(ids, additive);
        }

        private bool FormationHasSoldierInRect(int fid, Rect rect)
        {
            var sim = _game.Sim;
            FormationData f = sim.FormationSystem.Formations[fid];
            var cam = _game.Camera != null ? _game.Camera.GetComponent<Camera>() : Camera.main;
            if (cam == null) return false;

            for (int s = 0; s < f.MemberCount; s++)
            {
                int i = f.MemberStart + s;
                if (i < 0 || i >= sim.Soldiers.Count) continue;
                if (sim.Soldiers.States[i] == (int)SoldierState.Dead) continue;
                Vector3 sp = cam.WorldToScreenPoint(sim.Soldiers.Positions[i]);
                if (sp.z <= 0f) continue; // behind the camera
                if (rect.Contains(new Vector2(sp.x, sp.y), true)) return true;
            }
            return false;
        }

        // ---- Right button: click move/attack, drag move/frontage ----

        private void HandleRightButton(bool overUi)
        {
            if (_lmbDown) return;

            if (Input.GetMouseButtonDown(1))
            {
                if (overUi) { _rmbDown = false; return; } // UI-blocked start ignored
                _rmbDown = true;
                _rmbDragging = false;
                _rmbValidGround = _game.RaycastGround(Input.mousePosition, out _rmbStartWorld);
                _rmbDownScreen = Input.mousePosition;
                _game.GestureActive = _rmbValidGround;
                _game.GestureStart = _rmbStartWorld;
                _game.GestureEnd = _rmbStartWorld;
                _game.GestureDragActive = false;
            }

            if (_rmbDown && Input.GetMouseButton(1))
            {
                Vector3 cur;
                if (!_game.RaycastGround(Input.mousePosition, out cur)) { CancelRightGesture(); return; }
                _game.GestureEnd = cur;
                _game.GestureActive = !overUi && _rmbValidGround;
                if (!_rmbDragging)
                {
                    float screenD = (Input.mousePosition - _rmbDownScreen).magnitude;
                    float worldD = Vector3.Distance(_rmbStartWorld, cur);
                    if (screenD >= SelectPixelThreshold && worldD >= MinWorldLength) _rmbDragging = true;
                }
                _game.GestureDragActive = _rmbDragging;
                _game.GestureStart = _rmbDragging ? _rmbStartWorld : cur;
            }

            if (Input.GetMouseButtonUp(1))
            {
                if (!_rmbDown) return;
                bool wasDrag = _rmbDragging;
                bool hadValidStart = _rmbValidGround;
                Vector3 pressWorld = _rmbStartWorld;
                Vector3 gs = _game.GestureStart;
                Vector3 ge = _game.GestureEnd;
                CancelRightGesture();
                if (overUi) return; // mouse-up over UI does NOT order

                if (wasDrag && hadValidStart)
                    _game.CommitFormationOrder(gs, ge, true);
                else if (hadValidStart)
                    PlainRightClick(pressWorld);
            }
        }

        private void PlainRightClick(Vector3 world)
        {
            _game.OrderGroundOrAttack(world);
        }

        // ---- Keyboard ----

        private static bool CtrlHeld()
            => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

        private static bool AltHeld()
            => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

        // True on the frame the configured key (with its modifiers) goes down. Control-group
        // number keys stay hardcoded below; everything else routes through GameSettings so the
        // SETTINGS -> CONTROLS rebinds are live.
        private static bool Fired(GameSettings.GameAction action)
        {
            KeyCode key = GameSettings.KeyFor(action);
            if (key == KeyCode.None || !Input.GetKeyDown(key)) return false;
            var mods = GameSettings.ModifiersFor(action);
            bool ctrl = CtrlHeld(), shift = ShiftHeld(), alt = AltHeld();
            if ((mods & GameSettings.KeyMods.Control) != 0 != ctrl) return false;
            if ((mods & GameSettings.KeyMods.Shift) != 0 != shift) return false;
            if ((mods & GameSettings.KeyMods.Alt) != 0 != alt) return false;
            return true;
        }

        private void HandleHotkeys()
        {
            // Modal panels (settings/custom setup/rebind capture) own the keyboard; battle
            // hotkeys - including destructive F5 - must not fire underneath them.
            if (_game.UiModalOpen) return;

            if (Fired(GameSettings.GameAction.BeginPause))
            {
                if (_game.Flow.IsDeploy()) _game.BeginBattle();
                else _game.TogglePause();
            }
            if (Fired(GameSettings.GameAction.CycleSelection)) CycleSelection();
            if (Fired(GameSettings.GameAction.Halt)) _game.OrderHalt();
            if (Fired(GameSettings.GameAction.Restart)) _game.Restart();
            if (Fired(GameSettings.GameAction.SpeedUp)) _game.SpeedUp();
            if (Fired(GameSettings.GameAction.SpeedDown)) _game.SpeedDown();

            float step = GameSettings.GroupRotateRadians;
            if (Fired(GameSettings.GameAction.RotateRight)) _game.RotateSelection(step, false);
            if (Fired(GameSettings.GameAction.RotateLeft)) _game.RotateSelection(-step, false);
            if (Fired(GameSettings.GameAction.GroupRotateRight)) _game.RotateSelection(step, true);
            if (Fired(GameSettings.GameAction.GroupRotateLeft)) _game.RotateSelection(-step, true);

            if (Fired(GameSettings.GameAction.SelectAll)) SelectAllFriendly();

            // Rome II selection and camera keys (all rebindable via Settings -> Controls).
            if (Fired(GameSettings.GameAction.SelectNext)) _game.SelectNextFriendly(1);
            if (Fired(GameSettings.GameAction.SelectPrev)) _game.SelectNextFriendly(-1);
            if (Fired(GameSettings.GameAction.OrderCancel)) _game.OrderHalt();
            if (Fired(GameSettings.GameAction.AboutFace)) _game.RotateSelection(Mathf.PI, false);
            if (Fired(GameSettings.GameAction.PanToGeneral)) _game.FocusGeneral();
            if (Fired(GameSettings.GameAction.PanToUnit)) _game.FocusSelection();
            if (Fired(GameSettings.GameAction.IntelligentZoom)) _game.FocusLatestEvent();
            if (Fired(GameSettings.GameAction.ToggleTacticalMap) && _game.Camera != null)
                _game.Camera.ToggleTactical();
            if (Fired(GameSettings.GameAction.CinematicCam) && _game.Camera != null)
                _game.Camera.ToggleCinematicUnitCam();
            if (Fired(GameSettings.GameAction.TelescopicZoom) && _game.Camera != null)
                _game.Camera.ToggleTelescopicZoom();
            if (Fired(GameSettings.GameAction.ToggleFreeCam) && _game.Camera != null)
            {
                _game.Camera.ToggleFreeCamera();
                GameSettings.CameraStyleSetting = _game.Camera.FreeCameraMode
                    ? GameSettings.CameraStyle.Free
                    : (_game.Camera.ClassicMode ? GameSettings.CameraStyle.Classic : GameSettings.CameraStyle.Standard);
            }
            if (Fired(GameSettings.GameAction.ToggleHud))
                _game.HudHidden = !_game.HudHidden;

            // Alt+1..6 (rebindable): army formations (line, echelon L/R, column, wedge, double line).
            if (Fired(GameSettings.GameAction.ArmyFormation1)) _game.ApplyArmyFormation(ArmyFormation.Line);
            if (Fired(GameSettings.GameAction.ArmyFormation2)) _game.ApplyArmyFormation(ArmyFormation.EchelonLeft);
            if (Fired(GameSettings.GameAction.ArmyFormation3)) _game.ApplyArmyFormation(ArmyFormation.EchelonRight);
            if (Fired(GameSettings.GameAction.ArmyFormation4)) _game.ApplyArmyFormation(ArmyFormation.Column);
            if (Fired(GameSettings.GameAction.ArmyFormation5)) _game.ApplyArmyFormation(ArmyFormation.Wedge);
            if (Fired(GameSettings.GameAction.ArmyFormation6)) _game.ApplyArmyFormation(ArmyFormation.DoubleLine);

            // Control-group number keys stay hardcoded (not part of the remappable table).
            bool ctrl = CtrlHeld();
            bool shift = ShiftHeld();
            bool alt = AltHeld();
            for (int n = 1; n <= 9; n++)
            {
                if (!Input.GetKeyDown(KeyCode.Alpha1 + (n - 1))) continue;
                if (ctrl && shift && !alt) { _game.AddToControlGroup(n); continue; }         // add to group
                if (ctrl && alt && !shift) { _game.RemoveFromControlGroup(n); continue; }    // remove from group
                if (ctrl && !shift && !alt) { _game.AssignControlGroup(n); continue; }       // save group
                if (shift && !ctrl && !alt) { _game.RecallControlGroup(n, true); continue; } // recall-add
                if (!ctrl && !shift && !alt)
                {
                    // Double-tap recalls AND focuses the camera on the group.
                    float now = Time.unscaledTime;
                    if (_lastRecallNumber[n] == n && now - _lastRecallTap[n] <= DoubleTapSeconds)
                        _game.FocusControlGroup(n);
                    else
                        _game.RecallControlGroup(n, false);
                    _lastRecallTap[n] = now;
                    _lastRecallNumber[n] = n;
                }
            }
        }

        private void SelectAllFriendly()
        {
            var forms = _game.Sim.FormationSystem.Formations;
            var ids = new List<int>();
            for (int fid = 0; fid < forms.Count; fid++)
                if (_game.IsPlayerTeam(forms[fid].Team) && _game.Sim.AliveCount(fid) > 0)
                    ids.Add(fid);
            _game.SelectFormations(ids, false);
        }

        private void CycleSelection()
        {
            var forms = _game.Sim.FormationSystem.Formations;
            int n = forms.Count;
            if (n == 0) return;
            int start = _game.SelectedFormation;
            for (int step = 1; step <= n; step++)
            {
                int fid = (start + step) % n;
                if (fid < 0) fid += n;
                if (_game.IsPlayerTeam(forms[fid].Team) && _game.Sim.AliveCount(fid) > 0)
                {
                    _game.SelectFormation(fid);
                    // Tab cycle also pulls the camera to the newly selected formation.
                    if (_game.Camera != null)
                    {
                        var cam = _game.Camera.GetComponent<RtsCamera>();
                        if (cam != null) cam.FocusOn(_game.Sim.FormationCenter(fid));
                    }
                    return;
                }
            }
        }

        private static bool ShiftHeld()
            => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        private static Rect ScreenRect(Vector3 a, Vector3 b)
        {
            float x = Mathf.Min(a.x, b.x), y = Mathf.Min(a.y, b.y);
            float w = Mathf.Abs(b.x - a.x), h = Mathf.Abs(b.y - a.y);
            return new Rect(x, y, w, h);
        }

        private void CancelGestures()
        {
            _lmbDown = false;
            _lmbDragging = false;
            CancelRightGesture();
            _game.FormationGestureActive = false;
        }

        private void CancelRightGesture()
        {
            _rmbDown = false;
            _rmbDragging = false;
            _rmbValidGround = false;
            _game.GestureActive = false;
            _game.GestureDragActive = false;
        }

        // Draws only the active left-drag selection box. On-screen control hints were removed;
        // the Controls reference in the main menu remains the place to learn the bindings.
        private void OnGUI()
        {
            if (_game == null || _game.MenuVisible || _game.UiModalOpen || _game.Flow == null || _game.Flow.IsEnd()) return;
            Color prevColor = GUI.color;
            Matrix4x4 prevMatrix = GUI.matrix;
            int prevDepth = GUI.depth;
            bool prevEnabled = GUI.enabled;
            try
            {
                // The selection box is always drawn: it is the feedback for what the left-drag
                // will select.
                if (_lmbDragging)
                {
                    Rect r = GuiRect(_lmbDownScreen, Input.mousePosition);
                    GUI.color = new Color(0.96f, 0.84f, 0.34f, 0.15f);
                    GUI.DrawTexture(r, Texture2D.whiteTexture);
                    GUI.color = new Color(0.99f, 0.89f, 0.46f, 0.95f);
                    DrawFrame(r, 2f);
                    DrawCorners(r, 12f, 3f);
                }
            }
            finally
            {
                GUI.enabled = prevEnabled;
                GUI.depth = prevDepth;
                GUI.matrix = prevMatrix;
                GUI.color = prevColor;
            }
        }

        private static void DrawFrame(Rect r, float thickness)
        {
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - thickness, r.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, thickness, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - thickness, r.y, thickness, r.height), Texture2D.whiteTexture);
        }

        // Heavier corner brackets make the drag area readable against bright terrain.
        private static void DrawCorners(Rect r, float length, float thickness)
        {
            GUI.DrawTexture(new Rect(r.x, r.y, length, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, thickness, length), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - length, r.y, length, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - thickness, r.y, thickness, length), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - thickness, length, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - length, thickness, length), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - length, r.yMax - thickness, length, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - thickness, r.yMax - length, thickness, length), Texture2D.whiteTexture);
        }

        // Convert bottom-left mouse coords to GUI (top-left) space.
        private static Rect GuiRect(Vector3 a, Vector3 b)
        {
            float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x);
            float y0 = Mathf.Min(Screen.height - a.y, Screen.height - b.y);
            float y1 = Mathf.Max(Screen.height - a.y, Screen.height - b.y);
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }
    }
}
