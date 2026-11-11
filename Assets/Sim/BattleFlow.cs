using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // Outer battle state machine + win/loss check. Never mutates soldiers/formations directly:
    // deployment freezes the shared GameClock, and every order travels through BattleSimulation's
    // enqueue API. Presentation reads this object; it never writes the sim.
    // Ported from battle_flow.gd.
    //
    // Win/loss: a side with 0 living soldiers loses; a side whose every living soldier has been
    // routing for > ROUT_END_SECONDS loses; both on the same tick = draw.
    public class BattleFlow
    {
        public const int DEPLOY = 0;
        public const int BATTLE = 1;
        public const int END = 2;
        public const float ROUT_END_SECONDS = 5f;

        public static readonly string[] DEPLOY_ORDERS =
            { "move", "deploy_line", "rotate", "layout", "width", "reform", "halt" };

        public BattleSimulation Sim;
        public GameClock Clock;
        public int State = DEPLOY;
        public int Winner = -1;
        public bool Draw = false;
        public bool Ended = false;
        private float[] _routingTime = { 0f, 0f };

        public void Setup(BattleSimulation battle, GameClock gameClock)
        {
            Sim = battle;
            Clock = gameClock;
            State = DEPLOY;
            Winner = -1;
            Draw = false;
            Ended = false;
            _routingTime = new[] { 0f, 0f };
        }

        public void Start()
        {
            State = DEPLOY;
            Winner = -1;
            Draw = false;
            Ended = false;
            _routingTime = new[] { 0f, 0f };
            if (Clock != null) Clock.GameSpeed = 0f;
        }

        public void BeginBattle()
        {
            if (State != DEPLOY) return;
            State = BATTLE;
            _routingTime = new[] { 0f, 0f };
            if (Clock != null && Clock.IsPaused()) Clock.TogglePause();
        }

        public bool IsDeploy() => State == DEPLOY;
        public bool IsBattle() => State == BATTLE;
        public bool IsEnd() => State == END;

        public bool CanAcceptOrder(int formationId, string orderType)
        {
            if (Sim == null || State == END) return false;
            if (formationId < 0 || formationId >= Sim.FormationSystem.Formations.Count) return false;
            if (State == BATTLE) return true;
            FormationData form = Sim.FormationSystem.Formations[formationId];
            if (form.Team != 0) return false;
            return System.Array.IndexOf(DEPLOY_ORDERS, orderType) >= 0;
        }

        // Called once per fixed tick AFTER the sim has ticked (normally only during BATTLE).
        public void Tick(float dt)
        {
            if (State != BATTLE || dt <= 0f || Sim == null) return;

            int[] living = { 0, 0 };
            int[] unrouted = { 0, 0 };
            for (int fid = 0; fid < Sim.FormationSystem.Formations.Count; fid++)
            {
                FormationData form = Sim.FormationSystem.Formations[fid];
                if (form.Team < 0 || form.Team > 1) continue;
                int alive = Sim.AliveCount(fid);
                if (alive <= 0) continue;
                living[form.Team] += alive;
                if (Sim.Morale == null || !Sim.Morale.IsRouting(fid)) unrouted[form.Team] += alive;
            }

            for (int team = 0; team < 2; team++)
            {
                if (living[team] > 0 && unrouted[team] == 0) _routingTime[team] += dt;
                else _routingTime[team] = 0f;
            }

            bool aDead = living[0] == 0;
            bool bDead = living[1] == 0;
            if (aDead || bDead)
            {
                if (aDead && bDead) EndDraw();
                else if (aDead) End(1);
                else End(0);
                return;
            }

            bool aRouted = living[0] > 0 && unrouted[0] == 0 && _routingTime[0] >= ROUT_END_SECONDS;
            bool bRouted = living[1] > 0 && unrouted[1] == 0 && _routingTime[1] >= ROUT_END_SECONDS;
            if (aRouted || bRouted)
            {
                if (aRouted && bRouted) EndDraw();
                else if (aRouted) End(1);
                else End(0);
            }
        }

        private void End(int winningTeam)
        {
            State = END; Ended = true; Draw = false; Winner = winningTeam;
            if (Clock != null) Clock.GameSpeed = 0f;
        }

        private void EndDraw()
        {
            State = END; Ended = true; Draw = true; Winner = -1;
            if (Clock != null) Clock.GameSpeed = 0f;
        }

        public Dictionary<string, object> ResultSummary()
        {
            return new Dictionary<string, object>
            {
                { "state", State },
                { "ended", Ended },
                { "winner", Winner },
                { "draw", Draw || (Ended && Winner < 0) },
                { "a", SideSummary(Sim, 0) },
                { "b", SideSummary(Sim, 1) },
            };
        }

        // Pure, read-only aggregation for one team. Never mutates the sim.
        public static Dictionary<string, object> SideSummary(BattleSimulation battle, int team)
        {
            int total = 0, alive = 0, routedAlive = 0, routedFormations = 0, formations = 0;
            if (battle != null && battle.FormationSystem != null)
            {
                for (int fid = 0; fid < battle.FormationSystem.Formations.Count; fid++)
                {
                    FormationData form = battle.FormationSystem.Formations[fid];
                    if (form.Team != team) continue;
                    formations++;
                    total += form.MemberCount;
                    int a = battle.AliveCount(fid);
                    alive += a;
                    if (battle.Morale != null && battle.Morale.IsRouting(fid))
                    {
                        routedFormations++;
                        routedAlive += a;
                    }
                }
            }
            return new Dictionary<string, object>
            {
                { "team", team },
                { "formations", formations },
                { "total", total },
                { "alive", alive },
                { "casualties", total - alive },
                { "routed", routedAlive },
                { "routed_formations", routedFormations },
            };
        }

        // Resolve an army preset into setup specs: one formation per unit in the composition,
        // arranged side-by-side in a grid inside the side's deployment rectangle. Returns an empty
        // list when the faction/preset/composition cannot be resolved (caller keeps its fallback).
        public static List<FormationSpec> PresetSpecs(string factionId, string presetName, int team,
            Vector2 zoneCenter, Vector2 faceDir, Vector2 halfExtent)
        {
            var outp = new List<FormationSpec>();
            if (string.IsNullOrEmpty(presetName)) return outp;
            FactionDefinition faction = ArmyPresets.GetFaction(factionId);
            if (faction == null) return outp;
            FactionDefinition.ArmyPreset preset = faction.FindPreset(presetName);
            if (preset == null) return outp;

            var units = new List<UnitDefinition>();
            foreach (var entry in preset.Composition)
            {
                UnitDefinition unit = faction.FindUnit(entry.UnitName);
                if (unit == null) continue;
                int count = Mathf.Max(0, entry.Count);
                for (int k = 0; k < count; k++) units.Add(unit);
            }
            if (units.Count == 0) return outp;

            Vector2 forward = faceDir;
            if (forward.sqrMagnitude < 0.0001f) forward = new Vector2(1f, 0f);
            forward = forward.normalized;
            Vector2 right = new Vector2(-forward.y, forward.x);

            float frontageHalf = Mathf.Abs(right.x) * halfExtent.x + Mathf.Abs(right.y) * halfExtent.y;
            float depthHalf = Mathf.Abs(forward.x) * halfExtent.x + Mathf.Abs(forward.y) * halfExtent.y;
            float usableRight = Mathf.Max(0.5f, frontageHalf * 2f - 2f);
            float usableDepth = Mathf.Max(0.5f, depthHalf * 2f - 2f);

            int n = units.Count;
            int cols = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(2f * n)), 1, n);
            int rows = Mathf.CeilToInt((float)n / cols);
            float stepRight = usableRight / cols;
            float stepDepth = usableDepth / Mathf.Max(1, rows);
            float yaw = Mathf.Atan2(forward.x, forward.y);

            for (int i = 0; i < n; i++)
            {
                int col = i % cols;
                int row = Mathf.FloorToInt((float)i / cols);
                float offRight = (col - (cols - 1) * 0.5f) * stepRight;
                float offDepth = ((rows - 1) * 0.5f - row) * stepDepth;
                float wx = zoneCenter.x + right.x * offRight + forward.x * offDepth;
                float wz = zoneCenter.y + right.y * offRight + forward.y * offDepth;
                wx = Mathf.Clamp(wx, zoneCenter.x - halfExtent.x, zoneCenter.x + halfExtent.x);
                wz = Mathf.Clamp(wz, zoneCenter.y - halfExtent.y, zoneCenter.y + halfExtent.y);
                outp.Add(new FormationSpec
                {
                    Anchor = new Vector3(wx, 0f, wz),
                    Yaw = yaw,
                    Team = team,
                    Color = faction.FactionColor,
                    Def = units[i],
                    UnitName = units[i].UnitName,
                });
            }
            return outp;
        }
    }
}