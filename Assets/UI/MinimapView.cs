using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;

namespace AncientWarfare.UI
{
    // Bottom-right square minimap: one cached terrain texture (rebuilt only when the battle's
    // terrain instance changes), formation dots, blinking red halos on live attack targets,
    // gold rings on the selection, the camera ground footprint trapezoid, deployment zone and
    // 2px gold border. Click/drag pans the RtsCamera; the pointer is shielded from world input
    // via BlocksPointer (wired into BattleBootstrap.BlocksWorldInput by BattleHudView) and
    // camera edge-scroll/drag/wheel are muted through RtsCamera.HudPointerActive.
    // Presentation-only: reads the sim, never mutates it. No per-frame allocations.
    public class MinimapView : MonoBehaviour
    {
        private BattleBootstrap _b;

        // Layout constants. UnitCardsView calls ComputeMapRect to reserve the bottom-right.
        internal const int MapSize = 190; // outer square, gold border included
        internal const int MapMargin = 8;
        private const int Border = 2;
        private const int TexSize = 128;   // crisp Rome II battlefield radar bake

        private static readonly Color GoldAccent = new Color(0.85f, 0.68f, 0.32f);
        private static readonly Color BackDark = new Color(0.06f, 0.05f, 0.04f, 0.96f);
        // Defensive surface tone (grass olive) mirrored from TerrainView.FallbackSurface so an
        // unknown/out-of-range surface id or missing effects never bakes a gray/blank minimap.
        private static readonly Color FallbackSurface = new Color(0.36f, 0.42f, 0.22f, 1f);
        private static readonly Color EnemyDot = new Color(0.92f, 0.25f, 0.20f);
        private static readonly Color FrustumLine = new Color(0.92f, 0.80f, 0.45f, 0.85f);
        private static readonly Color ZoneAFill = new Color(0.85f, 0.68f, 0.32f, 0.12f);
        private static readonly Color ZoneBFill = new Color(0.85f, 0.35f, 0.28f, 0.08f);
        private static readonly Color ZoneBLine = new Color(0.85f, 0.35f, 0.28f, 0.60f);

        private Texture2D _tex;
        private Color32[] _pixels;
        private BattleTerrain _terrain;   // battle-scoped reference: change triggers rebuild
        private TerrainEffects _effects;
        private float _half = 30f;
        private bool _draggingMap;

        private readonly List<int> _haloIds = new List<int>();
        private readonly Vector3[] _footprint = new Vector3[4];
        private LiveBounds[] _boundsCache = new LiveBounds[8];

        // One cached unit-circle sprite drawn as a single quad instead of 12 small quads per
        // ring; created lazily under OnGUI and reused for the whole session (no per-frame work).
        private Texture2D _ringTex;
        private const int RingTexSize = 16;
        private GUIStyle _radarBtnStyle;
        private static readonly GUIContent TacticalBtnContent = new GUIContent("T", "Tactical map view");
        private static readonly GUIContent FreeCamBtnContent = new GUIContent("F", "Toggle free camera mode (F)");

        // White alpha ring sprite: alpha fades toward the centre so a stretched quad reads as a
        // ring under GUI.color tint. Replaces the old 12-quad DrawRing so each marker costs one
        // draw call instead of twelve.
        private Texture2D EnsureRingTexture()
        {
            if (_ringTex != null) return _ringTex;
            var px = new Color32[RingTexSize * RingTexSize];
            float mid = (RingTexSize - 1) * 0.5f;
            float outer = mid;
            float inner = mid - 2.2f;
            for (int y = 0; y < RingTexSize; y++)
            {
                for (int x = 0; x < RingTexSize; x++)
                {
                    float dx = x - mid, dy = y - mid;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(outer - d) * Mathf.Clamp01(d - inner);
                    px[y * RingTexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }
            _ringTex = new Texture2D(RingTexSize, RingTexSize, TextureFormat.RGBA32, false);
            _ringTex.wrapMode = TextureWrapMode.Clamp;
            _ringTex.filterMode = FilterMode.Bilinear;
            _ringTex.SetPixels32(px);
            _ringTex.Apply(false, false);
            return _ringTex;
        }

        internal static Rect ComputeMapRect() => ComputeMapRectFor(Screen.width, Screen.height);

        // Resolution-parameterised form: the card grid, the detail panel and the command dock
        // all reserve this square, so geometry checks can run at a target resolution instead of
        // depending on the live window.
        public static Rect ComputeMapRectFor(int screenWidth, int screenHeight)
            => new Rect(screenWidth - MapMargin - MapSize, screenHeight - MapMargin - MapSize, MapSize, MapSize);

        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        private void OnDisable()
        {
            // Never leave the camera muted if the view disappears mid-hover.
            ClearPointer();
        }

        private void OnDestroy()
        {
            if (_tex != null) Destroy(_tex);
            _tex = null;
            _pixels = null;
            if (_ringTex != null) Destroy(_ringTex);
            _ringTex = null;
        }

        // HudPointerActive is managed centrally by BattleHudView across all HUD chrome;
        // MinimapView only cleans up drag state on disable.
        private void Update() { }

        private void ClearPointer()
        {
            if (_b != null && _b.Camera != null) _b.Camera.HudPointerActive = false;
            _draggingMap = false;
        }

        // Pointer gate for BlocksWorldInput (screen coords, y measured from the bottom).
        public bool BlocksPointer(Vector2 screenPoint)
        {
            if (_b == null || _b.MenuVisible || _b.HudHidden || _b.Flow == null || _b.Flow.IsEnd()) return false;
            if (_b.Sim == null || _b.Sim.Services == null || _b.Sim.Services.Terrain == null) return false;
            Vector2 gui = new Vector2(screenPoint.x, Screen.height - screenPoint.y);
            Rect outer = ComputeMapRect();
            outer.x -= 3f; outer.y -= 3f; outer.width += 6f; outer.height += 6f;
            return outer.Contains(gui);
        }

        private void OnGUI()
        {
            if (_b == null || _b.Sim == null || _b.Sim.FormationSystem == null || _b.Flow == null) return;
            if (_b.MenuVisible || _b.HudHidden || _b.Flow.IsEnd()) return;
            if (_b.Sim.Services == null || _b.Sim.Services.Terrain == null) return;

            RebuildIfNeeded();
            if (_tex == null) return;

            Rect outer = ComputeMapRect();
            Rect inner = new Rect(outer.x + Border, outer.y + Border,
                outer.width - Border * 2f, outer.height - Border * 2f);

            // GUI.color/depth/enabled/matrix are process-wide: a modal panel or a rotated map
            // line must never leak into another view's pass.
            Color prevColor = GUI.color;
            int prevDepth = GUI.depth;
            bool prevEnabled = GUI.enabled;
            Matrix4x4 prevMatrix = GUI.matrix;
            try
            {
                // A modal panel owns the pointer: keep drawing the map, refuse its input.
                if (_b.UiModalOpen) GUI.enabled = false;

                // Backdrop is a dark tint, but GUI.color is a global multiply for every DrawTexture.
                // Reset to white before blitting the cached terrain or it renders at ~6% brightness
                // (this was the black-minimap bug).
                GUI.color = BackDark;
                GUI.DrawTexture(outer, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.DrawTexture(inner, _tex, ScaleMode.StretchToFill, false);

                if (_b.Flow.IsDeploy()) DrawDeploymentZones(inner);
                if (_b.Flow.HasObjective)
                {
                    Vector2 objective = _b.Flow.Objective;
                    DrawRing(MapPoint(inner, objective.x, objective.y), 8f, GoldAccent);
                    GUI.color = Color.white;
                }
                DrawSiegeMarkers(inner);
                DrawUnitMarkers(inner);
                DrawFrustum(inner);
                RomanTheme.Frame(outer, Border);
                RomanTheme.CornerBrackets(outer, 10f, 1.5f, 3f);
                GUI.color = Color.white;
                DrawRadarToggles(outer);

                if (!_b.UiModalOpen) HandleMapInput(inner);
                else _draggingMap = false;
            }
            finally
            {
                GUI.matrix = prevMatrix;
                GUI.color = prevColor;
                GUI.depth = prevDepth;
                GUI.enabled = prevEnabled;
            }
        }

        // ---- cached terrain bake --------------------------------------------------

        private void RebuildIfNeeded()
        {
            var terrain = _b.Sim.Services.Terrain;
            var effects = _b.Sim.Services.Effects;
            if (terrain == null) return;
            if (ReferenceEquals(terrain, _terrain) && ReferenceEquals(effects, _effects)) return;

            _terrain = terrain;
            _effects = effects;
            _half = terrain.HalfExtent > 0f ? terrain.HalfExtent : 30f;
            if (_tex == null)
            {
                _tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
                _tex.wrapMode = TextureWrapMode.Clamp;
                _tex.filterMode = FilterMode.Bilinear;
                _pixels = new Color32[TexSize * TexSize];
            }
            BuildTerrainPixels();
            _tex.SetPixels32(_pixels);
            _tex.Apply(false, false);
        }

        // Same warm surface palette + height tint as TerrainView (its copy is private and
        // Presentation cannot reference UI, so the values are mirrored); lightly darkens
        // blocked cells so structures read at a glance. Row 0 = world -Z edge (south).
        private void BuildTerrainPixels()
        {
            float half = _half;
            float span = 2f * half;
            for (int ty = 0; ty < TexSize; ty++)
            {
                float wz = -half + (ty + 0.5f) / TexSize * span;
                for (int tx = 0; tx < TexSize; tx++)
                {
                    float wx = -half + (tx + 0.5f) / TexSize * span;
                    Color c = GroundColor(wx, wz);
                    _pixels[ty * TexSize + tx] = new Color32(
                        (byte)(Mathf.Clamp01(c.r) * 255f),
                        (byte)(Mathf.Clamp01(c.g) * 255f),
                        (byte)(Mathf.Clamp01(c.b) * 255f), 255);
                }
            }
        }

        private Color GroundColor(float wx, float wz)
        {
            Vector2 w = new Vector2(wx, wz);
            int surf = _effects != null ? _effects.SurfaceAt(w) : 0;
            Color c;
            switch ((BattlefieldDefinition.SurfaceType)surf)
            {
                case BattlefieldDefinition.SurfaceType.Road: c = new Color(0.45f, 0.38f, 0.28f); break;
                case BattlefieldDefinition.SurfaceType.Rock: c = new Color(0.42f, 0.40f, 0.37f); break;
                case BattlefieldDefinition.SurfaceType.Sand: c = new Color(0.62f, 0.55f, 0.38f); break;
                case BattlefieldDefinition.SurfaceType.Forest: c = new Color(0.22f, 0.30f, 0.16f); break;
                case BattlefieldDefinition.SurfaceType.Water: c = new Color(0.20f, 0.32f, 0.38f); break;
                case BattlefieldDefinition.SurfaceType.Ford: c = new Color(0.55f, 0.50f, 0.35f); break;
                case BattlefieldDefinition.SurfaceType.Dirt: c = new Color(0.40f, 0.32f, 0.22f); break;
                default: c = FallbackSurface; break; // Grass / unknown id — never gray/blank
            }
            float tint = _terrain != null
                ? Mathf.Clamp(_terrain.SampleHeight(w) * 0.02f, -0.06f, 0.08f)
                : 0f;
            c.r += tint; c.g += tint; c.b += tint;
            if (_terrain != null && _terrain.BlockedAt(w)) { c.r *= 0.66f; c.g *= 0.64f; c.b *= 0.60f; }
            c.a = 1f;
            return c;
        }

        // ---- world <-> map conversion -----------------------------------------------

        private Vector2 MapPoint(Rect inner, float wx, float wz)
        {
            float nx = (wx + _half) / (2f * _half);
            float ny = (wz + _half) / (2f * _half);
            return new Vector2(inner.x + Mathf.Clamp01(nx) * inner.width,
                               inner.y + (1f - Mathf.Clamp01(ny)) * inner.height);
        }

        private Vector3 MapToWorld(Vector2 gui, Rect inner)
        {
            float nx = Mathf.Clamp01((gui.x - inner.x) / Mathf.Max(1f, inner.width));
            float ny = Mathf.Clamp01((gui.y - inner.y) / Mathf.Max(1f, inner.height));
            return new Vector3(nx * 2f * _half - _half, 0f, (1f - ny) * 2f * _half - _half);
        }

        // ---- interaction ----------------------------------------------------------------

        private void HandleMapInput(Rect inner)
        {
            Event e = Event.current;
            if (e == null || _b.Camera == null) return;
            if (_b.UiModalOpen) { _draggingMap = false; return; } // modal panels own the pointer
            if (!inner.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseUp && e.button == 0) _draggingMap = false;
                return;
            }
            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0:
                    _draggingMap = true;
                    _b.Camera.FocusOn(MapToWorld(e.mousePosition, inner));
                    e.Use();
                    break;
                case EventType.MouseDrag when e.button == 0 && _draggingMap:
                    // Continuous drag moves 1:1 instantly instead of resetting a tween every pixel.
                    _b.Camera.FocusInstant(MapToWorld(e.mousePosition, inner));
                    e.Use();
                    break;
                case EventType.MouseUp when e.button == 0:
                    _draggingMap = false;
                    break;
                case EventType.ScrollWheel:
                    e.Use(); // the map owns the wheel; zoom stays off while over it
                    break;
            }
        }

        // ---- overlays ---------------------------------------------------------------------

        private void DrawDeploymentZones(Rect inner)
        {
            var def = _b.MapDef;
            if (def == null) return;
            DrawWorldRect(inner, def.DeploymentZoneA, def.DeploymentHalfExtent,
                _b.IsOpponentTeam(0) ? ZoneBFill : ZoneAFill, _b.IsOpponentTeam(0) ? ZoneBLine : GoldAccent);
            DrawWorldRect(inner, def.DeploymentZoneB, def.DeploymentHalfExtent,
                _b.IsPlayerTeam(1) ? ZoneAFill : ZoneBFill, _b.IsPlayerTeam(1) ? GoldAccent : ZoneBLine);
        }

        private void DrawWorldRect(Rect inner, Vector2 center, Vector2 halfExt, Color fill, Color line)
        {
            Vector2 a = MapPoint(inner, center.x - halfExt.x, center.y - halfExt.y);
            Vector2 b = MapPoint(inner, center.x + halfExt.x, center.y + halfExt.y);
            Rect r = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            GUI.color = fill;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            DrawOutline(r, 1f, line);
        }

        private void DrawUnitMarkers(Rect inner)
        {
            var forms = _b.Sim.FormationSystem.Formations;
            if (forms == null) return;
            int count = forms.Count;

            // FormationLiveBounds rescans every member, so cache one entry per formation for this
            // draw and reuse it for halos, dots and rings. Reused buffer: no per-frame allocation.
            if (_boundsCache.Length < count) System.Array.Resize(ref _boundsCache, Mathf.Max(count, 8));
            for (int i = 0; i < count; i++)
                _boundsCache[i] = forms[i] != null ? _b.Sim.FormationLiveBounds(i) : default;

            // Pass 1: blinking red halos over live attack targets (deduped).
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);
            _haloIds.Clear();
            for (int i = 0; i < count; i++)
            {
                var f = forms[i];
                if (f == null || !_b.IsPlayerTeam(f.Team) || f.AttackTargetId < 0 || f.AttackTargetId >= count) continue;
                if (_haloIds.Contains(f.AttackTargetId)) continue;
                LiveBounds tb = _boundsCache[f.AttackTargetId];
                if (tb.Alive <= 0) continue;
                _haloIds.Add(f.AttackTargetId);
                Vector2 p = MapPoint(inner, tb.Center.x, tb.Center.z);
                DrawRing(p, 7f + 2.5f * pulse, new Color(0.95f, 0.22f, 0.15f, 0.45f + 0.4f * pulse));
            }

            // Pass 2: Rome II oriented unit rectangles (shows facing direction at a glance).
            for (int i = 0; i < count; i++)
            {
                var f = forms[i];
                if (f == null) continue;
                LiveBounds b = _boundsCache[i];
                if (b.Alive <= 0) continue;
                Vector2 p = MapPoint(inner, b.Center.x, b.Center.z);
                Matrix4x4 savedM = GUI.matrix;
                GUIUtility.RotateAroundPivot(f.Yaw * Mathf.Rad2Deg, p);
                GUI.color = _b.IsOpponentTeam(f.Team) ? EnemyDot : f.Color;
                GUI.DrawTexture(new Rect(p.x - 4.0f, p.y - 2.0f, 8.0f, 4.0f), Texture2D.whiteTexture);
                GUI.matrix = savedM;
                if (_b.IsPlayerTeam(f.Team) && _b.IsSelected(i)) DrawRing(p, 5.2f, GoldAccent);
            }
            GUI.color = Color.white;
        }

        // Draw siege gate integrity indicators and battering ram diamonds on the tactical radar.
        private void DrawSiegeMarkers(Rect inner)
        {
            var structures = _b.Sim.Services?.Structures;
            var siege = _b.Sim.Siege;
            if (structures != null && siege != null && structures.GateCount > 0)
            {
                for (int i = 0; i < structures.Count; i++)
                {
                    if (!structures.IsGate(i)) continue;
                    Vector2 gp = structures.GatePosition(i);
                    Vector2 p = MapPoint(inner, gp.x, gp.y);
                    int stage = siege.GateStage(i);
                    if (stage == 3)
                    {
                        DrawRing(p, 4.5f, new Color(0.42f, 0.92f, 0.42f, 0.90f));
                    }
                    else
                    {
                        Color gc = stage == 2 ? new Color(0.95f, 0.28f, 0.20f)
                                 : stage == 1 ? new Color(0.96f, 0.72f, 0.22f)
                                 : GoldAccent;
                        GUI.color = gc;
                        GUI.DrawTexture(new Rect(p.x - 3f, p.y - 3f, 6f, 6f), Texture2D.whiteTexture);
                    }
                }
            }
            if (siege != null && siege.Rams.Count > 0)
            {
                for (int r = 0; r < siege.Rams.Count; r++)
                {
                    var ram = siege.Rams[r];
                    if (!ram.Active) continue;
                    Vector2 p = MapPoint(inner, ram.Position.x, ram.Position.z);
                    Matrix4x4 savedM = GUI.matrix;
                    GUIUtility.RotateAroundPivot(45f, p);
                    GUI.color = ram.Team == _b.PlayerTeam ? new Color(1f, 0.85f, 0.30f) : EnemyDot;
                    GUI.DrawTexture(new Rect(p.x - 3.5f, p.y - 3.5f, 7f, 7f), Texture2D.whiteTexture);
                    GUI.matrix = savedM;
                }
            }
            GUI.color = Color.white;
        }

        // Compact Rome II camera/radar mini-buttons tucked cleanly inside the top-right corner of the frame.
        private void DrawRadarToggles(Rect outer)
        {
            if (_b.Camera == null || _b.UiModalOpen) return;
            if (_radarBtnStyle == null)
            {
                _radarBtnStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(0, 0, 0, 0),
                };
                _radarBtnStyle.normal.textColor = RomanTheme.Cream;
                _radarBtnStyle.hover.textColor = RomanTheme.Gold;
            }

            Rect tBtn = new Rect(outer.xMax - 22f, outer.y + 4f, 18f, 18f);
            Rect fBtn = new Rect(outer.xMax - 42f, outer.y + 4f, 18f, 18f);

            GUI.color = _b.Camera.Tactical ? RomanTheme.Gold : new Color(0.16f, 0.13f, 0.10f, 0.88f);
            if (GUI.Button(tBtn, TacticalBtnContent, _radarBtnStyle))
                _b.Camera.ToggleTactical();

            GUI.color = _b.Camera.FreeCameraMode ? RomanTheme.Gold : new Color(0.16f, 0.13f, 0.10f, 0.88f);
            if (GUI.Button(fBtn, FreeCamBtnContent, _radarBtnStyle))
            {
                _b.Camera.ToggleFreeCamera();
                GameSettings.CameraStyleSetting = _b.Camera.FreeCameraMode
                    ? GameSettings.CameraStyle.Free
                    : (_b.Camera.ClassicMode ? GameSettings.CameraStyle.Classic : GameSettings.CameraStyle.Standard);
            }
            GUI.color = Color.white;
        }

        private void DrawFrustum(Rect inner)
        {
            var cam = _b.Camera;
            if (cam == null || !cam.gameObject.activeInHierarchy) return;
            if (!cam.TryGetGroundFootprint(_footprint)) return;
            Vector2 tl = MapPoint(inner, _footprint[0].x, _footprint[0].z);
            Vector2 tr = MapPoint(inner, _footprint[1].x, _footprint[1].z);
            Vector2 br = MapPoint(inner, _footprint[2].x, _footprint[2].z);
            Vector2 bl = MapPoint(inner, _footprint[3].x, _footprint[3].z);
            DrawMapLine(tl, tr, FrustumLine, 1.5f);
            DrawMapLine(tr, br, FrustumLine, 1.5f);
            DrawMapLine(br, bl, FrustumLine, 1.5f);
            DrawMapLine(bl, tl, FrustumLine, 1.5f);
        }

        // ---- primitive helpers ----------------------------------------------------------------

        private static void DrawOutline(Rect r, float w, Color? color = null)
        {
            GUI.color = color ?? GoldAccent;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, w), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - w, r.width, w), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y + w, w, r.height - w * 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - w, r.y + w, w, r.height - w * 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void DrawRing(Vector2 center, float radius, Color color)
        {
            var tex = EnsureRingTexture();
            if (tex == null) return;
            GUI.color = color;
            float d = radius * 2f;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, d, d), tex);
            GUI.color = Color.white;
        }

        private static void DrawMapLine(Vector2 a, Vector2 b, Color color, float width)
        {
            if ((b - a).sqrMagnitude < 0.01f) return;
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            Matrix4x4 saved = GUI.matrix;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(ang, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, Vector2.Distance(a, b), width),
                Texture2D.whiteTexture);
            GUI.matrix = saved;
            GUI.color = Color.white;
        }
    }
}
