using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Enemy hover feedback: a small sword over the enemy group under the cursor, a pulsing red
    // ground ring, and a name/alive label. Also swaps the mouse cursor to a sword while a valid
    // attack target is hovered. Presentation only; right-click still routes through BattleBootstrap.
    public class EnemyHoverView : MonoBehaviour
    {
        private BattleBootstrap _b;
        private Camera _cam;
        private SpriteRenderer _sword;
        private LineRenderer _ring;
        private Texture2D _swordTex;
        private Texture2D _cursorTex;
        private GUIStyle _labelStyle;
        private bool _cursorActive;
        private int _hovered = -1;
        private const int RingSegments = 48;
        private readonly Vector3[] _ringPts = new Vector3[RingSegments];

        private static readonly Color Red = new Color(0.80f, 0.34f, 0.30f, 0.70f);
        private static readonly Color Gold = new Color(0.90f, 0.78f, 0.40f, 0.80f);

        private void Awake()
        {
            _b = GetComponentInParent<BattleBootstrap>();
            if (_b == null) return;

            _swordTex = MakeSwordTexture(32);
            _cursorTex = MakeSwordTexture(32);
            // This component lives on the battle root; only the icon may billboard and pulse.
            var swordGo = new GameObject("EnemyHoverSword");
            swordGo.transform.SetParent(transform, false);
            _sword = swordGo.AddComponent<SpriteRenderer>();
            _sword.sprite = Sprite.Create(_swordTex, new Rect(0, 0, _swordTex.width, _swordTex.height),
                new Vector2(0.5f, 0.5f), 16f);
            _sword.material = new Material(Shader.Find("Sprites/Default"));
            _sword.sortingOrder = 20;
            _sword.enabled = false;

            var ringGo = new GameObject("HoverRing");
            ringGo.transform.SetParent(transform, false);
            _ring = ringGo.AddComponent<LineRenderer>();
            _ring.useWorldSpace = true;
            _ring.loop = true;
            _ring.positionCount = RingSegments;
            _ring.widthMultiplier = 0.11f;
            _ring.numCornerVertices = 4;
            _ring.numCapVertices = 4;
            _ring.material = new Material(Shader.Find("Sprites/Default"));
            _ring.enabled = false;

            _labelStyle = null;
        }

        private void LateUpdate()
        {
            if (_b == null || _b.Sim == null) { Hide(); return; }
            if (_b.UiModalOpen || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd() || !Application.isFocused) { Hide(); return; }
            if (_b.FormationGestureActive) { Hide(); return; }
            if (_b.SelectedFormations == null || _b.SelectedFormations.Count == 0) { Hide(); return; }
            if (!GameSettings.ShowAttackCursor) { Hide(); return; }
            if (_b.BlocksWorldInput != null && _b.BlocksWorldInput(Input.mousePosition)) { Hide(); return; }
            if (_b.Camera == null) { Hide(); return; }
            _cam = _b.Camera.GetComponent<Camera>();
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) { Hide(); return; }
            if (!_b.RaycastGround(Input.mousePosition, out Vector3 world)) { Hide(); return; }

            // Hover uses the same nearest-formation predicate as a plain right-click, so the red
            // attack feedback never appears for a point that would actually issue a ground order.
            int fid = _b.FormationAtWorld(world);
            if (fid < 0 || fid >= _b.Sim.FormationSystem.Formations.Count
                || !_b.IsOpponentTeam(_b.Sim.FormationSystem.Formations[fid].Team)) { Hide(); return; }

            LiveBounds bounds = _b.Sim.FormationLiveBounds(fid);
            if (bounds.Alive == 0) { Hide(); return; }
            _hovered = fid;

            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            float ground = terrain != null ? terrain.SampleHeight(new Vector2(bounds.Center.x, bounds.Center.z)) : 0f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.5f);

            _sword.enabled = true;
            _sword.transform.position = new Vector3(bounds.Center.x, ground + 2.4f, bounds.Center.z);
            _sword.transform.rotation = _cam.transform.rotation;
            float s = 0.72f + 0.05f * pulse;
            _sword.transform.localScale = new Vector3(s, s, 1f);
            _sword.color = Color.Lerp(Red, Gold, pulse * 0.35f);

            _ring.enabled = true;
            float r = Mathf.Max(1.5f, bounds.Radius + 0.4f);
            for (int k = 0; k < _ringPts.Length; k++)
            {
                float a = k / (float)_ringPts.Length * Mathf.PI * 2f;
                float x = bounds.Center.x + Mathf.Cos(a) * r;
                float z = bounds.Center.z + Mathf.Sin(a) * r;
                float y = terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f;
                _ringPts[k] = new Vector3(x, y + 0.12f, z);
            }
            _ring.positionCount = _ringPts.Length;
            _ring.SetPositions(_ringPts);
            Color rc = Color.Lerp(Red, Gold, pulse * 0.5f);
            rc.a = 0.65f + 0.08f * pulse;
            _ring.startColor = rc;
            _ring.endColor = rc;
            _ring.enabled = true;

            if (!_cursorActive)
            {
                Cursor.SetCursor(_cursorTex, new Vector2(_cursorTex.width * 0.5f, 4f), CursorMode.Auto);
                _cursorActive = true;
            }
        }

        private void Hide()
        {
            _hovered = -1;
            if (_sword != null) _sword.enabled = false;
            if (_ring != null) _ring.enabled = false;
            if (_cursorActive)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                _cursorActive = false;
            }
        }

        private void OnGUI()
        {
            if (_hovered < 0 || _b == null || _b.Sim == null || _cam == null || _sword == null || !_sword.enabled) return;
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
                _labelStyle.normal.textColor = new Color(1f, 0.93f, 0.80f, 0.96f);
            }

            LiveBounds bounds = _b.Sim.FormationLiveBounds(_hovered);
            if (bounds.Alive == 0) return;
            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            float ground = terrain != null ? terrain.SampleHeight(new Vector2(bounds.Center.x, bounds.Center.z)) : 0f;
            Vector3 sp = _cam.WorldToScreenPoint(new Vector3(bounds.Center.x, ground + 3.5f, bounds.Center.z));
            if (sp.z <= 0f) return;

            string name = _hovered < _b.Sim.FormationDefs.Count && _b.Sim.FormationDefs[_hovered] != null
                ? _b.Sim.FormationDefs[_hovered].UnitName
                : "Enemy";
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
                GUI.color = new Color(0.11f, 0.06f, 0.045f, 0.86f);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = new Color(0.88f, 0.36f, 0.28f, 0.65f);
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
            if (_cursorActive)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                _cursorActive = false;
            }
            if (_sword != null)
            {
                if (_sword.sprite != null) Destroy(_sword.sprite);
                if (_sword.material != null) Destroy(_sword.material);
            }
            if (_ring != null && _ring.material != null) Destroy(_ring.material);
            if (_swordTex != null) Destroy(_swordTex);
            if (_cursorTex != null) Destroy(_cursorTex);
        }

        // Small warm steel sword, drawn in code (no texture asset).
        private static Texture2D MakeSwordTexture(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = Color.clear;
            Color steel = new Color(0.86f, 0.88f, 0.90f, 1f);
            Color edge = new Color(0.62f, 0.66f, 0.70f, 1f);
            Color gold = new Color(0.82f, 0.62f, 0.26f, 1f);
            Color grip = new Color(0.34f, 0.20f, 0.10f, 1f);

            int cx = n / 2;
            // Blade (vertical), tip at the top.
            for (int y = n / 4; y < n - 4; y++)
            {
                int half = y > n - 8 ? 1 : 2;
                for (int x = cx - half; x <= cx + half; x++)
                    px[y * n + x] = (x == cx - half || x == cx + half) ? edge : steel;
            }
            // Tip.
            for (int y = n - 4; y < n - 1; y++)
            {
                int half = Mathf.Max(0, (n - 1 - y) / 2);
                for (int x = cx - half; x <= cx + half; x++) px[y * n + x] = steel;
            }
            // Crossguard.
            for (int y = n / 4 - 2; y < n / 4 + 1; y++)
                for (int x = cx - 7; x <= cx + 7; x++) px[y * n + x] = gold;
            // Grip.
            for (int y = 3; y < n / 4 - 2; y++)
                for (int x = cx - 1; x <= cx + 1; x++) px[y * n + x] = grip;
            // Pommel.
            for (int y = 1; y < 3; y++)
                for (int x = cx - 2; x <= cx + 2; x++) px[y * n + x] = gold;

            tex.SetPixels(px);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();
            return tex;
        }
    }
}