using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    // Compact RTW-style bottom-left unit cards for TEAM 0 formations (96x66, wrapping upward
    // into rows, right side reserved for the minimap). Per card: faction color banner, cached
    // procedural class glyph, short name, alive/total, thin morale bar, missile ammo pips,
    // routing flash, gold border + lighter background while selected, smaller control-group
    // chips at the bottom-right. When exactly one own formation is selected, a compact detail
    // panel shows the FormationDefs stats above the minimap. Presentation-only: reads the
    // sim/formation data, never mutates soldiers/formations. Per-formation strings are cached;
    // OnGUI allocates only when a cached value actually changes.
    //
    // ComputeCardGridRect/ComputeDetailRect are the read-only geometry contract for the rest of
    // the HUD: the command dock lays itself above that grid, so cards, detail panel, minimap and
    // dock can never overlap. Card clicks go through HandleCardPointer (left button only).
    public class UnitCardsView : MonoBehaviour
    {
        private BattleBootstrap _b;

        // ---- card layout (unit-facing geometry; BlocksPointer gates world input onto it) ----
        // Slightly wider/taller than the old 92x64 card: the name/count rows need room at a
        // readable font size, and the command dock is laid out from this grid, not from the
        // full screen width.
        internal const int CardW = 96;
        internal const int CardH = 66;
        internal const int CardGap = 6;
        private const int LeftMargin = 8;
        internal const int BottomMargin = 8;
        private const float DetailH = 172f;
        private const float GridToMapGap = 6f;

        private static readonly Color PanelBg = new Color(0.10f, 0.085f, 0.065f, 0.86f);
        private static readonly Color PanelSelectedBg = new Color(0.165f, 0.145f, 0.105f, 0.94f);
        private static readonly Color TextCream = new Color(0.93f, 0.88f, 0.76f);
        private static readonly Color TextMuted = new Color(0.70f, 0.62f, 0.50f);
        private static readonly Color GoldAccent = new Color(0.85f, 0.68f, 0.32f);
        private static readonly Color RouteRed = new Color(0.90f, 0.30f, 0.22f);
        private static readonly Color GlyphBack = new Color(0.055f, 0.045f, 0.035f, 0.85f);
        private static readonly Color GlyphSteel = new Color(0.86f, 0.82f, 0.70f);
        private static readonly Color GlyphWood = new Color(0.72f, 0.56f, 0.34f);
        private static readonly Color BarBack = new Color(0.20f, 0.16f, 0.12f, 0.90f);
        private static readonly Color AmmoPipFull = new Color(0.58f, 0.74f, 0.92f);
        private static readonly Color AmmoPipEmpty = new Color(0.24f, 0.28f, 0.34f);
        private static readonly Color EdgeDark = new Color(0f, 0f, 0f, 0.40f);

        private readonly List<int> _team0Ids = new List<int>();
        private readonly Dictionary<int, CardCache> _cache = new Dictionary<int, CardCache>();

        private GUIStyle _cardButton, _nameStyle, _typeStyle, _countStyle, _chipStyle,
            _miniLabel, _miniValue, _titleStyle, _detailSubStyle, _routingStyle;
        private Texture2D _texClear, _texHover;
        private int _localeVersion = -1;
        private int _lastCardClickFid = -1;
        private float _lastCardClickTime = -10f;

        // Static layout-name table avoids per-frame enum ToString allocations.
        private static readonly string[] LayoutNames = { "Line", "Column", "Square", "Wedge", "Loose", "Phalanx", "Testudo" };

        private sealed class CardCache
        {
            public string Name = "";
            public string FullName = "";
            public string TypeName = "";
            public string CountText = "";
            public string FilesValue = "";
            public string ChipsText = "";
            public string AtkText = "", DefText = "", ArmText = "", MorText = "", SpdText = "", AmmoText = "";
            public string ClassNameText = "";
            public byte ChipMask;
            public int LastAlive = -1, LastTotal = -1, LastLayoutKey = -1, LastVolleys;
            public WeaponType Weapon;
            public UnitClass Class;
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

        private void OnDestroy()
        {
            if (_texClear != null) Destroy(_texClear);
            if (_texHover != null) Destroy(_texHover);
            _texClear = null;
            _texHover = null;
        }

        private void ClearCache() => _cache.Clear();

        // ---- shared layout math ----

        // Cards per row is bounded by the minimap column, not by the screen width: the grid must
        // never run under the map or the detail panel stacked above it.
        public static int CardsPerRow(int screenWidth)
        {
            float mapLeft = screenWidth - MinimapView.MapMargin - MinimapView.MapSize;
            float avail = mapLeft - GridToMapGap - LeftMargin;
            return Mathf.Max(1, (int)(avail / (CardW + CardGap)));
        }

        // Union rect of the drawn card grid for a given resolution (zero-size when count is 0).
        // This is the single source of truth the command dock lays itself above.
        public static Rect ComputeCardGridRect(int screenWidth, int screenHeight, int count)
        {
            if (count <= 0) return new Rect(0f, 0f, 0f, 0f);
            int maxPerRow = CardsPerRow(screenWidth);
            int rows = Mathf.CeilToInt(count / (float)maxPerRow);
            int cols = Mathf.Min(count, maxPerRow);
            float gridW = cols * (CardW + CardGap) - CardGap;
            float bottom = screenHeight - BottomMargin;
            float topY = bottom - CardH - (rows - 1) * (CardH + CardGap);
            if (topY < 0f) topY = 0f;
            return new Rect(LeftMargin, topY, gridW, bottom - topY);
        }

        // Detail panel sits directly above the minimap; only drawn for a single selection.
        public static Rect ComputeDetailRect(int screenWidth, int screenHeight)
        {
            Rect map = MinimapView.ComputeMapRectFor(screenWidth, screenHeight);
            return new Rect(map.x, map.y - 8f - DetailH, map.width, DetailH);
        }

        private static int MaxCardsPerRow() => CardsPerRow(Screen.width);

        private Rect CardGridRect(int count) => ComputeCardGridRect(Screen.width, Screen.height, count);

        private static Rect DetailPanelRect() => ComputeDetailRect(Screen.width, Screen.height);

        // BlocksWorldInput gate (screen coords, y from bottom); keeps clicks under the card
        // grid and the detail panel from leaking into world selection.
        public bool BlocksPointer(Vector2 screenPoint)
        {
            if (_b == null || _b.MenuVisible || _b.HudHidden || _b.Sim == null || _b.Sim.FormationSystem == null) return false;
            if (_b.Flow == null || _b.Flow.IsEnd()) return false;
            Vector2 gui = new Vector2(screenPoint.x, Screen.height - screenPoint.y);
            int count = CountLivingOwn();
            if (count > 0 && CardGridRect(count).Contains(gui)) return true;
            if (_b.SelectedFormations.Count == 1) return DetailPanelRect().Contains(gui);
            return false;
        }

        private int CountLivingOwn()
        {
            var forms = _b.Sim.FormationSystem.Formations;
            if (forms == null) return 0;
            int count = 0;
            for (int i = 0; i < forms.Count; i++)
            {
                if (forms[i] == null) continue;
                if (_b.IsPlayerTeam(forms[i].Team) && _b.Sim.AliveCount(forms[i].Id) > 0) count++;
            }
            return count;
        }

        private void OnGUI()
        {
            if (_b == null || _b.Sim == null || _b.Sim.FormationSystem == null) return;
            if (_b.MenuVisible || _b.HudHidden || _b.Flow == null || _b.Flow.IsEnd()) return;
            if (_b.Sim.FormationSystem.Formations == null) return;

            EnsureStyles();
            Loc.ApplyFonts(_cardButton, _nameStyle, _typeStyle, _countStyle, _chipStyle,
                _miniLabel, _miniValue, _titleStyle, _detailSubStyle, _routingStyle);
            if (_localeVersion != Loc.StyleVersion)
            {
                _localeVersion = Loc.StyleVersion;
                _cache.Clear();
            }

            var forms = _b.Sim.FormationSystem.Formations;

            // Living TEAM 0 formation ids (no dead clickable cards).
            _team0Ids.Clear();
            for (int i = 0; i < forms.Count; i++)
            {
                if (forms[i] == null) continue;
                if (_b.IsPlayerTeam(forms[i].Team) && _b.Sim.AliveCount(forms[i].Id) > 0) _team0Ids.Add(forms[i].Id);
            }

            // Card drawing rotates glyph quads and tints textures: restore every global the pass
            // touches, and make cards draw-only while a modal panel owns the pointer.
            Color prevColor = GUI.color;
            int prevDepth = GUI.depth;
            bool prevEnabled = GUI.enabled;
            Matrix4x4 prevMatrix = GUI.matrix;
            try
            {
                if (_b.UiModalOpen) GUI.enabled = false;
                DrawCards();
                if (_b.SelectedFormations.Count == 1) DrawDetailPanel(_b.SelectedFormations[0]);
            }
            finally
            {
                GUI.matrix = prevMatrix;
                GUI.color = prevColor;
                GUI.depth = prevDepth;
                GUI.enabled = prevEnabled;
            }
        }

        // ---- cards -----------------------------------------------------------------

        private void DrawCards()
        {
            int count = _team0Ids.Count;
            int maxPerRow = MaxCardsPerRow();
            for (int i = 0; i < count; i++)
            {
                int fid = _team0Ids[i];
                int row = i / maxPerRow;
                int col = i % maxPerRow;
                float x = LeftMargin + col * (CardW + CardGap);
                float y = Screen.height - BottomMargin - CardH - row * (CardH + CardGap);
                if (y < 0f) y = 0f; // rows grow upward and clamp at the screen top
                DrawCard(fid, new Rect(x, y, CardW, CardH));
            }
        }

        private void DrawCard(int fid, Rect r)
        {
            var sim = _b.Sim;
            var forms = sim.FormationSystem.Formations;
            FormationData form = (fid >= 0 && fid < forms.Count) ? forms[fid] : null;
            UnitDefinition def = (form != null && fid < sim.FormationDefs.Count) ? sim.FormationDefs[fid] : null;
            CardCache c = GetCache(fid, def);

            int alive = sim.AliveCount(fid);
            int total = form != null ? form.MemberCount : 0;
            bool routing = sim.Morale != null && sim.Morale.IsRouting(fid) && alive > 0;
            RefreshCache(c, fid, def, form, alive, total);

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
            bool selected = _b.IsSelected(fid);

            // Rome II obsidian-stone & bronze framed unit card with gold selection glow.
            Color bg = selected ? new Color(0.185f, 0.155f, 0.105f, 0.96f) : new Color(0.105f, 0.092f, 0.078f, 0.92f);
            if (routing) bg = Color.Lerp(bg, RouteRed, 0.24f + 0.18f * pulse);
            RomanTheme.Plate(r, bg);
            if (selected)
            {
                RomanTheme.Frame(r, 2f);
                RomanTheme.Fill(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, 2f), new Color(RomanTheme.Gold.r, RomanTheme.Gold.g, RomanTheme.Gold.b, 0.75f));
            }
            else
            {
                DrawOutline(r, 1f, new Color(RomanTheme.Bronze.r, RomanTheme.Bronze.g, RomanTheme.Bronze.b, 0.80f));
            }
            if (routing) DrawOutline(r, 2f, new Color(RouteRed.r, RouteRed.g, RouteRed.b, 0.40f + 0.50f * pulse));
            GUI.color = Color.white;

            // Faction/team color banner strip on the left edge + golden general star if General.
            GUI.color = form != null ? form.Color : Color.gray;
            GUI.DrawTexture(new Rect(r.x, r.y, 4f, r.height), Texture2D.whiteTexture);

            // Procedural class glyph on a dark bronze chip.
            var chipRect = new Rect(r.x + 6f, r.y + 6f, 20f, 20f);
            GUI.color = GlyphBack;
            GUI.DrawTexture(chipRect, Texture2D.whiteTexture);
            DrawOutline(chipRect, 1f, new Color(RomanTheme.GoldDim.r, RomanTheme.GoldDim.g, RomanTheme.GoldDim.b, 0.70f));
            DrawClassGlyph(def != null ? def.UnitClass : UnitClass.Infantry, chipRect.center);

            // General golden medallion pip or Veterancy chevrons (top-right).
            bool isGeneral = def != null && def.IsGeneral;
            if (isGeneral)
                RomanTheme.Medallion(new Rect(r.xMax - 14f, r.y + 3f, 10f, 10f), RomanTheme.Gold);
            else if (form != null && form.Rank > 0)
            {
                int stars = Mathf.Min(form.Rank, 5);
                for (int s = 0; s < stars; s++)
                    RomanTheme.Fill(new Rect(r.xMax - 6f - s * 4f, r.y + 4f, 3f, 5f), RomanTheme.Gold);
            }

            // Name, weapon type, alive/total.
            GUI.Label(new Rect(r.x + 30f, r.y + 3f, CardW - 36f, 16f), c.Name, _nameStyle);
            GUI.Label(new Rect(r.x + 30f, r.y + 18f, CardW - 36f, 13f), c.TypeName, _typeStyle);
            GUI.Label(new Rect(r.x + 30f, r.y + 31f, CardW - 36f, 15f), c.CountText, _countStyle);

            // Live status micro-tag (RAM / WALL / ROUT) at bottom-left above bars.
            if (form != null)
            {
                string tag = routing ? "ROUT"
                    : (form.RamId >= 0 || form.PendingRamId >= 0) ? "RAM"
                    : (form.GarrisonStructureId >= 0 || form.PendingGarrisonId >= 0) ? "WALL"
                    : null;
                if (tag != null)
                {
                    Color tc = routing ? RouteRed : RomanTheme.Gold;
                    RomanTheme.Fill(new Rect(r.x + 6f, r.y + 29f, 21f, 11f), new Color(0.06f, 0.05f, 0.04f, 0.90f));
                    _chipStyle.normal.textColor = tc;
                    GUI.Label(new Rect(r.x + 6f, r.y + 29f, 22f, 11f), tag, _chipStyle);
                    _chipStyle.normal.textColor = GoldAccent;
                }
            }

            // Control-group badge (1-9), bottom-right above bars.
            if (c.ChipsText.Length > 0)
                GUI.Label(new Rect(r.x + CardW - 44f, r.y + 44f, 38f, 11f), c.ChipsText, _chipStyle);

            // Missile ammo pips.
            if (def != null && def.WeaponType == WeaponType.Missile && def.MissileAmmo > 0
                && sim.Projectiles != null)
            {
                float px = r.x + 7f;
                int pips = Mathf.Min(def.MissileAmmo, 10);
                for (int p = 0; p < pips; p++)
                {
                    GUI.color = p < c.LastVolleys ? AmmoPipFull : AmmoPipEmpty;
                    GUI.DrawTexture(new Rect(px, r.y + CardH - 18f, 3f, 3f), Texture2D.whiteTexture);
                    px += 4f;
                }
            }

            // Right-edge vertical Fatigue strip (Fresh=emerald, Active/Winded=gold, Tired/Exhausted=crimson).
            if (form != null && alive > 0)
            {
                float avgFat = AverageFatigue(sim, form);
                float fatNorm = Mathf.Clamp01(avgFat / 100f);
                Color fatCol = fatNorm > 0.65f ? new Color(0.42f, 0.78f, 0.36f)
                             : fatNorm > 0.32f ? new Color(0.92f, 0.72f, 0.25f)
                             : RouteRed;
                float fh = (r.height - 14f) * fatNorm;
                RomanTheme.Fill(new Rect(r.xMax - 4f, r.y + 7f, 2.5f, r.height - 14f), BarBack);
                RomanTheme.Fill(new Rect(r.xMax - 4f, r.yMax - 7f - fh, 2.5f, fh), fatCol);
            }

            // Dual Rome II bottom bars: Strength (HP/men) + Morale.
            float barW = CardW - 14f;
            float barX = r.x + 6f;
            float hpRatio = total > 0 ? Mathf.Clamp01(alive / (float)total) : 0f;
            RomanTheme.Fill(new Rect(barX, r.y + CardH - 11f, barW, 3f), BarBack);
            RomanTheme.Fill(new Rect(barX, r.y + CardH - 11f, barW * hpRatio, 3f),
                hpRatio > 0.55f ? new Color(0.46f, 0.80f, 0.34f)
                : hpRatio > 0.25f ? new Color(0.92f, 0.72f, 0.26f)
                : RouteRed);

            if (sim.Morale != null && fid >= 0 && fid < sim.Morale.formationMorale.Length)
            {
                float norm = Mathf.Clamp01(sim.Morale.formationMorale[fid]);
                float barY = r.y + CardH - 6f;
                GUI.color = BarBack;
                GUI.DrawTexture(new Rect(barX, barY, barW, 3f), Texture2D.whiteTexture);
                GUI.color = routing ? RouteRed
                    : norm > 0.5f ? new Color(0.36f, 0.72f, 0.90f, 0.95f)
                    : norm > 0.25f ? new Color(0.92f, 0.72f, 0.28f, 0.95f)
                    : new Color(0.90f, 0.28f, 0.22f, 0.95f);
                GUI.DrawTexture(new Rect(barX, barY, barW * norm, 3f), Texture2D.whiteTexture);
            }

            GUI.color = Color.white;
            bool shift = Event.current != null && Event.current.shift;
            int button = Event.current != null ? Event.current.button : 0;
            if (GUI.Button(r, GUIContent.none, _cardButton))
            {
                HandleCardPointer(fid, button, shift);
                // Double-clicking a unit card glides the camera straight to that formation (Rome II).
                if (button == 0 && !shift)
                {
                    float now = Time.unscaledTime;
                    if (_lastCardClickFid == fid && now - _lastCardClickTime <= 0.36f && _b.Camera != null)
                        _b.Camera.FocusOn(_b.Sim.FormationCenter(fid));
                    _lastCardClickFid = fid;
                    _lastCardClickTime = now;
                }
            }
        }

        private static float AverageFatigue(BattleSimulation sim, FormationData form)
        {
            if (sim.Soldiers == null || form.MemberCount <= 0) return 100f;
            float sum = 0f;
            int n = 0;
            for (int s = 0; s < form.MemberCount; s++)
            {
                int idx = form.MemberStart + s;
                if (idx >= sim.Soldiers.Count || !sim.Soldiers.IsAlive(idx)) continue;
                sum += sim.Soldiers.Fatigue[idx];
                n++;
            }
            return n > 0 ? sum / n : 100f;
        }

        private static string FatigueStateLabel(float fatigue)
            => fatigue >= 80f ? Loc.T("Fresh")
             : fatigue >= 60f ? Loc.T("Active")
             : fatigue >= 40f ? Loc.T("Winded")
             : fatigue >= 20f ? Loc.T("Tired")
             : Loc.T("Exhausted");

        // Card selection entry point. Returns true only when the click changed the selection:
        // left button only, living own formation only, shift toggles membership.
        internal bool HandleCardPointer(int fid, int button, bool shift)
        {
            if (_b == null || button != 0) return false;
            if (!IsLiveOwn(fid)) return false;

            if (shift)
            {
                var ids = new List<int>(_b.SelectedFormations);
                if (ids.Contains(fid)) ids.Remove(fid);
                else ids.Add(fid);
                ids.Sort();
                _b.SelectFormations(ids, false);
            }
            else
            {
                _b.SelectFormation(fid);
            }
            return true;
        }

        private bool IsLiveOwn(int fid)
        {
            if (_b == null || _b.Sim == null || _b.Sim.FormationSystem == null) return false;
            var forms = _b.Sim.FormationSystem.Formations;
            return forms != null && fid >= 0 && fid < forms.Count && forms[fid] != null
                   && _b.IsPlayerTeam(forms[fid].Team) && _b.Sim.AliveCount(fid) > 0;
        }

        // ---- per-formation cache (strings rebuilt only when values change) -------------

        private CardCache GetCache(int fid, UnitDefinition def)
        {
            CardCache c;
            if (_cache.TryGetValue(fid, out c)) return c;
            c = new CardCache();
            _cache[fid] = c;
            c.Weapon = def != null ? def.WeaponType : WeaponType.Sword;
            c.Class = def != null ? def.UnitClass : UnitClass.Infantry;
            string raw = Loc.T(def != null ? def.UnitName : "?");
            c.FullName = raw;
            c.Name = raw.Length > 11 ? raw.Substring(0, 11) : raw;
            string weaponName = Loc.T(c.Weapon == WeaponType.Missile ? "Archer" : c.Weapon.ToString());
            c.TypeName = weaponName;
            c.ClassNameText = Loc.T(c.Class.ToString()) + " - " + weaponName;
            c.AtkText = def != null ? F1(def.Attack) : "0";
            c.DefText = def != null ? F1(def.Defense) : "0";
            c.ArmText = def != null ? F1(def.Armor) : "0";
            c.MorText = def != null ? F1(def.Morale) : "0";
            c.SpdText = def != null ? F2(def.Speed) : "0";
            c.AmmoText = def != null && def.MissileAmmo > 0 ? F1(def.MissileAmmo) : "";
            return c;
        }

        private void RefreshCache(CardCache c, int fid, UnitDefinition def, FormationData form,
            int alive, int total)
        {
            if (c.LastAlive != alive || c.LastTotal != total)
            {
                c.LastAlive = alive;
                c.LastTotal = total;
                c.CountText = alive.ToString() + "/" + total.ToString();
            }

            // Remaining missile volleys: per-soldier ammo, alive average rounded up.
            int volleys = 0;
            if (def != null && def.WeaponType == WeaponType.Missile && def.MissileAmmo > 0
                && _b.Sim.Projectiles != null && form != null && alive > 0)
            {
                int sum = 0;
                for (int s = 0; s < form.MemberCount; s++)
                {
                    int i = form.MemberStart + s;
                    if (i >= 0 && i < _b.Sim.Soldiers.Count
                        && _b.Sim.Soldiers.States[i] != (int)SoldierState.Dead)
                        sum += _b.Sim.Projectiles.AmmoOf(i);
                }
                volleys = Mathf.CeilToInt(sum / (float)alive);
            }
            c.LastVolleys = volleys;

            // Pending layout/files from the planned shape (mirrors FormationCommandView).
            FormationData planned = _b.PlannedFormation(fid);
            if (planned != null)
            {
                int key = (int)planned.Layout * 1000 + planned.Files;
                if (key != c.LastLayoutKey)
                {
                    c.LastLayoutKey = key;
                    c.FilesValue = LayoutName(planned.Layout) + " x" + planned.Files;
                }
            }

            // Control-group chips: bit (g-1) set when group g contains this formation.
            byte mask = 0;
            for (int g = 1; g <= 9; g++)
            {
                var grp = _b.ControlGroup(g);
                if (grp == null) continue;
                for (int k = 0; k < grp.Count; k++)
                {
                    if (grp[k] == fid)
                    {
                        mask |= (byte)(1 << (g - 1));
                        break;
                    }
                }
            }
            if (mask != c.ChipMask)
            {
                c.ChipMask = mask;
                var chars = new char[9];
                int n = 0;
                for (int g = 0; g < 9; g++)
                    if ((mask & (1 << g)) != 0) chars[n++] = (char)('1' + g);
                c.ChipsText = n > 0 ? new string(chars, 0, n) : "";
            }
        }

        private static string LayoutName(Layout layout)
        {
            int i = (int)layout;
            return (i >= 0 && i < LayoutNames.Length) ? Loc.T(LayoutNames[i]) : layout.ToString();
        }

        private static string F1(float v) { return v.ToString("0.#"); }
        private static string F2(float v) { return v.ToString("0.##"); }

        // ---- detail panel (exactly one own formation selected) --------------------------

        private void DrawDetailPanel(int fid)
        {
            var sim = _b.Sim;
            var forms = sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count || forms[fid] == null) return;
            FormationData form = forms[fid];
            if (!_b.IsPlayerTeam(form.Team)) return;
            UnitDefinition def = fid < sim.FormationDefs.Count ? sim.FormationDefs[fid] : null;
            if (def == null) return;

            CardCache c = GetCache(fid, def);
            int alive = sim.AliveCount(fid);
            RefreshCache(c, fid, def, form, alive, form.MemberCount);

            Rect r = DetailPanelRect();
            RomanTheme.Panel(r, new Color(0.095f, 0.085f, 0.075f, 0.95f));
            GUI.color = form.Color;
            GUI.DrawTexture(new Rect(r.x, r.y, 4f, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            bool routing = sim.Morale != null && sim.Morale.IsRouting(fid) && alive > 0;
            float avgFat = AverageFatigue(sim, form);

            GUI.Label(new Rect(r.x + 10f, r.y + 6f, r.width - 16f, 20f), c.FullName, _titleStyle);
            GUI.Label(new Rect(r.x + 10f, r.y + 25f, r.width - 16f, 16f),
                c.ClassNameText + (form.Rank > 0 ? " · R" + form.Rank : ""), _detailSubStyle);

            // Clean 2-column x 3-row stats grid.
            DrawStat(r, 0, 0, Loc.T("ATK"), c.AtkText);
            DrawStat(r, 1, 0, Loc.T("DEF"), c.DefText);
            DrawStat(r, 0, 1, Loc.T("ARM"), c.ArmText);
            DrawStat(r, 1, 1, Loc.T("MOR"), c.MorText);
            DrawStat(r, 0, 2, Loc.T("SPD"), c.SpdText);
            if (def.MissileAmmo > 0) DrawStat(r, 1, 2, Loc.T("AMM"), c.AmmoText);
            else DrawStat(r, 1, 2, "KIL", form.Kills.ToString());

            GUI.Label(new Rect(r.x + 10f, r.y + 112f, 44f, 17f), Loc.T("FORM"), _miniLabel);
            GUI.Label(new Rect(r.x + 56f, r.y + 111f, r.width - 64f, 18f), c.FilesValue, _miniValue);

            GUI.Label(new Rect(r.x + 10f, r.y + 131f, 44f, 17f), Loc.T("MEN"), _miniLabel);
            GUI.Label(new Rect(r.x + 56f, r.y + 130f, r.width - 64f, 18f),
                c.CountText + "  ·  " + FatigueStateLabel(avgFat), _miniValue);

            if (routing)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
                GUI.color = new Color(RouteRed.r, RouteRed.g, RouteRed.b, 0.5f + 0.5f * pulse);
                GUI.Label(new Rect(r.x + 10f, r.y + 150f, r.width - 20f, 18f), Loc.T("ROUTING"), _routingStyle);
                GUI.color = Color.white;
            }
            else if (form.RamId >= 0 || form.PendingRamId >= 0)
            {
                GUI.Label(new Rect(r.x + 10f, r.y + 150f, r.width - 20f, 18f), Loc.T("Battering Ram"), _miniValue);
            }
        }

        private void DrawStat(Rect panel, int col, int row, string label, string value)
        {
            float colW = (panel.width - 20f) * 0.5f;
            float x = panel.x + 10f + col * colW;
            float y = panel.y + 48f + row * 21f;
            GUI.Label(new Rect(x, y, 38f, 18f), label, _miniLabel);
            GUI.Label(new Rect(x + 38f, y - 1f, colW - 40f, 19f), value, _miniValue);
        }

        // ---- class glyphs (GUI primitives; geometry precomputed once) --------------------

        private static void DrawClassGlyph(UnitClass cls, Vector2 c)
        {
            switch (cls)
            {
                case UnitClass.Cavalry: DrawHorseHead(c); break;
                case UnitClass.Archer: DrawBow(c); break;
                default: DrawSword(c); break; // Infantry
            }
        }

        // Infantry: vertical sword - blade, crossguard, grip, pommel.
        private static void DrawSword(Vector2 c)
        {
            DrawRect(c.x - 1f, c.y - 8f, 2f, 10f, GlyphSteel);  // blade
            DrawRect(c.x - 4f, c.y + 2f, 8f, 2f, GlyphSteel);   // crossguard
            DrawRect(c.x - 1f, c.y + 4f, 2f, 4f, GlyphWood);    // grip
            DrawRect(c.x - 1.5f, c.y + 8f, 3f, 2f, GlyphSteel); // pommel
        }

        // Archer: precomputed bow-arc tangent segments + string + arrow.
        private static readonly Vector2[] BowSegCenters = BuildBow(-60f, 60f, 4, 6.5f);
        private static readonly float[] BowSegAngles = BuildBowAngles(-60f, 60f, 4, 6.5f);

        private static Vector2[] BuildBow(float a0, float a1, int segs, float radius)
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

        private static float[] BuildBowAngles(float a0, float a1, int segs, float radius)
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

        private static void DrawBow(Vector2 c)
        {
            for (int i = 0; i < BowSegCenters.Length; i++)
                DrawRotSeg(c + BowSegCenters[i], 3.4f, 1.6f, BowSegAngles[i], GlyphWood);
            DrawRotSeg(new Vector2(c.x + 5.0f, c.y), 15f, 1f, 90f, GlyphSteel);  // string
            DrawRotSeg(new Vector2(c.x + 1.0f, c.y), 9f, 1.3f, 0f, GlyphSteel);  // arrow
        }

        // Cavalry: horse-head-ish solid wedge (stacked shrinking bars) + muzzle + ear.
        private static void DrawHorseHead(Vector2 c)
        {
            for (int k = 0; k < 6; k++)
            {
                float w = 13f - k * 2.1f;
                DrawRect(c.x - 6.5f + k * 1.1f, c.y + 6f - k * 2.3f, w, 2.3f, GlyphSteel);
            }
            DrawRect(c.x + 1.5f, c.y - 9.5f, 5.5f, 2.4f, GlyphSteel); // muzzle
            DrawRect(c.x - 0.5f, c.y - 11f, 1.6f, 3f, GlyphSteel);    // ear
        }

        private static void DrawRect(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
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

        private static void DrawRotSeg(Vector2 center, float len, float width, float angleDeg, Color color)
        {
            Matrix4x4 saved = GUI.matrix;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(angleDeg, center);
            GUI.DrawTexture(new Rect(center.x - len * 0.5f, center.y - width * 0.5f, len, width),
                Texture2D.whiteTexture);
            GUI.matrix = saved;
            GUI.color = Color.white;
        }

        // ---- styles ---------------------------------------------------------------------

        private void EnsureStyles()
        {
            if (_cardButton != null) return;

            _texClear = SolidTexture(Color.clear);
            _texHover = SolidTexture(new Color(1f, 0.95f, 0.8f, 0.07f));

            _cardButton = new GUIStyle();
            _cardButton.normal.background = _texClear;
            _cardButton.hover.background = _texHover;
            _cardButton.active.background = _texHover;
            _cardButton.focused.background = _texClear;

            _nameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            _nameStyle.normal.textColor = TextCream;

            _typeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            _typeStyle.normal.textColor = TextMuted;

            _countStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                wordWrap = false
            };
            _countStyle.normal.textColor = TextCream;

            _chipStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                alignment = TextAnchor.UpperRight,
                wordWrap = false
            };
            _chipStyle.normal.textColor = GoldAccent;

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            _titleStyle.normal.textColor = GoldAccent;

            _detailSubStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            _detailSubStyle.normal.textColor = TextMuted;

            _miniLabel = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                padding = new RectOffset(),
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            _miniLabel.normal.textColor = TextMuted;

            _miniValue = new GUIStyle(_miniLabel)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            _miniValue.normal.textColor = TextCream;

            _routingStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            _routingStyle.normal.textColor = RouteRed;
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
}
