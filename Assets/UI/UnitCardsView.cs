using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;

namespace AncientWarfare.UI
{
    // Bottom-row unit cards for TEAM 0 formations only.
    // Clicking a card selects the formation via BattleBootstrap.SelectFormation(fid).
    // Presentation-only — reads the sim/formation data, never mutates soldiers/formations.
    public class UnitCardsView : MonoBehaviour
    {
        private BattleBootstrap _b;

        private static readonly Color PanelBg = new Color(0.10f, 0.085f, 0.065f, 0.88f);
        private static readonly Color TextCream = new Color(0.93f, 0.88f, 0.76f);
        private static readonly Color GoldAccent = new Color(0.85f, 0.68f, 0.32f);
        private static readonly Color RouteRed = new Color(0.9f, 0.4f, 0.3f, 0.6f);
        private static readonly Color Team0Red = new Color(0.78f, 0.22f, 0.18f);

        private readonly System.Collections.Generic.List<int> _team0Ids = new System.Collections.Generic.List<int>();
        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        private void OnGUI()
        {
            if (_b == null || _b.Sim == null || _b.Sim.FormationSystem == null || _b.Flow.IsEnd()) return;

            // Gather TEAM 0 formation IDs
            var team0Ids = _team0Ids;
            team0Ids.Clear();
            if (_b.Sim.FormationSystem.Formations != null)
            {
                foreach (var form in _b.Sim.FormationSystem.Formations)
                {
                    if (form.Team == 0) team0Ids.Add(form.Id);
                }
            }

            if (team0Ids.Count == 0) return;

            int cardW = 132;
            int cardH = 86;
            int spacing = 8;
            int startY = Screen.height - 96;

            // If too many for one row, shrink width to fit Screen.width
            int maxCardsPerRow = Mathf.Max(1, (Screen.width - 20) / (cardW + spacing));
            if (team0Ids.Count > maxCardsPerRow)
            {
                cardW = Mathf.Max(80, (Screen.width - 20 - (maxCardsPerRow - 1) * spacing) / maxCardsPerRow);
            }

            for (int i = 0; i < team0Ids.Count; i++)
            {
                int fid = team0Ids[i];
                int row = i / maxCardsPerRow;
                int col = i % maxCardsPerRow;
                int x = 10 + col * (cardW + spacing);
                int y = startY - row * (cardH + spacing);

                // Clamp y so we don't go off the top of the screen
                if (y < 0) y = 0;

                Rect cardRect = new Rect(x, y, cardW, cardH);

                // Highlight gold border if selected
                bool isSelected = _b.SelectedFormation == fid;

                GUI.color = PanelBg;
                // Draw panel; if selected, draw a gold outline via button styling
                if (isSelected)
                {
                    GUI.color = GoldAccent;
                    GUI.Box(cardRect, GUIContent.none);
                }
                else
                {
                    GUI.Box(cardRect, GUIContent.none);
                }
                GUI.color = Color.white;

                // Read formation data safely
                FormationData form = null;
                if (_b.Sim.FormationSystem.Formations != null &&
                    fid >= 0 && fid < _b.Sim.FormationSystem.Formations.Count)
                {
                    form = _b.Sim.FormationSystem.Formations[fid];
                }

                // --- Card content: draw AFTER the button so it overlays ---
                // We use GUI.Button with GUIContent.none so the button is invisible but clickable,
                // then draw labels on top.

                // Build tooltip/content text strings
                string unitName = "?";
                string aliveTotal = "";
                string status = "";
                Color statusColor = Color.white;
                Color nameColor = TextCream;

                if (form != null && fid < _b.Sim.FormationDefs.Count && _b.Sim.FormationDefs[fid] != null)
                {
                    string rawName = _b.Sim.FormationDefs[fid].UnitName;
                    // Truncate to ~14 chars
                    unitName = rawName.Length > 14 ? rawName.Substring(0, 14) : rawName;
                    nameColor = Team0Red;

                    int alive = _b.Sim?.AliveCount(fid) ?? 0;
                    int total = form.MemberCount;
                    aliveTotal = $"{alive}/{total}";

                    // Status
                    if (_b.Sim?.Morale != null && _b.Sim.Morale.IsRouting(fid))
                    {
                        status = "ROUTING";
                        statusColor = RouteRed;
                    }
                    else if (alive <= 0)
                    {
                        status = "LOST";
                        statusColor = RouteRed;
                    }
                    else
                    {
                        // Show WeaponType small
                        WeaponType wt = _b.Sim.FormationDefs[fid].WeaponType;
                        status = wt.ToString();
                        statusColor = Team0Red;
                    }
                }
                else
                {
                    // Guard: fallback
                    unitName = "?";
                    aliveTotal = "0/0";
                }

                // Button — invisible but clickable, fills the card rect
                if (GUI.Button(cardRect, GUIContent.none))
                {
                    _b.SelectFormation(fid);
                }

                // Draw labels ON TOP of the button area
                GUI.color = nameColor;
                GUI.Label(new Rect(cardRect.x + 5, cardRect.y + 5, cardW - 10, 20), unitName);

                GUI.color = statusColor;
                GUI.Label(new Rect(cardRect.x + 5, cardRect.y + 28, cardW - 10, 20), status);

                GUI.color = TextCream;
                GUI.Label(new Rect(cardRect.x + 5, cardRect.y + 50, cardW - 10, 20), aliveTotal);

                // Color swatch (small, top-right of card)
                if (form != null && form.MemberStart >= 0)
                {
                    Color swatchCol = Color.white;
                    if (_b.Sim.FormationSystem.Formations.Count > 0 &&
                        _b.Sim.Soldiers != null && form.MemberStart < _b.Sim.Soldiers.Count)
                    {
                        swatchCol = _b.Sim.FormationColorFor(form.MemberStart);
                    }
                    GUI.color = swatchCol;
                    GUI.Label(new Rect(cardRect.x + cardW - 20, cardRect.y + 3, 17, 17), GUIContent.none);
                    // Draw a small rect for the swatch
                    GUI.color = swatchCol;
                    Rect swatchRect = new Rect(cardRect.x + cardW - 20, cardRect.y + 3, 17, 17);
                    GUI.Box(swatchRect, GUIContent.none);
                }
                GUI.color = Color.white;
            }
        }
    }
}