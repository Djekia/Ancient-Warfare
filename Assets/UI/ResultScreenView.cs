using UnityEngine;
using System.Collections.Generic;
using AncientWarfare.Sim;
using AncientWarfare.Presentation;

namespace AncientWarfare.UI
{
    // End-of-battle summary screen, centered on screen.
    // Presentation-only — reads BattleFlow.ResultSummary() and Bootstrap API, never mutates sim.
    public class ResultScreenView : MonoBehaviour
    {
        private BattleBootstrap _b;

        private static readonly Color PanelBg = new Color(0.10f, 0.085f, 0.065f, 0.88f);
        private static readonly Color GoldAccent = new Color(0.85f, 0.68f, 0.32f);
        private static readonly Color TextCream = new Color(0.93f, 0.88f, 0.76f);

        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        private void OnGUI()
        {
            if (_b == null || _b.Flow == null) return;
            if (!_b.Flow.IsEnd()) return;
            Color previousColor = GUI.color;
            int previousFontSize = GUI.skin.label.fontSize;
            int previousDepth = GUI.depth;
            GUI.depth = -10;

            // Dim the screen
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Centered panel
            Rect panelRect = new Rect(Screen.width / 2 - 220, Screen.height / 2 - 160, 440, 320);
            GUI.color = PanelBg;
            GUI.DrawTexture(panelRect, Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Title: VICTORY / DEFEAT / DRAW
            string title;
            if (_b.Flow.Draw) title = "DRAW";
            else if (_b.Flow.Winner == 0) title = "VICTORY";
            else title = "DEFEAT";

            GUI.skin.label.fontSize = 28;
            GUI.color = GoldAccent;
            GUI.Label(new Rect(Screen.width / 2 - 140, Screen.height / 2 - 130, 280, 40), title);
            GUI.color = Color.white;

            // Body: result summary
            Dictionary<string, object> res = _b.Flow.ResultSummary();

            // Read result values safely with ContainsKey / Convert
            int winner = -1;
            bool draw = false;
            Dictionary<string, object> sideA = null;
            Dictionary<string, object> sideB = null;

            if (res != null)
            {
                if (res.ContainsKey("winner")) winner = System.Convert.ToInt32(res["winner"]);
                if (res.ContainsKey("draw")) draw = System.Convert.ToBoolean(res["draw"]);

                if (res.ContainsKey("a")) sideA = res["a"] as Dictionary<string, object>;
                if (res.ContainsKey("b")) sideB = res["b"] as Dictionary<string, object>;
            }

            // Helper to read a side dict
            System.Func<Dictionary<string, object>, int, string, string> readSide = (side, teamIdx, teamName) =>
            {
                int formations = 0, total = 0, alive = 0, casualties = 0, routed = 0, routedFormations = 0;

                if (side != null)
                {
                    if (side.ContainsKey("formations")) formations = System.Convert.ToInt32(side["formations"]);
                    if (side.ContainsKey("total")) total = System.Convert.ToInt32(side["total"]);
                    if (side.ContainsKey("alive")) alive = System.Convert.ToInt32(side["alive"]);
                    if (side.ContainsKey("casualties")) casualties = System.Convert.ToInt32(side["casualties"]);
                    if (side.ContainsKey("routed")) routed = System.Convert.ToInt32(side["routed"]);
                    if (side.ContainsKey("routed_formations")) routedFormations = System.Convert.ToInt32(side["routed_formations"]);
                }

                return $"{teamName}\n\nAlive {alive}/{total}\nCasualties {casualties}\nRouted {routed}";
            };

            // Show two columns: ROME vs ENEMY
            GUI.skin.label.fontSize = 14;
            GUI.color = TextCream;

            string leftText = readSide(sideA, 0, "ROME");
            string rightText = readSide(sideB, 1, "ENEMY");

            // Layout: two labels side by side within the panel
            float labelY = Screen.height / 2 - 50;
            GUI.Label(new Rect(Screen.width / 2 - 200, labelY, 200, 120), leftText);
            GUI.Label(new Rect(Screen.width / 2 + 20, labelY, 200, 120), rightText);

            // FIGHT AGAIN button
            if (GUI.Button(new Rect(Screen.width / 2 - 80, Screen.height / 2 + 100, 160, 32), "FIGHT AGAIN"))
                _b.Restart();
            GUI.skin.label.fontSize = previousFontSize;
            GUI.depth = previousDepth;
            GUI.color = previousColor;
        }
    }
}