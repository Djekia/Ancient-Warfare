using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    public class ResultScreenView : MonoBehaviour
    {
        private const float PanelWidth = 1112f;
        private const float PanelHeight = 704f;
        private const float TableWidth = 508f;
        private const float RowHeight = 30f;
        private const float RowsHeight = BattleRules.MaxFormationsPerSide * RowHeight;

        private static readonly Color Gold = new Color(0.92f, 0.75f, 0.44f);
        private static readonly Color Ivory = new Color(0.99f, 0.96f, 0.89f);
        private static readonly Color Muted = new Color(0.80f, 0.76f, 0.69f);
        private static readonly Color Terracotta = new Color(1f, 0.62f, 0.52f);
        private static readonly Color Frame = new Color(0.45f, 0.36f, 0.24f);
        private static readonly Color Header = new Color(0.19f, 0.16f, 0.12f);
        private static readonly Color RowEven = new Color(0.14f, 0.125f, 0.105f);
        private static readonly Color RowOdd = new Color(0.105f, 0.095f, 0.08f);

        private sealed class Side
        {
            public string Title, Control, Start, Surviving, Lost, Routed, Kills, Damage, Mvp;
            public readonly List<Row> Rows = new List<Row>();
            public Vector2 Scroll;
        }

        private struct Row
        {
            public string Name, Start, Surviving, Lost, Kills, Damage;
            public bool Routing, IsMvp;
        }

        private readonly Side[] _sides = { new Side(), new Side() };
        private BattleBootstrap _battle;
        private BattleSimulation _snapshot;
        private string _title, _detail;
        private bool _defeat;
        private GUIStyle _heading, _defeatHeading, _detailStyle, _sideTitle, _sideControl,
            _caption, _captionNumber, _name, _routed, _number, _total, _totalNumber, _primary, _secondary, _mvp;
        private Texture2D _goldButton, _goldHover, _darkButton, _darkHover;
        private int _localeVersion = -1;

        private void Awake() => _battle = GetComponentInParent<BattleBootstrap>();

        private void OnGUI()
        {
            if (_battle == null || _battle.MenuVisible || _battle.Flow == null
                || !_battle.Flow.IsEnd() || _battle.Sim == null) return;

            // Cached result strings include localized faction/unit/map names. Drop the snapshot
            // when Settings changes the language so the next draw rebuilds them from English keys.
            if (_localeVersion != Loc.StyleVersion)
            {
                _localeVersion = Loc.StyleVersion;
                _snapshot = null;
            }
            BuildSnapshot();
            EnsureStyles();
            Loc.ApplyFonts(_heading, _defeatHeading, _detailStyle, _sideTitle, _sideControl,
                _caption, _captionNumber, _name, _routed, _number, _total, _totalNumber,
                _primary, _secondary, _mvp);

            int depth = GUI.depth;
            Matrix4x4 matrix = GUI.matrix;
            Color color = GUI.color;
            GUI.depth = -10;
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.65f));

            float scale = Mathf.Min(1.2f, (Screen.width - 24f) / PanelWidth, (Screen.height - 24f) / PanelHeight);
            var origin = new Vector3((Screen.width - PanelWidth * scale) * 0.5f,
                (Screen.height - PanelHeight * scale) * 0.5f, 0f);
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f));

            Fill(new Rect(0, 0, PanelWidth, PanelHeight), Frame);
            Fill(new Rect(2, 2, PanelWidth - 4, PanelHeight - 4), new Color(0.075f, 0.065f, 0.055f));
            Fill(new Rect(2, 2, PanelWidth - 4, 3), Gold);
            GUI.Label(new Rect(32, 22, PanelWidth - 64, 61), _title, _defeat ? _defeatHeading : _heading);
            GUI.Label(new Rect(32, 84, PanelWidth - 64, 29), _detail, _detailStyle);

            DrawTable(_sides[0], 32);
            DrawTable(_sides[1], PanelWidth - 32 - TableWidth);

            if (GUI.Button(new Rect(PanelWidth / 2 - 254, 638, 238, 44), Loc.T("Fight Again"), _primary))
            {
                UiClickSound.Play();
                _battle.Restart();
            }
            if (GUI.Button(new Rect(PanelWidth / 2 + 16, 638, 238, 44), Loc.T("Main Menu"), _secondary))
            {
                UiClickSound.Play();
                _battle.ReturnToMenu();
            }

            GUI.matrix = matrix;
            GUI.color = color;
            GUI.depth = depth;
        }

        private void BuildSnapshot()
        {
            if (ReferenceEquals(_snapshot, _battle.Sim)) return;
            _snapshot = _battle.Sim;
            BuildSide(0, _battle.FactionA);
            BuildSide(1, _battle.FactionB);

            BattleFlow flow = _battle.Flow;
            _defeat = !flow.Draw && _battle.PlayerTeam >= 0 && flow.Winner != _battle.PlayerTeam;
            _title = flow.Draw ? Loc.T("Draw") : _battle.PlayerTeam < 0
                ? _sides[flow.Winner].Title + Loc.T(" wins") : _defeat ? Loc.T("Defeat") : Loc.T("Victory");

            string reasonKey = flow.EndReason switch
            {
                BattleEndReason.Elimination => "Army destroyed",
                BattleEndReason.Rout => "Army routed",
                BattleEndReason.TimeLimit => "Time expired",
                BattleEndReason.Objective => "Ground secured",
                BattleEndReason.Capture => "Flag captured",
                _ => ""
            };
            string reason = Loc.T(reasonKey);
            int seconds = Mathf.FloorToInt(flow.ElapsedSeconds);
            _detail = Loc.T(_battle.MapDef.BattlefieldName) + "  /  "
                + Loc.T(flow.Rules.ModeName) + "  /  " + seconds / 60 + ":" + (seconds % 60).ToString("00");
            if (reason.Length > 0) _detail += "  /  " + reason;
        }

        private void BuildSide(int team, string factionId)
        {
            var side = _sides[team];
            var faction = ArmyPresets.GetFaction(factionId);
            string fallback = team == 0 ? "Army A" : "Army B";
            side.Title = faction != null && !string.IsNullOrEmpty(faction.FactionName)
                ? Loc.T(faction.FactionName) : Loc.T(fallback);
            if (_battle.FactionA == _battle.FactionB) side.Title = Loc.T(fallback);
            side.Control = Loc.T(_battle.IsPlayerTeam(team) ? "PLAYER" : "CPU");
            side.Rows.Clear();
            side.Scroll = Vector2.zero;
            int start = 0, alive = 0, routed = 0, kills = 0;
            float damage = 0f;
            int mvpRow = -1;
            float mvpScore = 0f;

            var forms = _snapshot.FormationSystem.Formations;
            for (int fid = 0; fid < forms.Count; fid++)
            {
                FormationData form = forms[fid];
                if (form.Team != team) continue;
                int survivors = _snapshot.AliveCount(fid);
                bool routing = survivors > 0 && _snapshot.Morale != null && _snapshot.Morale.IsRouting(fid);
                int fKills = form.Kills;
                float fDamage = form.DamageDealt;
                side.Rows.Add(new Row
                {
                    Name = Loc.T(_snapshot.FormationDefs[fid]?.UnitName ?? "Formation"),
                    Start = form.MemberCount.ToString(),
                    Surviving = survivors.ToString(),
                    Lost = (form.MemberCount - survivors).ToString(),
                    Kills = fKills.ToString(),
                    Damage = Mathf.RoundToInt(fDamage).ToString(),
                    Routing = routing
                });
                kills += fKills;
                damage += fDamage;
                float score = fKills * 10f + fDamage;
                if (score > mvpScore) { mvpScore = score; mvpRow = side.Rows.Count - 1; }
                start += form.MemberCount;
                alive += survivors;
                if (routing) routed += survivors;
            }

            side.Start = start.ToString();
            side.Surviving = alive.ToString();
            side.Lost = (start - alive).ToString();
            side.Routed = Loc.T("Routed survivors  ") + routed;
            side.Kills = kills.ToString();
            side.Damage = Mathf.RoundToInt(damage).ToString();
            side.Mvp = "";
            if (mvpRow >= 0 && mvpScore > 0f)
            {
                Row best = side.Rows[mvpRow];
                best.IsMvp = true;
                side.Rows[mvpRow] = best;
                side.Mvp = Loc.T("MVP") + "  " + best.Name + "  ·  " + best.Kills + " / " + best.Damage;
            }
        }

        private void DrawTable(Side side, float x)
        {
            const float headerY = 171f;
            const float bodyY = headerY + 34f;
            const float totalY = bodyY + RowsHeight;
            GUI.Label(new Rect(x + 12, 126, TableWidth - 84, 37), side.Title, _sideTitle);
            GUI.Label(new Rect(x + TableWidth - 89, 126, 77, 37), side.Control, _sideControl);

            Fill(new Rect(x, headerY, TableWidth, 34), Header);
            DrawColumns(x, headerY, 34, Loc.T("Formation"), Loc.T("Kills"), Loc.T("Damage"),
                Loc.T("Lost"), Loc.T("Left"), _caption, _captionNumber);
            Fill(new Rect(x, bodyY, TableWidth, RowsHeight), RowOdd);
            if (side.Rows.Count <= BattleRules.MaxFormationsPerSide)
                DrawRows(side.Rows, x, bodyY);
            else
            {
                side.Scroll = GUI.BeginScrollView(new Rect(x, bodyY, TableWidth, RowsHeight),
                    side.Scroll, new Rect(0, 0, TableWidth - 16, side.Rows.Count * RowHeight));
                DrawRows(side.Rows, -16, 0, 16);
                GUI.EndScrollView();
            }

            Fill(new Rect(x, totalY, TableWidth, 1), Frame);
            Fill(new Rect(x, totalY + 1, TableWidth, 37), Header);
            DrawColumns(x, totalY + 1, 37, Loc.T("Total"), side.Kills, side.Damage,
                side.Lost, side.Surviving, _total, _totalNumber);
            string footer = side.Routed;
            if (!string.IsNullOrEmpty(side.Mvp)) footer += "   ·   " + side.Mvp;
            GUI.Label(new Rect(x + 12, totalY + 39, TableWidth - 24, 23), footer, _caption);
        }

        private void DrawRows(List<Row> rows, float x, float firstY, float inset = 0f)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                float y = firstY + i * RowHeight;
                if (row.IsMvp) Fill(new Rect(x + inset, y, TableWidth - inset, RowHeight), new Color(0.24f, 0.19f, 0.10f));
                else if ((i & 1) == 0) Fill(new Rect(x + inset, y, TableWidth - inset, RowHeight), RowEven);
                string name = row.IsMvp ? "★ " + row.Name : row.Name;
                DrawColumns(x, y, RowHeight, name, row.Kills, row.Damage, row.Lost, row.Surviving,
                    row.IsMvp ? _mvp : row.Routing ? _routed : _name, _number, inset);
            }
        }

        private static void DrawColumns(float x, float y, float h, string name, string kills,
            string damage, string lost, string left, GUIStyle nameStyle, GUIStyle numberStyle, float inset = 0f)
        {
            GUI.Label(new Rect(x + 12 + inset, y, 170 - inset, h), name, nameStyle);
            GUI.Label(new Rect(x + 186, y, 56, h), kills, numberStyle);
            GUI.Label(new Rect(x + 246, y, 76, h), damage, numberStyle);
            GUI.Label(new Rect(x + 326, y, 56, h), lost, numberStyle);
            GUI.Label(new Rect(x + 386, y, 56, h), left, numberStyle);
        }

        private void EnsureStyles()
        {
            if (_heading != null) return;
            _heading = Label(50, Gold, TextAnchor.MiddleCenter, true);
            _defeatHeading = Label(50, Terracotta, TextAnchor.MiddleCenter, true);
            _detailStyle = Label(18, Muted, TextAnchor.MiddleCenter);
            _sideTitle = Label(28, Gold, TextAnchor.MiddleLeft, true);
            _sideControl = Label(15, Muted, TextAnchor.MiddleRight, true);
            _caption = Label(16, Muted, TextAnchor.MiddleLeft);
            _captionNumber = Label(16, Muted, TextAnchor.MiddleRight);
            _name = Label(19, Ivory, TextAnchor.MiddleLeft);
            _routed = Label(19, Terracotta, TextAnchor.MiddleLeft);
            _number = Label(20, Ivory, TextAnchor.MiddleRight, true);
            _total = Label(21, Gold, TextAnchor.MiddleLeft, true);
            _totalNumber = Label(22, Gold, TextAnchor.MiddleRight, true);
            _mvp = Label(19, Gold, TextAnchor.MiddleLeft, true);

            _goldButton = MakeTexture(Gold);
            _goldHover = MakeTexture(new Color(1f, 0.86f, 0.58f));
            _darkButton = MakeTexture(Header);
            _darkHover = MakeTexture(new Color(0.29f, 0.24f, 0.17f));
            _primary = ButtonStyle(new Color(0.10f, 0.08f, 0.05f), _goldButton, _goldHover);
            _secondary = ButtonStyle(Ivory, _darkButton, _darkHover);
        }

        private static GUIStyle Label(int size, Color color, TextAnchor alignment, bool bold = false)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                font = Loc.FontFor(size),
                fontSize = size,
                fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                alignment = alignment,
                padding = new RectOffset(),
                clipping = TextClipping.Clip
            };
            style.normal.textColor = color;
            return style;
        }

        private static GUIStyle ButtonStyle(Color color, Texture2D normal, Texture2D hover)
        {
            var style = new GUIStyle(GUI.skin.button)
            {
                font = Loc.FontFor(20),
                fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(), border = new RectOffset()
            };
            style.normal.background = normal;
            style.hover.background = style.active.background = style.focused.background = hover;
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = color;
            return style;
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private static Texture2D MakeTexture(Color color)
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private void OnDestroy()
        {
            Destroy(_goldButton);
            Destroy(_goldHover);
            Destroy(_darkButton);
            Destroy(_darkHover);
        }
    }
}
