using UnityEngine;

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
        public float MaxDistance = 90f;
        public float PanSpeed = 24f;
        public float ZoomSpeed = 6f;
        public float RotateSpeed = 90f;
        public float HalfExtent = 30f;
        public bool EdgeScroll = true;
        public float EdgeSize = 12f;

        private Camera _cam;
        private Vector3 _lastMouse;
        private bool _dragging;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = gameObject.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.Skybox;
            _cam.fieldOfView = 50f;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 400f;
        }

        public void FocusOn(Vector3 point)
        {
            Focus = new Vector3(point.x, 0f, point.z);
            ClampFocus();
        }

        private void LateUpdate()
        {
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

        private void ClampFocus()
        {
            Focus.x = Mathf.Clamp(Focus.x, -HalfExtent, HalfExtent);
            Focus.z = Mathf.Clamp(Focus.z, -HalfExtent, HalfExtent);
            Focus.y = 0f;
        }

        private void ApplyTransform()
        {
            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            transform.rotation = rot;
            transform.position = Focus - rot * Vector3.forward * Distance;
        }
    }
}