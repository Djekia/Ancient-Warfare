using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Minimal playable input: left-click selects a formation, right-click moves (or attacks an
    // enemy formation under the cursor). Keyboard: Space begin/pause, Tab cycle own formations,
    // H halt, Esc deselect, R restart, [ / ] speed. A polished input layer can replace this by
    // disabling BattleBootstrap.EnableDebugInput and using the same public API.
    public class SimpleBattleInput : MonoBehaviour
    {
        private BattleBootstrap _game;

        private void Awake() => _game = GetComponent<BattleBootstrap>();

        private void Update()
        {
            if (_game == null || _game.Sim == null) return;

            bool overUi = _game.BlocksWorldInput != null && _game.BlocksWorldInput(Input.mousePosition);
            if (!overUi && Input.GetMouseButtonDown(0))
            {
                if (_game.RaycastGround(Input.mousePosition, out Vector3 world))
                {
                    int fid = _game.FormationAtWorld(world);
                    _game.SelectFormation(fid);
                }
            }

            if (!overUi && Input.GetMouseButtonDown(1))
            {
                int sel = _game.SelectedFormation;
                if (sel >= 0 && _game.RaycastGround(Input.mousePosition, out Vector3 world))
                {
                    int target = _game.FormationAtWorld(world);
                    int selTeam = _game.Sim.FormationSystem.Formations[sel].Team;
                    if (target >= 0 && target != sel &&
                        _game.Sim.FormationSystem.Formations[target].Team != selTeam)
                        _game.OrderAttackFormation(target);
                    else
                        _game.OrderMoveTo(world);
                }
            }

            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (_game.Flow != null && _game.Flow.IsDeploy()) _game.BeginBattle();
                else _game.TogglePause();
            }
            if (Input.GetKeyDown(KeyCode.Tab)) CycleSelection();
            if (Input.GetKeyDown(KeyCode.Escape)) _game.SelectFormation(-1);
            if (Input.GetKeyDown(KeyCode.H)) _game.OrderHalt();
            if (Input.GetKeyDown(KeyCode.R)) _game.Restart();
            if (Input.GetKeyDown(KeyCode.RightBracket)) _game.SpeedUp();
            if (Input.GetKeyDown(KeyCode.LeftBracket)) _game.SpeedDown();
        }

        private void CycleSelection()
        {
            var forms = _game.Sim.FormationSystem.Formations;
            int n = forms.Count;
            if (n == 0) return;
            int start = _game.SelectedFormation;
            for (int step = 1; step <= n; step++)
            {
                int fid = (start + step) % n;
                if (fid < 0) fid += n;
                if (forms[fid].Team == 0 && _game.Sim.AliveCount(fid) > 0)
                {
                    _game.SelectFormation(fid);
                    return;
                }
            }
        }
    }
}