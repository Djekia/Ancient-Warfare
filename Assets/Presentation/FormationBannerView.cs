using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // RTW-style floating banners over every LIVING formation (both teams). Draw-only IMGUI:
    // pure GUI.Label/GUI.DrawTexture in a world-to-screen projected OnGUI, never GUI.Button,
    // so world clicks pass through and nothing is registered with BlocksWorldInput.
    //
    // Per banner: pole + team-colored flag (sim.FormationColorFor on the formation's first
    // member), class glyph (sword/bow/horse: same shapes as UnitCardsView, drawn locally so
    // this stays a Presentation type), unit short name and an alive/total strength bar that
    // turns red while routing and grays out when heavily depleted. Routing pulses the whole
    // banner red for a few seconds when it begins. Far banners fade by camera-space depth;
    // banners behind the camera (clip-space w <= 0) are skipped.
    //
    // Lives in Presentation, not Assets/UI: BuildBattle must attach it directly next to
    // EnemyHoverView and Presentation cannot reference the UI assembly.
    //
    // Styles/strings/glyph geometry are cached (per-formation, invalidated by OnBattleChanged
    // like UnitCardsView); OnGUI allocates only when a cached value actually changes.
    //
    public class FormationBannerView : MonoBehaviour
    {
        public static bool ShowBanners = true;

        private const float PoleTopWorldY = 4.4f;  // pole top above ground (world units)
        private const float PoleBaseWorldY = 0.4f; // pole bottom above ground
        private const float MinPolePx = 16f;       // screen-space pole floor (degenerate projection)
        private const float MaxPolePx = 220f;      // screen-space pole ceiling
        private const float FadeStartDist = 70f;   // camera-space depth where fading begins
        private const float FadeEndDist = 130f;    // depth at which banners disappear
        private const float RouteFlashSeconds = 3.5f;
        private const float FlagW = 104f;
        private const float MaxFlagW = 168f;
        private const float FlagH = 22f;
        private const float BarH = 5f;
        private const int MaxNameChars = 22;

        private static readonly Color TextCream = new Color(0.93f, 0.88f, 0.76f);
        private static readonly Color RouteRed = new Color(0.90f, 0.30f, 0.22f);
        private static readonly Color GlyphBack = new Color(0.055f, 0.045f, 0.035f, 0.85f);
        private static readonly Color GlyphSteel = new Color(0.86f, 0.82f, 0.70f);
        private static readonly Color GlyphWood = new Color(0.72f, 0.56f, 0.34f);
        private static readonly Color GlyphGold = new Color(0.85f, 0.68f, 0.32f);
        private static readonly Color BarBack = new Color(0.20f, 0.16f, 0.12f, 0.90f);
        private static readonly Color DepletedGray = new Color(0.56f, 0.55f, 0.51f);
        private static readonly Color FlagBack = new Color(0.06f, 0.05f, 0.04f, 0.92f);
        private static readonly Color EdgeDark = new Color(0f, 0f, 0f, 0.45f);

        private BattleBootstrap _b;
        private Camera _cam;
        private BattleTerrain _terrain;
        private GUIStyle _nameStyle;
        private readonly Dictionary<int, BannerCache> _cache = new Dictionary<int, BannerCache>();

        private sealed class BannerCache
        {
            public string Name = "?";
            public float Width = FlagW;
            public UnitClass Class = UnitClass.Infantry;
            public bool WasRouting;
            public float RouteFlashEnd; // Time.unscaledTime when the begin-routing pulse finishes
        }

        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        private void OnEnable()
        {
            if (_b != null) _b.OnBattleChanged += ClearCache;
        }

        private void OnDisable()
        {
            if (_b != null) _b.OnBattleChanged -= ClearCache;
            _cache.Clear();
        }

        private void ClearCache() => _cache.Clear();

        private void OnGUI()
        {
            if (!ShowBanners || !GameSettings.ShowFormationLabels) return;
            if (_b == null || _b.Sim == null || _b.Sim.FormationSystem == null) return;
            if (_b.UiModalOpen || _b.MenuVisible || _b.HudHidden || _b.Flow == null || _b.Flow.IsEnd()) return;
            var forms = _b.Sim.FormationSystem.Formations;
            if (forms == null) return;

            _cam = _b.Camera != null ? _b.Camera.GetComponent<Camera>() : Camera.main;
            if (_cam == null) return;
            _terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;

            EnsureStyles();

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);

            // OnGUI runs several passes per rendered frame (layout + repaint + events); snapshot
            // the per-formation sim queries once per frame so AliveCount/LiveBounds/IsRouting
            // are not re-scanned on every pass.
            if (_snapFrame != Time.frameCount) RebuildSnapshot(forms);

            for (int i = 0; i < _snaps.Count; i++)
            {
                BannerSnap snap = _snaps[i];
                FormationData f = forms[snap.Fid];
                if (f == null) continue;
                BannerCache c = GetCache(snap.Fid, _b.Sim, snap.Routing);
                DrawBanner(f, snap.Routing, pulse, c, snap.Bounds);
            }
            DrawSiegeWorldOverlays(pulse);
            GUI.color = Color.white;
        }

        // World-space floating Gate Integrity HP bars & Battering Ram prompts so players always
        // see city door durability and usable rams right on the battlefield (Rome II style).
        private void DrawSiegeWorldOverlays(float pulse)
        {
            var siege = _b.Sim.Siege;
            var structures = _b.Sim.Services?.Structures;
            if (siege == null || structures == null) return;

            // 1) Intact/damaged city gate integrity bars.
            for (int g = 0; g < structures.Count; g++)
            {
                if (!structures.IsGate(g) || structures.IsBreached(g)) continue;
                Vector2 gp = structures.GatePosition(g);
                float gy = _terrain != null ? _terrain.SampleHeight(gp) : 0f;
                Vector3 sp = _cam.WorldToScreenPoint(new Vector3(gp.x, gy + 7.2f, gp.y));
                if (sp.z <= 0.5f || sp.z > 170f) continue;
                float gx = sp.x, screenY = Screen.height - sp.y;
                if (gx < -60f || gx > Screen.width + 60f || screenY < 42f || screenY > Screen.height - 20f) continue;
                if (_b.BlocksWorldInput != null && _b.BlocksWorldInput(new Vector2(gx, sp.y))) continue;

                float frac = siege.GateHealthFraction(g);
                int stage = siege.GateStage(g);
                float w = 82f, h = 18f;
                var box = new Rect(gx - w * 0.5f, screenY - h * 0.5f, w, h);
                GUI.color = new Color(0.08f, 0.07f, 0.06f, 0.84f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                DrawOutline(box, 1f, new Color(0.88f, 0.72f, 0.44f, 0.85f));
                Color barCol = stage == 2 ? RouteRed
                             : stage == 1 ? new Color(0.95f, 0.72f, 0.24f)
                             : new Color(0.45f, 0.80f, 0.36f);
                var bar = new Rect(box.x + 3f, box.yMax - 6f, box.width - 6f, 3.5f);
                GUI.color = BarBack;
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = barCol;
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * frac, bar.height), Texture2D.whiteTexture);
                _nameStyle.normal.textColor = TextCream;
                GUI.color = Color.white;
                string lbl = "GATE " + Mathf.RoundToInt(frac * 100f) + "%";
                GUI.Label(new Rect(box.x + 4f, box.y + 1f, box.width - 8f, 12f), lbl, _nameStyle);
            }

            // 2) Active battering ram banners (shows "RAM READY" when uncrewed & usable).
            for (int r = 0; r < siege.Rams.Count; r++)
            {
                var ram = siege.Rams[r];
                if (!ram.Active) continue;
                if (!ram.IsCrewed && siege.IsNearBreachedGate(new Vector2(ram.Position.x, ram.Position.z), 8.5f))
                    continue;
                Vector3 sp = _cam.WorldToScreenPoint(ram.Position + Vector3.up * 4.8f);
                if (sp.z <= 0.5f || sp.z > 140f) continue;
                float gx = sp.x, screenY = Screen.height - sp.y;
                if (gx < -60f || gx > Screen.width + 60f || screenY < 42f || screenY > Screen.height - 20f) continue;
                if (_b.BlocksWorldInput != null && _b.BlocksWorldInput(new Vector2(gx, sp.y))) continue;

                float w = ram.IsCrewed ? 116f : 102f;
                var box = new Rect(gx - w * 0.5f, screenY - 8f, w, 16f);
                GUI.color = new Color(0.10f, 0.08f, 0.05f, 0.86f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                Color rim = !ram.IsCrewed
                    ? new Color(0.95f, 0.78f, 0.30f, 0.65f + 0.35f * pulse)
                    : new Color(0.88f, 0.72f, 0.44f, 0.85f);
                DrawOutline(box, 1.5f, rim);
                _nameStyle.normal.textColor = new Color(0.98f, 0.86f, 0.48f);
                GUI.color = Color.white;
                GUI.Label(new Rect(box.x + 4f, box.y + 1f, box.width - 8f, 14f),
                    ram.IsCrewed ? "BATTERING RAM" : "RAM (READY)", _nameStyle);
            }
        }

        // ---- per-frame snapshot (one sim scan per rendered frame, not per OnGUI pass) ----

        private struct BannerSnap { public int Fid; public bool Routing; public LiveBounds Bounds; }
        private int _snapFrame = -1;
        private readonly List<BannerSnap> _snaps = new List<BannerSnap>(32);

        private void RebuildSnapshot(System.Collections.Generic.IReadOnlyList<FormationData> forms)
        {
            _snapFrame = Time.frameCount;
            _snaps.Clear();
            for (int fid = 0; fid < forms.Count; fid++)
            {
                FormationData f = forms[fid];
                if (f == null) continue;
                if (_b.Sim.AliveCount(fid) <= 0) continue; // banners only over living formations
                LiveBounds b = _b.Sim.FormationLiveBounds(fid);
                if (b.Alive == 0) continue;
                float nearestSq = float.PositiveInfinity;
                Vector3 nearest = b.Center;
                var soldiers = _b.Sim.Soldiers;
                for (int s = 0; s < f.MemberCount; s++)
                {
                    int index = f.MemberStart + s;
                    if (!soldiers.IsAlive(index)) continue;
                    Vector3 position = soldiers.Positions[index];
                    position.y = 0f;
                    float distanceSq = (position - b.Center).sqrMagnitude;
                    if (distanceSq < nearestSq)
                    {
                        nearestSq = distanceSq;
                        nearest = position;
                    }
                }
                // Pursuit can split survivors around an empty centroid; keep the banner near a living member.
                if (nearestSq > 4f) b.Center = nearest;
                bool routing = _b.Sim.Morale != null && _b.Sim.Morale.IsRouting(fid);
                _snaps.Add(new BannerSnap { Fid = fid, Routing = routing, Bounds = b });
            }
        }

        // ---- per-formation cache (name/class once, routing transitions by change) ----

        private BannerCache GetCache(int fid, BattleSimulation sim, bool routing)
        {
            BannerCache c;
            if (_cache.TryGetValue(fid, out c))
            {
                TrackRouting(c, routing);
                return c;
            }
            c = new BannerCache();
            _cache[fid] = c;
            UnitDefinition def = fid < sim.FormationDefs.Count ? sim.FormationDefs[fid] : null;
            string raw = def != null ? def.UnitName : "?";
            c.Name = raw.Length > MaxNameChars ? raw.Substring(0, MaxNameChars) : raw;
            c.Width = _nameStyle != null
                ? Mathf.Clamp(26f + _nameStyle.CalcSize(new GUIContent(c.Name)).x + 8f, FlagW, MaxFlagW)
                : FlagW;
            c.Class = def != null ? def.UnitClass : UnitClass.Infantry;
            TrackRouting(c, routing);
            return c;
        }

        // Begin-routing edge detection drives the few-seconds red pulse; trailing edge clears it.
        private static void TrackRouting(BannerCache c, bool routing)
        {
            if (routing && !c.WasRouting)
                c.RouteFlashEnd = Time.unscaledTime + RouteFlashSeconds;
            else if (!routing) c.RouteFlashEnd = 0f;
            c.WasRouting = routing;
        }

        // ---- banner drawing (world-to-screen; draw-only) -----------------------------

        private void DrawBanner(FormationData f, bool routing, float pulse, BannerCache c, LiveBounds b)
        {
            if (b.Alive == 0) return;

            float cx = b.Center.x, cz = b.Center.z;
            float ground = _terrain != null ? _terrain.SampleHeight(new Vector2(cx, cz)) : 0f;

            Vector3 spTop = _cam.WorldToScreenPoint(new Vector3(cx, ground + PoleTopWorldY, cz));
            if (spTop.z <= 0.05f) return; // behind the camera / at the near plane

            // Distance fade on camera-space depth; hide entirely past FadeEndDist.
            float depth = spTop.z;
            if (depth >= FadeEndDist) return;
            float alpha = depth <= FadeStartDist
                ? 1f
                : 1f - Mathf.Clamp01((depth - FadeStartDist) / (FadeEndDist - FadeStartDist));
            if (alpha <= 0.015f) return;

            float gx = spTop.x;
            float gy = Screen.height - spTop.y;

            float flagW = c.Width;
            // Off-screen skips: content hangs below/right of the pole top.
            if (gx + flagW + 4f < 0f || gx - 4f > Screen.width) return;
            if (gy > Screen.height + 4f || gy + FlagH + BarH + MinPolePx + 8f < 0f) return;

            if (_b.BlocksWorldInput != null &&
                (_b.BlocksWorldInput(new Vector2(gx, spTop.y + 4f))
                 || _b.BlocksWorldInput(new Vector2(gx + flagW, spTop.y - FlagH - BarH))))
                return;

            // Pole: project the base for a grounded pole; clamp when projection degenerates.
            // Base is lower in world => smaller screen y, so the on-screen pole length is top - base.
            float poleLen = MinPolePx;
            Vector3 spBase = _cam.WorldToScreenPoint(new Vector3(cx, ground + PoleBaseWorldY, cz));
            if (spBase.z > 0.05f)
                poleLen = Mathf.Clamp(spTop.y - spBase.y, MinPolePx, MaxPolePx);

            // Team color from the formation's first member (tombstone-stable index).
            Color team = _b.Sim.FormationColorFor(f.MemberStart);

            // Red-blend: strong decaying pulse right after the route begins, mild flutter after.
            float flashStrength = routing ? Mathf.Clamp01((c.RouteFlashEnd - Time.unscaledTime) / RouteFlashSeconds) : 0f;
            float blend = routing
                ? (flashStrength > 0f ? 0.18f + 0.32f * pulse : 0.10f + 0.08f * pulse)
                : 0f;

            // Pole (wood) + gold finial above the flag.
            GUI.color = A(GlyphWood, alpha);
            GUI.DrawTexture(new Rect(gx - 1f, gy, 2f, poleLen), Texture2D.whiteTexture);
            GUI.color = A(GlyphGold, alpha);
            GUI.DrawTexture(new Rect(gx - 2.5f, gy - 3.5f, 5f, 4f), Texture2D.whiteTexture);

            // Flag: dark backing + subtle contrast scrim over bright faction flags + gold selection glow.
            bool selected = _b.IsPlayerTeam(f.Team) && _b.IsSelected(f.Id);
            var flag = new Rect(gx + 1f, gy, flagW, FlagH);
            GUI.color = A(FlagBack, alpha);
            GUI.DrawTexture(flag, Texture2D.whiteTexture);
            var core = new Rect(flag.x + 1f, flag.y + 1f, flag.width - 2f, flag.height - 2f);
            Texture2D flagTex = FactionFlagTextures.Get(_b.FactionForTeam(f.Team));
            if (flagTex != null)
            {
                GUI.color = A(Color.white, alpha);
                GUI.DrawTexture(core, flagTex, ScaleMode.ScaleAndCrop, false);
                // Contrast scrim keeps cream unit labels crisp even over bright yellow/white banners.
                GUI.color = A(new Color(0.05f, 0.04f, 0.03f, 0.44f), alpha);
                GUI.DrawTexture(core, Texture2D.whiteTexture);
            }
            else
            {
                GUI.color = A(Color.Lerp(team, RouteRed, blend), alpha * 0.78f);
                GUI.DrawTexture(core, Texture2D.whiteTexture);
            }
            DrawOutline(flag, selected ? 2f : 1f, A(selected ? GlyphGold : EdgeDark, alpha));
            if (flashStrength > 0f)
            {
                DrawOutline(new Rect(flag.x - 2f, flag.y - 2f, flag.width + 4f, flag.height + 4f),
                    2f, A(RouteRed, alpha * (0.30f + 0.50f * pulse) * flashStrength));
            }

            // Class glyph chip + short name (cream).
            var chip = new Rect(flag.x + 2f, flag.y + 2f, 18f, 18f);
            GUI.color = A(GlyphBack, alpha);
            GUI.DrawTexture(chip, Texture2D.whiteTexture);
            DrawClassGlyph(c.Class, chip.center, alpha);
            _nameStyle.normal.textColor = A(TextCream, alpha);
            GUI.Label(new Rect(flag.x + 23f, flag.y, flag.width - 25f, flag.height), c.Name, _nameStyle);

            // Dual Rome II bars: Strength bar + thin Morale bar underneath.
            int total = f.MemberCount > 0 ? f.MemberCount : 1;
            float ratio = Mathf.Clamp01(b.Alive / (float)total);
            float depletedT = routing ? 0f : Mathf.Clamp01((0.5f - ratio) / 0.30f);
            Color fill = routing ? RouteRed : Color.Lerp(team, DepletedGray, depletedT);
            var bar = new Rect(flag.x + 2f, flag.y + flag.height + 2f, flag.width - 4f, BarH);
            GUI.color = A(BarBack, alpha);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = A(fill, alpha * (routing ? 0.75f + 0.25f * pulse : 1f));
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * ratio, BarH), Texture2D.whiteTexture);

            if (_b.Sim.Morale != null && f.Id >= 0 && f.Id < _b.Sim.Morale.formationMorale.Length)
            {
                float mNorm = Mathf.Clamp01(_b.Sim.Morale.formationMorale[f.Id]);
                var mBar = new Rect(bar.x, bar.yMax + 1f, bar.width, 2.5f);
                GUI.color = A(BarBack, alpha);
                GUI.DrawTexture(mBar, Texture2D.whiteTexture);
                Color mCol = routing ? RouteRed
                           : mNorm > 0.5f ? new Color(0.38f, 0.76f, 0.94f)
                           : new Color(0.94f, 0.72f, 0.26f);
                GUI.color = A(mCol, alpha);
                GUI.DrawTexture(new Rect(mBar.x, mBar.y, mBar.width * mNorm, mBar.height), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }

        // Multiply a cached color's alpha by the distance fade (struct, no allocation).
        private static Color A(Color baseCol, float alpha)
        {
            baseCol.a *= alpha;
            return baseCol;
        }

        private static void DrawOutline(Rect r, float w, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, w), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - w, r.width, w), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y + w, w, r.height - w * 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - w, r.y + w, w, r.height - w * 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // ---- class glyphs (GUI primitives; geometry precomputed once, like UnitCardsView) ----

        private static void DrawClassGlyph(UnitClass cls, Vector2 c, float alpha)
        {
            switch (cls)
            {
                case UnitClass.Cavalry: DrawHorseHead(c, alpha); break;
                case UnitClass.Archer: DrawBow(c, alpha); break;
                default: DrawSword(c, alpha); break; // Infantry
            }
        }

        // Infantry: vertical sword - blade, crossguard, grip, pommel.
        private static void DrawSword(Vector2 c, float alpha)
        {
            DrawRect(c.x - 1f, c.y - 7f, 2f, 8f, GlyphSteel, alpha);   // blade
            DrawRect(c.x - 4f, c.y + 1f, 8f, 1.8f, GlyphSteel, alpha); // crossguard
            DrawRect(c.x - 1f, c.y + 2.8f, 2f, 3.2f, GlyphWood, alpha); // grip
            DrawRect(c.x - 1.5f, c.y + 6f, 3f, 2f, GlyphSteel, alpha); // pommel
        }

        // Archer: precomputed bow-arc tangent segments + string + arrow.
        private static readonly Vector2[] BowSegCenters = BuildBowSegCenters(-60f, 60f, 4, 6.5f);
        private static readonly float[] BowSegAngles = BuildBowSegAngles(-60f, 60f, 4, 6.5f);

        private static Vector2[] BuildBowSegCenters(float a0, float a1, int segs, float radius)
        {
            var mids = new Vector2[segs];
            for (int i = 0; i < segs; i++)
            {
                float lo = Mathf.Lerp(a0, a1, i / (float)segs) * Mathf.Deg2Rad;
                float hi = Mathf.Lerp(a0, a1, (i + 1) / (float)segs) * Mathf.Deg2Rad;
                float x0 = Mathf.Sin(lo) * radius - 1.2f, y0 = -Mathf.Cos(lo) * radius;
                float x1 = Mathf.Sin(hi) * radius - 1.2f, y1 = -Mathf.Cos(hi) * radius;
                mids[i] = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);
            }
            return mids;
        }

        private static float[] BuildBowSegAngles(float a0, float a1, int segs, float radius)
        {
            var angles = new float[segs];
            for (int i = 0; i < segs; i++)
            {
                float lo = Mathf.Lerp(a0, a1, i / (float)segs) * Mathf.Deg2Rad;
                float hi = Mathf.Lerp(a0, a1, (i + 1) / (float)segs) * Mathf.Deg2Rad;
                float dx = Mathf.Sin(hi) - Mathf.Sin(lo);
                float dy = -Mathf.Cos(hi) + Mathf.Cos(lo);
                angles[i] = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            }
            return angles;
        }

        private static void DrawBow(Vector2 c, float alpha)
        {
            for (int i = 0; i < BowSegCenters.Length; i++)
                DrawRotSeg(c + BowSegCenters[i], 3.4f, 1.6f, BowSegAngles[i], GlyphWood, alpha);
            DrawRotSeg(new Vector2(c.x + 5.0f, c.y), 15f, 1f, 90f, GlyphSteel, alpha); // string
            DrawRotSeg(new Vector2(c.x + 1.0f, c.y), 9f, 1.3f, 0f, GlyphSteel, alpha); // arrow
        }

        // Cavalry: horse-head-ish solid wedge (stacked shrinking bars) + muzzle + ear.
        private static void DrawHorseHead(Vector2 c, float alpha)
        {
            for (int k = 0; k < 6; k++)
            {
                float w = 13f - k * 2.1f;
                DrawRect(c.x - 6.5f + k * 1.1f, c.y + 6f - k * 2.3f, w, 2.3f, GlyphSteel, alpha);
            }
            DrawRect(c.x + 1.5f, c.y - 9.5f, 5.5f, 2.4f, GlyphSteel, alpha); // muzzle
            DrawRect(c.x - 0.5f, c.y - 11f, 1.6f, 3f, GlyphSteel, alpha);    // ear
        }

        private static void DrawRect(float x, float y, float w, float h, Color color, float alpha)
        {
            GUI.color = A(color, alpha);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private static void DrawRotSeg(Vector2 center, float len, float width, float angleDeg, Color color, float alpha)
        {
            Matrix4x4 saved = GUI.matrix;
            GUI.color = A(color, alpha);
            GUIUtility.RotateAroundPivot(angleDeg, center);
            GUI.DrawTexture(new Rect(center.x - len * 0.5f, center.y - width * 0.5f, len, width),
                Texture2D.whiteTexture);
            GUI.matrix = saved;
            GUI.color = Color.white;
        }

        // ---- styles ---------------------------------------------------------------------

        private void EnsureStyles()
        {
            if (_nameStyle != null) return;
            _nameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            _nameStyle.normal.textColor = TextCream;
        }
    }
}
