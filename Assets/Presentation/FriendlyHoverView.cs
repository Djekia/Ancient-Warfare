using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Own-formation hover feedback: a thin pale-blue ground ring and a name/alive label under
    // the cursor. Selected formations keep their gold ring, and an attackable enemy under the
    // cursor keeps the red EnemyHoverView feedback, so the two hover states never stack.
    public class FriendlyHoverView : MonoBehaviour
    {
        private const int RingSegments = 48;
        private const float RingWidth = 0.07f;
        private const float RadiusPad = 0.25f;
        private const float MinRadius = 1.2f;

        private static readonly Color Hover = new Color(0.66f, 0.88f, 1f, 0.78f);

        private readonly Vector3[] _ringPts = new Vector3[RingSegments];
        private BattleBootstrap _b;
        private Camera _cam;
        private LineRenderer _ring;
        private GUIStyle _labelStyle;
        private int _hovered = -1;

        private void Awake()
        {
            _b = GetComponentInParent<BattleBootstrap>();
            if (_b == null) return;

            var ringGo = new GameObject("FriendlyHoverRing");
            ringGo.transform.SetParent(transform, false);
            _ring = ringGo.AddComponent<LineRenderer>();
            _ring.useWorldSpace = true;
            _ring.loop = true;
            _ring.positionCount = RingSegments;
            _ring.widthMultiplier = RingWidth;
            _ring.numCornerVertices = 4;
            _ring.numCapVertices = 4;
            _ring.material = new Material(Shader.Find("Sprites/Default"));
            _ring.startColor = Hover;
            _ring.endColor = Hover;
            _ring.enabled = false;
        }

        private void LateUpdate()
        {
            if (!CanShow(out Vector3 world))
            {
                Hide();
                return;
            }
            Refresh(world);
        }

        private bool CanShow(out Vector3 world)
        {
            world = Vector3.zero;
            if (_b == null || _b.Sim == null || _b.Camera == null) return false;
            if (_b.UiModalOpen || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd()) return false;
            if (_b.FormationGestureActive || !Application.isFocused) return false;
            if (_b.BlocksWorldInput != null && _b.BlocksWorldInput(Input.mousePosition)) return false;
            return _b.RaycastGround(Input.mousePosition, out world);
        }

        // Kept separate from LateUpdate so the presentation decision can be exercised without
        // depending on batch-mode focus or a physical mouse position.
        private void Refresh(Vector3 world)
        {
            if (_b == null || _b.Sim == null)
            {
                Hide();
                return;
            }

            int fid = _b.FormationAtWorld(world);
            var forms = _b.Sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count || !_b.IsPlayerTeam(forms[fid].Team)) { Hide(); return; }
            if (_b.Sim.AliveCount(fid) <= 0 || _b.IsSelected(fid)) { Hide(); return; }
            if (_b.SelectedFormations.Count > 0)
            {
                int picked = _b.FormationAtWorld(world);
                if (picked >= 0 && picked < forms.Count && !_b.IsPlayerTeam(forms[picked].Team))
                {
                    Hide();
                    return;
                }
            }

            LiveBounds bounds = _b.Sim.FormationLiveBounds(fid);
            if (bounds.Alive == 0)
            {
                Hide();
                return;
            }

            _hovered = fid;
            _cam = _b.Camera != null ? _b.Camera.GetComponent<Camera>() : Camera.main;
            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            float r = Mathf.Max(MinRadius, bounds.Radius + RadiusPad);
            for (int k = 0; k < _ringPts.Length; k++)
            {
                float a = k / (float)_ringPts.Length * Mathf.PI * 2f;
                float x = bounds.Center.x + Mathf.Cos(a) * r;
                float z = bounds.Center.z + Mathf.Sin(a) * r;
                float y = terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f;
                _ringPts[k] = new Vector3(x, y + 0.14f, z);
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            Color c = Hover;
            c.a = 0.62f + 0.16f * pulse;
            _ring.positionCount = _ringPts.Length;
            _ring.SetPositions(_ringPts);
            _ring.startColor = c;
            _ring.endColor = c;
            _ring.enabled = true;
        }

        private void Hide()
        {
            _hovered = -1;
            if (_ring != null) _ring.enabled = false;
        }

        private void OnGUI()
        {
            if (_hovered < 0 || _b == null || _b.Sim == null || _cam == null || _ring == null || !_ring.enabled) return;
            if (_b.UiModalOpen || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd()) return;

            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(8, 8, 3, 3)
                };
                _labelStyle.normal.textColor = new Color(0.92f, 0.98f, 1f, 0.98f);
            }

            LiveBounds bounds = _b.Sim.FormationLiveBounds(_hovered);
            if (bounds.Alive == 0) return;
            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            float ground = terrain != null ? terrain.SampleHeight(new Vector2(bounds.Center.x, bounds.Center.z)) : 0f;
            Vector3 sp = _cam.WorldToScreenPoint(new Vector3(bounds.Center.x, ground + 3.2f, bounds.Center.z));
            if (sp.z <= 0f) return;

            string name = _hovered < _b.Sim.FormationDefs.Count && _b.Sim.FormationDefs[_hovered] != null
                ? _b.Sim.FormationDefs[_hovered].UnitName
                : "Formation";
            int total = _hovered < _b.Sim.FormationSystem.Formations.Count
                ? _b.Sim.FormationSystem.Formations[_hovered].MemberCount
                : 0;
            string text = name + "  " + bounds.Alive + "/" + total;
            Vector2 sz = _labelStyle.CalcSize(new GUIContent(text));
            float w = Mathf.Max(120f, sz.x + 8f);
            float h = Mathf.Max(24f, sz.y + 2f);
            float x = Mathf.Clamp(sp.x - w * 0.5f, 4f, Screen.width - w - 4f);
            float y = Mathf.Clamp(Screen.height - sp.y - h * 0.5f, 4f, Screen.height - h - 4f);
            var rect = new Rect(x, y, w, h);
            Color previousColor = GUI.color;
            try
            {
                GUI.color = new Color(0.05f, 0.08f, 0.11f, 0.86f);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = new Color(0.66f, 0.88f, 1f, 0.55f);
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 1f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(rect, text, _labelStyle);
            }
            finally
            {
                GUI.color = previousColor;
            }
        }

        private void OnDestroy()
        {
            if (_ring != null && _ring.material != null) Destroy(_ring.material);
        }
    }
}
