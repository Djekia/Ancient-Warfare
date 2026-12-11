using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Total War-style orbit camera: WASD/arrows + middle-drag + edge scroll to pan, wheel to
    // zoom, Q/E to rotate. Focus is clamped to the battlefield. Presentation only.
    public class RtsCamera : MonoBehaviour
    {
        public Vector3 Focus = Vector3.zero;
        public float Distance = 34f;
        public float Yaw = 0f;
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
        [Tooltip("0 = instant snap, 1 = very smooth. Applies to zoom and keyboard rotation.")]
        [Range(0f, 0.95f)] public float Smoothing = 0.55f;
        [Tooltip("Height of the camera focus point above the ground (raises the view slightly).")]
        public float FocusHeight = 0f;

        [Header("Ground clamping")]
        [Tooltip("Minimum world-space clearance kept between the camera and the sampled terrain, so a close zoom can never dip beneath hills/ground and fake transparency.")]
        public float GroundClearance = 1.5f;
        private BattleTerrain _terrain;
        private float _smoothDistance;
        private float _smoothYaw;
        private bool _smoothInit;

        private Camera _cam;
        private BattleBootstrap _battle;
        private Vector3 _lastMouse;
        private bool _dragging;

        // ---- Additive helpers for the UI minimap (no behavior change while unused) ----

        // The UI minimap sets this while the pointer is over it; edge scroll, middle-drag pan
        // and wheel zoom are muted so the minimap owns the mouse. The view clears it each frame.
        public bool HudPointerActive { get; set; }

        private void Awake()
        {
            _battle = GetComponentInParent<BattleBootstrap>();
            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = gameObject.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.49f, 0.43f, 0.33f);
            _cam.fieldOfView = 50f;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 3000f;
        }

        public void FocusOn(Vector3 point)
        {
            Focus = new Vector3(point.x, 0f, point.z);
            ClampFocus();
        }

        public void ResetView()
        {
            Focus = Vector3.zero;
            Distance = 40f;
            Yaw = 0f;
            Pitch = 55f;
            _smoothInit = false;
            _dragging = false;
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
            Distance = Mathf.Clamp(Mathf.Max(halfExtent.x, halfExtent.y) * 2.3f, MinDistance, MaxDistance);
            _smoothInit = false;
            ApplyTransform();
        }

        private void LateUpdate()
        {
            // Modal panels (pause menu, settings, rebind capture) own the keyboard and the
            // pointer; freeze camera input but keep presenting the current transform.
            if (_battle != null && _battle.UiModalOpen)
            {
                _dragging = false;
                ApplyTransform();
                return;
            }
            if (!Application.isFocused || (_battle != null && _battle.FormationGestureActive) || HudPointerActive)
            {
                _dragging = false;
                ApplyTransform();
                return;
            }
            float dt = Time.deltaTime;
            Vector3 fwd = transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = transform.right; right.y = 0f; right.Normalize();

            float speed = PanSpeed * (Distance / 34f) * dt;
            Vector3 pan = Vector3.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) pan += fwd;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) pan -= fwd;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) pan += right;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) pan -= right;

            if (EdgeScroll && !_dragging)
            {
                Vector3 m = Input.mousePosition;
                if (m.x >= 0 && m.x <= Screen.width && m.y >= 0 && m.y <= Screen.height)
                {
                    if (m.x < EdgeSize) pan -= right;
                    else if (m.x > Screen.width - EdgeSize) pan += right;
                    if (m.y < EdgeSize) pan -= fwd;
                    else if (m.y > Screen.height - EdgeSize) pan += fwd;
                }
            }

            if (Input.GetMouseButtonDown(2)) { _dragging = true; _lastMouse = Input.mousePosition; }
            if (Input.GetMouseButtonUp(2)) _dragging = false;
            if (_dragging && Input.GetMouseButton(2))
            {
                Vector3 delta = Input.mousePosition - _lastMouse;
                _lastMouse = Input.mousePosition;
                pan -= right * (delta.x * 0.05f * (Distance / 34f));
                pan -= fwd * (delta.y * 0.05f * (Distance / 34f));
            }

            if (pan.sqrMagnitude > 0f) Focus += pan.normalized * speed * (pan.magnitude > 1f ? pan.magnitude : 1f);

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.0001f)
                Distance = Mathf.Clamp(Distance - scroll * ZoomSpeed * (Distance / 34f) * 10f, MinDistance, MaxDistance);

            if (Input.GetKey(KeyCode.Q)) Yaw -= RotateSpeed * dt;
            if (Input.GetKey(KeyCode.E)) Yaw += RotateSpeed * dt;

            ClampFocus();
            ApplyTransform();
        }

        private float SmoothFactor => 1f - Mathf.Pow(1f - Mathf.Clamp01(Smoothing), Time.deltaTime * 60f);

        private void ClampFocus()
        {
            Focus.x = Mathf.Clamp(Focus.x, -HalfExtent, HalfExtent);
            Focus.z = Mathf.Clamp(Focus.z, -HalfExtent, HalfExtent);
            Focus.y = 0f;
        }

        private void ApplyTransform()
        {
            // Exponential smoothing toward the target distance/yaw keeps zoom and rotation
            // feeling analog instead of steppy; Focus/Pitch stay instant for responsiveness.
            if (!_smoothInit)
            {
                _smoothInit = true;
                _smoothDistance = Distance;
                _smoothYaw = Yaw;
            }
            float t = SmoothFactor;
            _smoothDistance = Mathf.Lerp(_smoothDistance, Distance, t);
            _smoothYaw = Mathf.Lerp(_smoothYaw, Yaw, t);
            Quaternion rot = Quaternion.Euler(Pitch, _smoothYaw, 0f);
            transform.rotation = rot;
            transform.position = Focus - rot * Vector3.forward * _smoothDistance;
            if (FocusHeight != 0f) transform.position += Vector3.up * FocusHeight;
            // Rate-limiting this correction would leave the view beneath the surface.
            transform.position = ClampAboveGround(transform.position);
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
            float groundAtFocus = terrain.SampleHeight(new Vector2(Focus.x, Focus.z));
            float minY = Mathf.Max(groundAtCam, groundAtFocus) + GroundClearance;
            position.y = Mathf.Max(position.y, minY);
            return position;
        }

        // ---- Additive minimap support (read-only; existing behavior above is untouched) ----

        // Ground intersections of the camera's four corner rays with the y=0 plane, ordered
        // TL, TR, BR, BL (viewport corners (0,1) (1,1) (1,0) (0,0)). Returns false and leaves
        // the array untouched when the Camera component or any ray can't hit the ground plane.
        public bool TryGetGroundFootprint(Vector3[] corners)
        {
            if (corners == null || corners.Length < 4) return false;
            var cam = _cam != null ? _cam : GetComponent<Camera>();
            if (cam == null) return false;
            bool a = GroundHit(cam.ViewportPointToRay(new Vector3(0f, 1f, 0f)), out corners[0]);
            bool b = GroundHit(cam.ViewportPointToRay(new Vector3(1f, 1f, 0f)), out corners[1]);
            bool c = GroundHit(cam.ViewportPointToRay(new Vector3(1f, 0f, 0f)), out corners[2]);
            bool d = GroundHit(cam.ViewportPointToRay(new Vector3(0f, 0f, 0f)), out corners[3]);
            return a && b && c && d;
        }

        private static bool GroundHit(Ray ray, out Vector3 point)
        {
            point = Vector3.zero;
            if (Mathf.Abs(ray.direction.y) < 1e-5f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t <= 0f) return false;
            point = ray.origin + ray.direction * t;
            return true;
        }
    }
}