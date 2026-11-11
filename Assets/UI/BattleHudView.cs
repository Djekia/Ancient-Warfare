using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;

namespace AncientWarfare.UI
{
    // In-battle HUD: top bar with battle state, alive counts, controls, and clock.
    // Presentation-only MonoBehaviour — reads the sim/flow/clock, never mutates soldiers/formations.
    public class BattleHudView : MonoBehaviour
    {
        private BattleBootstrap _b;

        // Warm palette
        private static readonly Color PanelBg = new Color(0.10f, 0.085f, 0.065f, 0.88f);
        private static readonly Color TextCream = new Color(0.93f, 0.88f, 0.76f);
        private static readonly Color GoldAccent = new Color(0.85f, 0.68f, 0.32f);
        private static readonly Color Team0Red = new Color(0.78f, 0.22f, 0.18f);
        private static readonly Color Team1Blue = new Color(0.30f, 0.45f, 0.70f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => BattleBootstrap.Created += Attach;

        private static void Attach(BattleBootstrap boot)
        {
            var ui = new GameObject("Battle UI");
            ui.transform.SetParent(boot.transform, false);
            ui.AddComponent<BattleHudView>();
            ui.AddComponent<UnitCardsView>();
            ui.AddComponent<ResultScreenView>();
            boot.BlocksWorldInput = p =>
            {
                if (boot.Flow.IsEnd()) return true;
                Vector2 gui = new Vector2(p.x, Screen.height - p.y);
                int count = 0;
                foreach (var f in boot.Sim.FormationSystem.Formations) if (f.Team == 0) count++;
                int columns = Mathf.Max(1, (Screen.width - 20) / 140);
                int rows = Mathf.CeilToInt(count / (float)columns);
                return new Rect(10, 10, 360, 92).Contains(gui)
                    || new Rect(Screen.width - 230, 10, 220, 80).Contains(gui)
                    || (rows > 0 && gui.y >= Screen.height - 96 - (rows - 1) * 94);
            };
        }

        private void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        private void OnGUI()
        {
            if (_b == null || _b.Sim == null || _b.Flow == null || _b.Flow.IsEnd()) return;

            int previousLabelSize = GUI.skin.label.fontSize;
            int previousButtonSize = GUI.skin.button.fontSize;
            Color previousColor = GUI.color;
            GUI.skin.label.fontSize = 14;
            GUI.skin.button.fontSize = 14;

            // ----- TOP-LEFT: battle state + alive counts + controls -----
            Rect leftArea = new Rect(10, 10, 360, 92);
            GUI.BeginGroup(leftArea);
            {
                // panel background
                GUI.color = PanelBg;
                GUI.Box(new Rect(0, 0, 360, 92), GUIContent.none);
                GUI.color = Color.white;

                // compute alive counts per team
                int a0 = 0, a1 = 0;
                if (_b.Sim.FormationSystem != null)
                {
                    foreach (var form in _b.Sim.FormationSystem.Formations)
                    {
                        if (form.Team == 0) a0 += _b.Sim?.AliveCount(form.Id) ?? 0;
                        else if (form.Team == 1) a1 += _b.Sim?.AliveCount(form.Id) ?? 0;
                    }
                }

                // Line 1: battle state
                string stateText;
                if (_b.Flow.IsDeploy()) stateText = "DEPLOYMENT — arrange your army";
                else if (_b.Flow.IsBattle()) stateText = "BATTLE";
                else stateText = "BATTLE OVER";

                GUI.color = TextCream;
                GUI.Label(new Rect(15, 15, 330, 20), stateText);
                GUI.color = Color.white;

                // Line 2: alive counts
                GUI.color = Team0Red;
                GUI.Label(new Rect(15, 38, 140, 20), $"Rome {a0}");
                GUI.color = Team1Blue;
                GUI.Label(new Rect(180, 38, 140, 20), $"Enemy {a1}");
                GUI.color = Color.white;

                // Line 3: controls
                float yCtrl = 66;
                if (_b.Flow.IsDeploy())
                {
                    if (GUI.Button(new Rect(15, yCtrl, 120, 24), "BEGIN BATTLE"))
                        _b.BeginBattle();
                }
                else if (_b.Flow.IsBattle())
                {
                    if (GUI.Button(new Rect(15, yCtrl, 80, 24), _b.Clock.IsPaused() ? "Resume" : "Pause"))
                        _b.TogglePause();
                    if (GUI.Button(new Rect(100, yCtrl, 60, 24), "Slower"))
                        _b.SpeedDown();
                    if (GUI.Button(new Rect(165, yCtrl, 60, 24), "Faster"))
                        _b.SpeedUp();
                }
                if (GUI.Button(new Rect(230, yCtrl, 80, 24), "Restart"))
                    _b.Restart();
            }
            GUI.EndGroup();

            // ----- TOP-RIGHT: clock + FPS -----
            Rect rightArea = new Rect(Screen.width - 230, 10, 220, 80);
            GUI.BeginGroup(rightArea);
            {
                GUI.color = PanelBg;
                GUI.Box(new Rect(0, 0, 220, 80), GUIContent.none);
                GUI.color = Color.white;

                // speed display
                GUI.color = TextCream;
                GUI.Label(new Rect(10, 10, 200, 20), $"Speed x{_b.Clock.GameSpeed:0.##}");
                if (_b.Flow.IsBattle() && _b.Clock.IsPaused())
                    GUI.Label(new Rect(10, 32, 200, 20), "PAUSED");
                GUI.color = Color.white;

                // FPS (smoothed)
                float fps = 1f / Time.unscaledDeltaTime;
                GUI.color = TextCream;
                GUI.Label(new Rect(10, 50, 200, 20), $"FPS {fps:0}");
                GUI.color = Color.white;
            }
            GUI.EndGroup();
            GUI.skin.label.fontSize = previousLabelSize;
            GUI.skin.button.fontSize = previousButtonSize;
            GUI.color = previousColor;
        }
    }
}