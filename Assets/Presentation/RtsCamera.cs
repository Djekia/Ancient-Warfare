using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Total War: Rome II battle camera.
    // Supports three camera styles:
    //   - Standard: Rome II zoom-linked pitch curve, pan accel/decel inertia, focus glide,
    //     middle-mouse orbit (Shift/Alt+MMB pan), zoom-toward-cursor, Q/E yaw, V/C pitch, X/Z height.
    //   - Classic Total War: manual pitch (V/C + MMB orbit); wheel only changes distance.
    //   - Free Camera: unrestricted ground-skimming (~1.6m AGL) to full tactical overview (480m),
    //     wide pitch (-12..88 deg) for dramatic low-angle/upward views, Shift fast-flight boost.
    // Also provides Rome II Tactical Map overview, Cinematic Unit Camera (Insert), Telescopic
    // binocular FOV zoom, and 4 camera bookmarks (Ctrl+F1..F4 save, F1..F4 recall).
    public class RtsCamera : MonoBehaviour
    {
        public Vector3 Focus = Vector3.zero;
        public float Distance = 34f;
        public float Yaw = 0f;
        // Effective pitch in degrees. ResetView/FrameZone restore 55; the standard-mode zoom
        // curve retilts it on every zoom step and V/C or MMB-orbit nudges it directly.
        public float Pitch = 55f;
        public float MinDistance = 8f;
        public float MaxDistance = 480f;
        public float PanSpeed = 30f;
        public float ZoomSpeed = 8f;
        public float RotateSpeed = 90f;
        public float HalfExtent = 200f;
        public bool EdgeScroll = true;
        public float EdgeSize = 12f;

        [Header("Feel (integrator additions)")]
        [Tooltip("0 = instant snap, 1 = very smooth. Applies to zoom, pitch, rotation and height.")]
        [Range(0f, 0.95f)] public float Smoothing = 0.55f;
        [Tooltip("Height of the camera focus point above the ground (raises the view slightly).")]
        public float FocusHeight = 0f;

        [Header("Rome II camera feel")]
        [Tooltip("Pitch at the closest zoom: zooming in drops toward a ground-level view.")]
        public float ClosePitch = 28f;
        [Tooltip("Pitch at the farthest zoom: deep zoom reads as a high-angle overview.")]
        public float FarPitch = 78f;
        [Tooltip("Lowest and highest pitch angles in Standard/Classic modes (degrees).")]
        public const float MinPitchAngle = 15f;
        public const float MaxPitchAngle = 88f;
        [Tooltip("Lowest pitch angle reachable in Free Camera mode (allows looking up at walls/elephants).")]
        public const float FreeMinPitchAngle = -12f;
        [Tooltip("Minimum orbit distance in Free Camera mode (soldier eye-level).")]
        public const float FreeMinDistance = 2.2f;
        [Tooltip("Pitch locked while the tactical map view is engaged (degrees).")]
        public float TacticalPitch = 86f;
        [Tooltip("Distance the tactical map view snaps to.")]
        public float TacticalDistance = 320f;
        [Tooltip("Zooming below this fraction of TacticalDistance releases the tactical view.")]
        public float TacticalReleaseFraction = 0.65f;
        [Tooltip("Seconds to ramp up to full pan speed (Rome II accel).")]
        public float PanAccelSeconds = 0.20f;
        [Tooltip("Seconds to glide out after releasing the pan keys (Rome II decel).")]
        public float PanDecelSeconds = 0.30f;
        [Tooltip("Focus tween duration in seconds for FocusOn jumps.")]
        public float FocusTweenSeconds = 0.42f;
        [Tooltip("Degrees per second while V/C tilt the camera.")]
        public float PitchKeySpeed = 42f;
        [Tooltip("Metres per second while X/Z raise or lower the camera.")]
        public float HeightKeySpeed = 24f;
        [Tooltip("User height offset above the orbit position (X/Z), metres.")]
        public float HeightOffset = 0f;
        [Tooltip("Classic Total War mode: the wheel no longer tilts the view; V/C own the pitch.")]
        public bool ClassicMode;
        [Tooltip("Free Camera mode: unrestricted ground-level zoom, wide pitch and height range.")]
        public bool FreeCameraMode;
        [Tooltip("Default vertical FOV and telescopic zoom FOV (degrees).")]
        public float BaseFov = 50f;
        public float TelescopicFov = 22f;
        [Tooltip("Middle-mouse orbit sensitivity (degrees per screen pixel).")]
        public float MouseOrbitSensitivity = 0.24f;
        [Tooltip("Shift fast-camera pan/height multiplier.")]
        public float FastMoveMultiplier = 2.35f;

        [Header("Ground clamping")]
        [Tooltip("Minimum world-space clearance kept between the camera and the sampled terrain.")]
        public float GroundClearance = 1.5f;

        private BattleTerrain _terrain;
        private float _smoothDistance;
        private float _smoothYaw;
        private float _smoothPitch;
        private float _smoothHeight;
        private float _smoothGroundY;
        private float _smoothFov;
        private bool _smoothInit;

        private Camera _cam;
        private BattleBootstrap _battle;
        private Vector3 _lastMouse;
        private bool _mmbDragging;
        private bool _mmbPanMode;
        private Vector3 _panVel;
        private bool _tactical;
        private float _preTacticalDistance = 40f;
        private float _preTacticalPitch = 55f;
        private float _preTacticalHeight = 0f;
        private bool _telescopic;
        private int _cinematicFormationId = -1;
        private float _preCinematicDistance = 40f;
        private float _preCinematicPitch = 55f;
        private float _preCinematicYaw = 0f;
        private float _preCinematicHeight = 0f;
        private bool _focusTween;
        private Vector3 _focusFrom;
        private Vector3 _focusTo;
        private float _focusTweenT;

        private struct Bookmark
        {
            public bool Valid;
            public Vector3 Focus;
            public float Distance;
            public float Yaw;
            public float Pitch;
            public float HeightOffset;
        }
        private readonly Bookmark[] _bookmarks = new Bookmark[4];

        // Set by HUD views while the pointer hovers UI chrome; suppresses world pan/zoom/orbit
        // without freezing focus glides or minimap-driven camera movement.
        public bool HudPointerActive { get; set; }

        /// <summary>True while the tactical top-down map view is engaged.</summary>
        public bool Tactical => _tactical;

        /// <summary>True while Rome II telescopic binocular FOV zoom is active.</summary>
        public bool TelescopicZoom => _telescopic;

        /// <summary>True while the Rome II Insert cinematic unit camera is attached.</summary>
        public bool CinematicActive => _cinematicFormationId >= 0;

        /// <summary>Current pan velocity (m/s) — exposed for the inertia tests.</summary>
        public Vector3 PanVelocity => _panVel;

        public float EffectiveMinDistance => FreeCameraMode ? FreeMinDistance : MinDistance;
        public float EffectiveMinPitch => FreeCameraMode ? FreeMinPitchAngle : MinPitchAngle;
        public float EffectiveGroundClearance => FreeCameraMode ? 0.85f : GroundClearance;

        // Rome II standard camera: zoom distance drives the tilt on a log scale so the close
        // and far ends feel evenly spaced. Pure math — pinned by CameraRome2Tests.
        public static float PitchForDistance(float distance, float minDistance, float maxDistance,
            float closePitch, float farPitch)
        {
            if (maxDistance <= minDistance) return closePitch;
            float span = Mathf.Log(maxDistance / minDistance);
            if (span <= 0f) return closePitch;
            float t = Mathf.Log(Mathf.Max(distance, minDistance) / minDistance) / span;
            return Mathf.Lerp(closePitch, farPitch, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
        }

        // Retilt toward the zoom curve; classic and free-camera modes leave pitch manual.
        public void SyncPitchToZoom()
        {
            if (ClassicMode || FreeCameraMode) return;
            Pitch = Mathf.Clamp(PitchForDistance(Distance, MinDistance, MaxDistance, ClosePitch, FarPitch),
                MinPitchAngle, MaxPitchAngle);
        }

        // Every zoom step funnels through here: standard mode retilts, and the tactical view
        // stays locked until the player zooms back in past the release fraction.
        public void NoteZoomStep()
        {
            if (_tactical)
            {
                if (Distance < TacticalDistance * TacticalReleaseFraction)
                {
                    _tactical = false;
                    if (ClassicMode || FreeCameraMode)
                        Pitch = Mathf.Clamp(_preTacticalPitch, EffectiveMinPitch, MaxPitchAngle);
                }
                else
                {
                    Pitch = TacticalPitch;
                    return;
                }
            }
            SyncPitchToZoom();
        }

        // Rome II tactical map view: snap high and wide, lock top-down tilt, and restore the
        // previous distance/pitch/height cleanly when toggled off (in all camera styles).
        public void ToggleTactical()
        {
            if (_cinematicFormationId >= 0) ExitCinematicUnitCam();
            _tactical = !_tactical;
            if (_tactical)
            {
                _preTacticalDistance = Distance;
                _preTacticalPitch = Pitch;
                _preTacticalHeight = HeightOffset;
                Distance = Mathf.Max(Distance, TacticalDistance);
                Pitch = TacticalPitch;
                HeightOffset = 0f;
            }
            else
            {
                Distance = Mathf.Clamp(_preTacticalDistance, EffectiveMinDistance, MaxDistance);
                HeightOffset = _preTacticalHeight;
                if (ClassicMode || FreeCameraMode)
                    Pitch = Mathf.Clamp(_preTacticalPitch, EffectiveMinPitch, MaxPitchAngle);
                else
                    SyncPitchToZoom();
            }
        }

        public void ToggleFreeCamera()
        {
            FreeCameraMode = !FreeCameraMode;
            if (!FreeCameraMode)
            {
                Distance = Mathf.Clamp(Distance, MinDistance, MaxDistance);
                Pitch = Mathf.Clamp(Pitch, MinPitchAngle, MaxPitchAngle);
                HeightOffset = Mathf.Clamp(HeightOffset, 0f, 60f);
                SyncPitchToZoom();
            }
        }

        public void ToggleTelescopicZoom()
        {
            _telescopic = !_telescopic;
        }

        // Rome II Insert-key Cinematic Unit Camera: tracks the selected friendly formation closely
        // from behind/over-the-shoulder so the player rides into combat with the unit.
        public bool ToggleCinematicUnitCam()
        {
            if (_cinematicFormationId >= 0)
            {
                ExitCinematicUnitCam();
                return false;
            }
            int fid = ResolvePrimarySelectedFormation();
            if (fid < 0) return false;
            return EnterCinematicUnitCam(fid);
        }

        public bool EnterCinematicUnitCam(int formationId)
        {
            if (_battle == null || _battle.Sim == null || formationId < 0) return false;
            if (formationId >= _battle.Sim.FormationSystem.Formations.Count) return false;
            if (_battle.Sim.AliveCount(formationId) <= 0) return false;
            if (_cinematicFormationId < 0)
            {
                _preCinematicDistance = Distance;
                _preCinematicPitch = Pitch;
                _preCinematicYaw = Yaw;
                _preCinematicHeight = HeightOffset;
            }
            _tactical = false;
            _focusTween = false;
            _panVel = Vector3.zero;
            _cinematicFormationId = formationId;
            return true;
        }

        public void ExitCinematicUnitCam()
        {
            if (_cinematicFormationId < 0) return;
            _cinematicFormationId = -1;
            Distance = Mathf.Clamp(_preCinematicDistance, EffectiveMinDistance, MaxDistance);
            Pitch = Mathf.Clamp(_preCinematicPitch, EffectiveMinPitch, MaxPitchAngle);
            Yaw = _preCinematicYaw;
            HeightOffset = _preCinematicHeight;
        }

        public void SaveBookmark(int slot)
        {
            if (slot < 0 || slot >= _bookmarks.Length) return;
            _bookmarks[slot] = new Bookmark
            {
                Valid = true,
                Focus = Focus,
                Distance = Distance,
                Yaw = Yaw,
                Pitch = Pitch,
                HeightOffset = HeightOffset,
            };
        }

        public bool RecallBookmark(int slot)
        {
            if (slot < 0 || slot >= _bookmarks.Length || !_bookmarks[slot].Valid) return false;
            if (_cinematicFormationId >= 0) ExitCinematicUnitCam();
            _tactical = false;
            Bookmark b = _bookmarks[slot];
            Distance = Mathf.Clamp(b.Distance, EffectiveMinDistance, MaxDistance);
            Yaw = b.Yaw;
            Pitch = Mathf.Clamp(b.Pitch, EffectiveMinPitch, MaxPitchAngle);
            HeightOffset = b.HeightOffset;
            FocusOn(b.Focus);
            return true;
        }

        public void AdjustPitch(float deltaDegrees)
            => Pitch = Mathf.Clamp(Pitch + deltaDegrees, EffectiveMinPitch, MaxPitchAngle);

        public void AdjustHeight(float deltaMetres)
        {
            float minH = FreeCameraMode ? -4f : 0f;
            float maxH = FreeCameraMode ? 120f : 60f;
            HeightOffset = Mathf.Clamp(HeightOffset + deltaMetres, minH, maxH);
        }

        // Rome II accel/decel as a pure step: LateUpdate feeds the desired pan velocity from
        // keys/edge scroll; tests drive it directly. Velocity ramps toward the target and
        // glides to a stop after release.
        public void PanStep(Vector3 desiredVelocity, float dt)
        {
            float tau = desiredVelocity.sqrMagnitude > 0f ? PanAccelSeconds : PanDecelSeconds;
            float k = 1f - Mathf.Exp(-Mathf.Max(dt, 0f) / Mathf.Max(tau, 0.01f));
            _panVel = Vector3.Lerp(_panVel, desiredVelocity, k);
            if (_panVel.sqrMagnitude < 0.01f) _panVel = Vector3.zero;
            if (_panVel != Vector3.zero)
            {
                Focus += _panVel * dt;
                ClampFocus();
            }
        }

        // Advances the FocusOn glide. LateUpdate calls it per frame; tests drive it directly
        // because batch-mode LateUpdate input gating keeps the camera frozen.
        public void AdvanceFocusTween(float dt)
        {
            if (!_focusTween || FocusTweenSeconds <= 0f) return;
            _focusTweenT += dt / FocusTweenSeconds;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_focusTweenT));
            Focus = Vector3.Lerp(_focusFrom, _focusTo, t);
            if (_focusTweenT >= 1f)
            {
                _focusTween = false;
                Focus = _focusTo;
            }
        }

        private void Awake()
        {
            _battle = GetComponentInParent<BattleBootstrap>();
            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = gameObject.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.49f, 0.43f, 0.33f);
            _cam.fieldOfView = BaseFov;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 3000f;
            _smoothFov = BaseFov;
        }

        public void FocusOn(Vector3 point)
        {
            if (_cinematicFormationId >= 0) ExitCinematicUnitCam();
            Vector3 target = new Vector3(point.x, 0f, point.z);
            target.x = Mathf.Clamp(target.x, -HalfExtent, HalfExtent);
            target.z = Mathf.Clamp(target.z, -HalfExtent, HalfExtent);
            if (FocusTweenSeconds <= 0f)
            {
                Focus = target;
                ClampFocus();
                return;
            }
            _focusFrom = Focus;
            _focusTo = target;
            _focusTweenT = 0f;
            _focusTween = true;
        }

        // Instant focus move used by continuous minimap drag so dragging feels 1:1 instead of
        // repeatedly restarting a glide tween.
        public void FocusInstant(Vector3 point)
        {
            if (_cinematicFormationId >= 0) ExitCinematicUnitCam();
            _focusTween = false;
            _panVel = Vector3.zero;
            Focus = new Vector3(
                Mathf.Clamp(point.x, -HalfExtent, HalfExtent),
                0f,
                Mathf.Clamp(point.z, -HalfExtent, HalfExtent));
            ApplyTransform();
        }

        public void ResetView()
        {
            Focus = Vector3.zero;
            Distance = 40f;
            Yaw = 0f;
            Pitch = 55f;
            HeightOffset = 0f;
            _tactical = false;
            _telescopic = false;
            _cinematicFormationId = -1;
            _panVel = Vector3.zero;
            _focusTween = false;
            _smoothInit = false;
            _mmbDragging = false;
            HudPointerActive = false;
            ApplyTransform();
        }

        // Default angle, but looking at a ground rectangle and zoomed out far enough to see all of
        // it. Used for the deployment view: the zones are large, so a centred close view would
        // hide half the army.
        public void FrameZone(Vector2 center, Vector2 halfExtent)
        {
            ResetView();
            Focus = new Vector3(center.x, 0f, center.y);
            ClampFocus();
            Distance = Mathf.Clamp(Mathf.Max(halfExtent.x, halfExtent.y) * 2.3f, EffectiveMinDistance, MaxDistance);
            _smoothInit = false;
            ApplyTransform();
        }

        private bool IsPointerOverHud()
        {
            if (HudPointerActive) return true;
            if (_battle != null && _battle.BlocksWorldInput != null)
            {
                Vector3 mp = Input.mousePosition;
                Vector2 gui = new Vector2(mp.x, Screen.height - mp.y);
                if (_battle.BlocksWorldInput(gui)) return true;
            }
            return false;
        }

        private int ResolvePrimarySelectedFormation()
        {
            if (_battle == null || _battle.Sim == null) return -1;
            var sel = _battle.SelectedFormations;
            for (int i = 0; i < sel.Count; i++)
                if (_battle.Sim.AliveCount(sel[i]) > 0) return sel[i];
            return -1;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            // Modal panels (pause menu, settings, rebind capture) own the keyboard and pointer;
            // cancel any in-flight glide so closing the modal does not resume an old jump.
            if (_battle != null && _battle.UiModalOpen)
            {
                _mmbDragging = false;
                _panVel = Vector3.zero;
                _focusTween = false;
                ApplyTransform();
                return;
            }
            if (!Application.isFocused || (_battle != null && _battle.FormationGestureActive))
            {
                _mmbDragging = false;
                _panVel = Vector3.zero;
                AdvanceFocusTween(dt);
                ApplyTransform();
                return;
            }

            // Cinematic Unit Camera tracks the selected formation continuously; switching selection
            // (e.g., via , / .) smoothly shifts camera onto the newly selected unit.
            if (_cinematicFormationId >= 0)
            {
                UpdateCinematicUnitCam(dt);
                return;
            }

            bool hudBlocked = IsPointerOverHud();
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            // Camera bookmarks: Ctrl+F1..F4 save, F1..F4 recall (avoids F5 Restart).
            for (int b = 0; b < 4; b++)
            {
                if (!Input.GetKeyDown(KeyCode.F1 + b)) continue;
                if (ctrl && !alt) SaveBookmark(b);
                else if (!ctrl && !alt && !shift) RecallBookmark(b);
            }

            Vector3 fwd = transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f)
            {
                float rad = _smoothYaw * Mathf.Deg2Rad;
                fwd = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            }
            fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

            // Non-linear altitude pan scaling feels responsive close to troops and brisk at overview.
            float altScale = Mathf.Pow(Mathf.Max(Distance, 4f) / 34f, 0.82f);
            float speed = PanSpeed * Mathf.Clamp(altScale, 0.28f, 5.2f);
            if (shift && !ctrl && !alt) speed *= FastMoveMultiplier;

            Vector3 pan = Vector3.zero;
            if (!ctrl && !alt)
            {
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) pan += fwd;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) pan -= fwd;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) pan += right;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) pan -= right;
            }

            if (EdgeScroll && !_mmbDragging && !hudBlocked)
            {
                float edge = Mathf.Max(EdgeSize, Screen.height * 0.012f);
                Vector3 m = Input.mousePosition;
                if (m.x >= 0 && m.x <= Screen.width && m.y >= 0 && m.y <= Screen.height)
                {
                    if (m.x < edge) pan -= right;
                    else if (m.x > Screen.width - edge) pan += right;
                    if (m.y < edge) pan -= fwd;
                    else if (m.y > Screen.height - edge) pan += fwd;
                }
            }

            // Normalize combined pan vector so diagonal WASD and WASD+edge never exceed 1.0x speed.
            Vector3 desiredVel = Vector3.zero;
            if (pan.sqrMagnitude > 0.0001f)
            {
                desiredVel = pan.normalized * speed;
                _focusTween = false;
            }
            PanStep(desiredVel, dt);

            // Middle mouse: Rome II smooth orbit (Yaw + Pitch) by default; Shift/Alt+MMB pans ground.
            if (Input.GetMouseButtonDown(2) && !hudBlocked)
            {
                _mmbDragging = true;
                _mmbPanMode = shift || alt;
                _lastMouse = Input.mousePosition;
            }
            if (Input.GetMouseButtonUp(2)) _mmbDragging = false;
            if (_mmbDragging && Input.GetMouseButton(2))
            {
                Vector3 delta = Input.mousePosition - _lastMouse;
                _lastMouse = Input.mousePosition;
                if (_mmbPanMode)
                {
                    float panScale = 0.055f * Mathf.Clamp(altScale, 0.25f, 5.0f);
                    Focus -= right * (delta.x * panScale);
                    Focus -= fwd * (delta.y * panScale);
                    _focusTween = false;
                    _panVel = Vector3.zero;
                }
                else
                {
                    Yaw += delta.x * MouseOrbitSensitivity;
                    if (!_tactical)
                        AdjustPitch(-delta.y * MouseOrbitSensitivity);
                }
            }

            // Wheel zoom: muted over HUD so scrolling panels never zooms the battlefield.
            float scroll = hudBlocked ? 0f : Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.0001f)
            {
                float prevDist = Distance;
                float stepScale = Mathf.Max(Distance, 6f) / 34f;
                Distance = Mathf.Clamp(Distance - scroll * ZoomSpeed * stepScale * 10f,
                    EffectiveMinDistance, MaxDistance);
                // Rome II subtle zoom-toward-cursor when zooming in (outside tactical overview).
                if (scroll > 0f && !_tactical && Distance < prevDist - 0.1f && TryCursorGroundPoint(out Vector3 cursorPt))
                {
                    float pull = Mathf.Clamp01((prevDist - Distance) / Mathf.Max(prevDist, 1f)) * 0.28f;
                    Focus = Vector3.Lerp(Focus, new Vector3(cursorPt.x, 0f, cursorPt.z), pull);
                    _focusTween = false;
                }
                NoteZoomStep();
            }

            if (!ctrl && !alt)
            {
                float rotMult = shift ? 1.6f : 1f;
                if (Input.GetKey(KeyCode.Q)) Yaw -= RotateSpeed * rotMult * dt;
                if (Input.GetKey(KeyCode.E)) Yaw += RotateSpeed * rotMult * dt;

                // V/C tilt (locked inside the tactical view) and X/Z camera height.
                if (!_tactical)
                {
                    float pitchDelta = 0f;
                    if (Input.GetKey(KeyCode.V)) pitchDelta += PitchKeySpeed * dt;
                    if (Input.GetKey(KeyCode.C)) pitchDelta -= PitchKeySpeed * dt;
                    if (pitchDelta != 0f) AdjustPitch(pitchDelta);
                }
                float heightDelta = 0f;
                float hMult = shift ? FastMoveMultiplier : 1f;
                if (Input.GetKey(KeyCode.X)) heightDelta += HeightKeySpeed * hMult * dt;
                if (Input.GetKey(KeyCode.Z)) heightDelta -= HeightKeySpeed * hMult * dt;
                if (heightDelta != 0f) AdjustHeight(heightDelta);
            }

            // Always advance in-flight FocusOn glides (including minimap clicks).
            AdvanceFocusTween(dt);
            ClampFocus();
            ApplyTransform();
        }

        private void UpdateCinematicUnitCam(float dt)
        {
            // Exit cinematic mode on manual WASD/arrow pan.
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.D)
                || Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow))
            {
                ExitCinematicUnitCam();
                ApplyTransform();
                return;
            }
            // If user stepped selection (, / .), follow the newly selected unit seamlessly.
            int selPrimary = ResolvePrimarySelectedFormation();
            if (selPrimary >= 0 && selPrimary != _cinematicFormationId)
                _cinematicFormationId = selPrimary;

            var sim = _battle != null ? _battle.Sim : null;
            if (sim == null || _cinematicFormationId < 0
                || _cinematicFormationId >= sim.FormationSystem.Formations.Count
                || sim.AliveCount(_cinematicFormationId) <= 0)
            {
                ExitCinematicUnitCam();
                ApplyTransform();
                return;
            }

            var f = sim.FormationSystem.Formations[_cinematicFormationId];
            Vector3 center = sim.FormationCenter(_cinematicFormationId);
            float groundY = TryResolveTerrain() ? _terrain.SampleHeight(new Vector2(center.x, center.z)) : 0f;
            // Unit forward vector from sim yaw (radians around +Y, 0 = +Z).
            Vector3 unitFwd = new Vector3(Mathf.Sin(f.Yaw), 0f, Mathf.Cos(f.Yaw));
            Vector3 desiredPos = new Vector3(center.x, groundY + 3.4f, center.z) - unitFwd * 10.5f;
            desiredPos = ClampAboveGround(desiredPos);
            Vector3 lookAt = new Vector3(center.x, groundY + 1.5f, center.z) + unitFwd * 6.5f;

            // Allow Q/E or mouse scroll to nudge cinematic zoom slightly.
            float scroll = IsPointerOverHud() ? 0f : Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.0001f)
                Distance = Mathf.Clamp(Distance - scroll * 12f, 5f, 24f);

            float lerpT = 1f - Mathf.Exp(-6.5f * Mathf.Max(dt, 0.001f));
            Focus = new Vector3(Mathf.Clamp(center.x, -HalfExtent, HalfExtent), 0f, Mathf.Clamp(center.z, -HalfExtent, HalfExtent));
            transform.position = Vector3.Lerp(transform.position, desiredPos, lerpT);
            Quaternion targetRot = Quaternion.LookRotation((lookAt - transform.position).normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, lerpT);
            UpdateFov(dt);
        }

        private bool TryCursorGroundPoint(out Vector3 point)
        {
            point = Vector3.zero;
            var cam = _cam != null ? _cam : GetComponent<Camera>();
            if (cam == null) return false;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            float planeY = _smoothGroundY;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = (planeY - ray.origin.y) / ray.direction.y;
            if (t <= 0f || t > 1200f) return false;
            point = ray.origin + ray.direction * t;
            point.x = Mathf.Clamp(point.x, -HalfExtent, HalfExtent);
            point.z = Mathf.Clamp(point.z, -HalfExtent, HalfExtent);
            return true;
        }

        private float SmoothFactor => Smoothing <= 0.001f
            ? 1f
            : 1f - Mathf.Pow(1f - Mathf.Clamp01(Smoothing), Time.deltaTime * 60f);

        private void ClampFocus()
        {
            Focus.x = Mathf.Clamp(Focus.x, -HalfExtent, HalfExtent);
            Focus.z = Mathf.Clamp(Focus.z, -HalfExtent, HalfExtent);
            Focus.y = 0f;
        }

        private void UpdateFov(float dt)
        {
            if (_cam == null) return;
            float targetFov = _telescopic ? TelescopicFov : BaseFov;
            float k = 1f - Mathf.Exp(-10f * Mathf.Max(dt, 0.001f));
            _smoothFov = Mathf.Lerp(_smoothFov, targetFov, k);
            if (Mathf.Abs(_cam.fieldOfView - _smoothFov) > 0.01f)
                _cam.fieldOfView = _smoothFov;
        }

        private void ApplyTransform()
        {
            float targetGroundY = TryResolveTerrain()
                ? _terrain.SampleHeight(new Vector2(Focus.x, Focus.z))
                : 0f;

            if (!_smoothInit)
            {
                _smoothInit = true;
                _smoothDistance = Distance;
                _smoothYaw = Yaw;
                _smoothPitch = Pitch;
                _smoothHeight = HeightOffset;
                _smoothGroundY = targetGroundY;
                _smoothFov = _telescopic ? TelescopicFov : BaseFov;
            }
            else
            {
                float t = SmoothFactor;
                _smoothDistance = Mathf.Lerp(_smoothDistance, Distance, t);
                _smoothYaw = Mathf.Lerp(_smoothYaw, Yaw, t);
                _smoothPitch = Mathf.Lerp(_smoothPitch, Pitch, t);
                _smoothHeight = Mathf.Lerp(_smoothHeight, HeightOffset, t);
                _smoothGroundY = Mathf.Lerp(_smoothGroundY, targetGroundY, Mathf.Clamp01(t * 0.65f));
            }

            Quaternion rot = Quaternion.Euler(_smoothPitch, _smoothYaw, 0f);
            transform.rotation = rot;
            // Pivot sits smoothly on terrain elevation under Focus + HeightOffset so orbiting
            // over hills/walls stays centered on the terrain surface instead of dipping underground.
            Vector3 pivot = new Vector3(Focus.x, _smoothGroundY + FocusHeight + _smoothHeight, Focus.z);
            Vector3 pos = pivot - rot * Vector3.forward * _smoothDistance;
            transform.position = ClampAboveGround(pos);
            UpdateFov(Time.deltaTime);
        }

        private bool TryResolveTerrain()
        {
            _terrain = _battle != null && _battle.Sim != null ? _battle.Sim.Services.Terrain : null;
            return _terrain != null;
        }

        public Vector3 ClampAboveGround(Vector3 position)
        {
            if (!TryResolveTerrain()) return position;
            return ClampAboveGround(position, _terrain);
        }

        public Vector3 ClampAboveGround(Vector3 position, BattleTerrain terrain)
        {
            if (terrain == null) return position;
            float groundAtCam = terrain.SampleHeight(new Vector2(position.x, position.z));
            float minY = groundAtCam + EffectiveGroundClearance;
            position.y = Mathf.Max(position.y, minY);
            return position;
        }

        // ---- Minimap frustum footprint ----

        // Intersections of the camera's four corner rays with the focus ground plane, ordered
        // TL, TR, BR, BL. When low pitch sends the upper rays above the horizon, falls back to a
        // far horizontal projection so the minimap trapezoid stays visible instead of vanishing.
        public bool TryGetGroundFootprint(Vector3[] corners)
        {
            if (corners == null || corners.Length < 4) return false;
            var cam = _cam != null ? _cam : GetComponent<Camera>();
            if (cam == null) return false;
            float planeY = _smoothGroundY;
            float maxDist = HalfExtent * 1.8f;
            bool a = GroundHitOrHorizon(cam.ViewportPointToRay(new Vector3(0f, 1f, 0f)), planeY, maxDist, out corners[0]);
            bool b = GroundHitOrHorizon(cam.ViewportPointToRay(new Vector3(1f, 1f, 0f)), planeY, maxDist, out corners[1]);
            bool c = GroundHitOrHorizon(cam.ViewportPointToRay(new Vector3(1f, 0f, 0f)), planeY, maxDist, out corners[2]);
            bool d = GroundHitOrHorizon(cam.ViewportPointToRay(new Vector3(0f, 0f, 0f)), planeY, maxDist, out corners[3]);
            return a && b && c && d;
        }

        private static bool GroundHitOrHorizon(Ray ray, float planeY, float maxDist, out Vector3 point)
        {
            if (ray.direction.y < -0.02f)
            {
                float t = (planeY - ray.origin.y) / ray.direction.y;
                if (t > 0f && t <= maxDist)
                {
                    point = ray.origin + ray.direction * t;
                    return true;
                }
            }
            // Ray aims above horizon or beyond maxDist: project horizontally along XZ ray direction.
            Vector3 horiz = new Vector3(ray.direction.x, 0f, ray.direction.z);
            if (horiz.sqrMagnitude < 1e-5f) { point = Vector3.zero; return false; }
            horiz.Normalize();
            point = new Vector3(ray.origin.x, planeY, ray.origin.z) + horiz * maxDist;
            return true;
        }
    }
}
