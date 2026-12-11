using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    public enum BattleMode { Field, Timed, HoldGround, CitySiege }
    public enum BattleDifficulty { Easy, Standard, Hard }
    public enum BattleEndReason { None, Elimination, Rout, TimeLimit, Objective, Capture }

    public struct BattleRules
    {
        public const int MaxFormationsPerSide = 14;
        public const int MaxSiegeRams = 2;
        public BattleMode Mode;
        public BattleDifficulty Difficulty;
        public int PlayerTeam;
        public int TimeLimitSeconds;
        // City Siege: which team attacks (0 = Army A attacks / Army B defends, 1 = Army B attacks / Army A defends).
        public int SiegeAttackerTeam;
        // City Siege: number of battering rams given to the attacker (0..2, capped at MaxSiegeRams).
        public int SiegeRams;

        public static BattleRules Standard => new BattleRules { Difficulty = BattleDifficulty.Standard, SiegeRams = MaxSiegeRams };

        public string ModeName => Mode == BattleMode.Timed ? "Timed Battle"
            : Mode == BattleMode.HoldGround ? "Hold Ground"
            : Mode == BattleMode.CitySiege ? "City Siege" : "Field Battle";

        public bool IsValid => PlayerTeam >= -1 && PlayerTeam <= 1 && TimeLimitSeconds >= 0
            && TimeLimitSeconds <= 3600 && (Mode != BattleMode.Timed || TimeLimitSeconds > 0)
            && SiegeAttackerTeam >= 0 && SiegeAttackerTeam <= 1
            && SiegeRams >= 0 && SiegeRams <= MaxSiegeRams
            && System.Enum.IsDefined(typeof(BattleMode), Mode)
            && System.Enum.IsDefined(typeof(BattleDifficulty), Difficulty);
    }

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
        public const float ObjectiveRadius = 14f;
        public const float ObjectiveSeconds = 40f;
        // City Siege: attackers must conquer the centre plaza by holding it uncontested for 3 minutes.
        public const float CaptureRadius = 12f;
        public const float CaptureSeconds = 180f;

        public BattleRules Rules { get; private set; } = BattleRules.Standard;
        public BattleEndReason EndReason { get; private set; }
        public Vector2 Objective { get; private set; }
        public float ElapsedSeconds => (float)_elapsed;
        public float ControlSeconds(int team) => (float)_control[team];

        // True for every mode that scores an uncontested presence on the objective point.
        public bool HasObjective
            => Rules.Mode == BattleMode.HoldGround || Rules.Mode == BattleMode.CitySiege;
        public bool IsSiege => Rules.Mode == BattleMode.CitySiege;
        public int AttackerTeam => Rules.SiegeAttackerTeam == 1 ? 1 : 0;
        public int DefenderTeam => 1 - AttackerTeam;
        public bool IsAttacker(int team) => IsSiege && team == AttackerTeam;
        public bool IsDefender(int team) => IsSiege && team == DefenderTeam;
        // City Siege cannot be won from the flag until at least one gate has been breached.
        public bool SiegeBreachOpen
            => !IsSiege || Sim == null || Sim.Siege == null || !Sim.Siege.Active || Sim.Siege.AnyBreach;
        // Radius / target seconds of the objective circle for the active mode.
        public float ActiveObjectiveRadius => IsSiege ? CaptureRadius : ObjectiveRadius;
        public float ActiveObjectiveSeconds => IsSiege ? CaptureSeconds : ObjectiveSeconds;

        private double _elapsed;
        private readonly double[] _control = new double[2];
        private readonly float[] _routingTime = new float[2];
        private readonly int[] _living = new int[2];
        private readonly int[] _unrouted = new int[2];
        private readonly int[] _initial = new int[2];

        public void Setup(BattleSimulation battle, GameClock gameClock)
        {
            Setup(battle, gameClock, BattleRules.Standard);
        }

        public void Setup(BattleSimulation battle, GameClock gameClock, BattleRules rules)
        {
            Setup(battle, gameClock, rules, Vector2.zero, false);
        }

        // `hasObjective` lets the caller author the flag position (the city maps do); when it is
        // false an objective mode falls back to the nearest passable ground around the origin.
        public void Setup(BattleSimulation battle, GameClock gameClock, BattleRules rules,
            Vector2 objective, bool hasObjective)
        {
            Sim = battle;
            Clock = gameClock;
            Rules = rules;
            if (hasObjective) Objective = objective;
            else if ((rules.Mode == BattleMode.HoldGround || rules.Mode == BattleMode.CitySiege)
                && Sim != null)
                Objective = Sim.Services.Terrain.NearestPassable(Vector2.zero, 84f, 3f);
            else Objective = Vector2.zero;
            State = DEPLOY;
            Winner = -1;
            Draw = false;
            Ended = false;
            System.Array.Clear(_routingTime, 0, _routingTime.Length);
        }

        public void Start()
        {
            State = DEPLOY;
            Winner = -1;
            Draw = false;
            Ended = false;
            System.Array.Clear(_routingTime, 0, _routingTime.Length);
            if (Clock != null) Clock.GameSpeed = 0f;
        }

        public void BeginBattle()
        {
            if (State != DEPLOY) return;
            State = BATTLE;
            EndReason = BattleEndReason.None;
            _elapsed = 0;
            System.Array.Clear(_control, 0, _control.Length);
            System.Array.Clear(_initial, 0, _initial.Length);
            if (Sim != null)
            {
                foreach (var form in Sim.FormationSystem.Formations)
                    if (form.Team == 0 || form.Team == 1) _initial[form.Team] += form.MemberCount;
            }
            System.Array.Clear(_routingTime, 0, _routingTime.Length);
            // BATTLE always begins with a running clock: resume from deployment's frozen
            // speed and guarantee a positive GameSpeed instead of trusting the pause toggle.
            if (Clock != null && Clock.IsPaused()) Clock.TogglePause();
            if (Clock != null && Clock.GameSpeed <= 0f) Clock.GameSpeed = GameClock.SPEEDS[1];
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
            if (form.Team != Rules.PlayerTeam) return false;
            return System.Array.IndexOf(DEPLOY_ORDERS, orderType) >= 0;
        }

        // Called once per fixed tick AFTER the sim has ticked (normally only during BATTLE).
        public void Tick(float dt)
        {
            if (State != BATTLE || dt <= 0f || Sim == null) return;

            _elapsed += dt;
            System.Array.Clear(_living, 0, _living.Length);
            System.Array.Clear(_unrouted, 0, _unrouted.Length);
            int present = 0;
            bool objectiveMode = HasObjective;
            float objectiveRadiusSq = ActiveObjectiveRadius * ActiveObjectiveRadius;
            for (int fid = 0; fid < Sim.FormationSystem.Formations.Count; fid++)
            {
                FormationData form = Sim.FormationSystem.Formations[fid];
                if (form.Team < 0 || form.Team > 1) continue;
                int alive = Sim.AliveCount(fid);
                if (alive <= 0) continue;
                _living[form.Team] += alive;
                if (Sim.Morale != null && Sim.Morale.IsRouting(fid)) continue;
                _unrouted[form.Team] += alive;
                if (objectiveMode && present != 3)
                {
                    Vector3 center = Sim.FormationCenter(fid);
                    if ((new Vector2(center.x, center.z) - Objective).sqrMagnitude <= objectiveRadiusSq)
                        present |= 1 << form.Team;
                }
            }

            for (int team = 0; team < 2; team++)
            {
                if (_living[team] > 0 && _unrouted[team] == 0) _routingTime[team] += dt;
                else _routingTime[team] = 0f;
            }

            bool aDead = _living[0] == 0;
            bool bDead = _living[1] == 0;
            if (aDead || bDead)
            {
                EndReason = BattleEndReason.Elimination;
                if (aDead && bDead) EndDraw();
                else if (aDead) End(1);
                else End(0);
                return;
            }

            bool aRouted = _living[0] > 0 && _unrouted[0] == 0 && _routingTime[0] >= ROUT_END_SECONDS;
            bool bRouted = _living[1] > 0 && _unrouted[1] == 0 && _routingTime[1] >= ROUT_END_SECONDS;
            if (aRouted || bRouted)
            {
                EndReason = BattleEndReason.Rout;
                if (aRouted && bRouted) EndDraw();
                else if (aRouted) End(1);
                else End(0);
                return;
            }

            if (objectiveMode && (present == 1 || present == 2))
            {
                int team = present == 1 ? 0 : 1;
                // In City Siege, only the attacker conquers the city by holding the centre plaza
                // uncontested for 3 minutes (after a gate is breached). Defenders win by routing
                // or destroying the attackers, or surviving until the time limit.
                bool canScore = IsSiege ? (team == AttackerTeam && SiegeBreachOpen) : true;
                if (canScore)
                {
                    _control[team] += dt;
                    if (_control[team] + 0.0001 >= ActiveObjectiveSeconds)
                    {
                        EndReason = IsSiege ? BattleEndReason.Capture : BattleEndReason.Objective;
                        End(team);
                        return;
                    }
                }
            }

            if (Rules.TimeLimitSeconds <= 0 || _elapsed + 0.0001 < Rules.TimeLimitSeconds) return;
            EndReason = BattleEndReason.TimeLimit;
            if (Rules.Mode == BattleMode.CitySiege)
            {
                // Time ran out before the attackers conquered the city: defenders hold the city.
                End(DefenderTeam);
                return;
            }
            double lead = 0;
            if (Rules.Mode == BattleMode.Timed)
                lead = (long)_unrouted[0] * _initial[1] - (long)_unrouted[1] * _initial[0];
            else if (Rules.Mode == BattleMode.HoldGround)
                lead = _control[0] - _control[1];
            if (System.Math.Abs(lead) < 0.0001) EndDraw();
            else End(lead > 0 ? 0 : 1);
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
                { "siege_breach_open", SiegeBreachOpen },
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

            return CompositionSpecs(faction, preset.Composition, team, zoneCenter, faceDir, halfExtent);
        }

        public static List<FormationSpec> CompositionSpecs(FactionDefinition faction,
            IReadOnlyList<FactionDefinition.CompositionEntry> composition, int team,
            Vector2 zoneCenter, Vector2 faceDir, Vector2 halfExtent)
        {
            var outp = new List<FormationSpec>();
            var units = new List<UnitDefinition>();
            foreach (var entry in composition)
            {
                UnitDefinition unit = faction.FindUnit(entry.UnitName);
                if (unit == null) continue;
                int count = Mathf.Max(0, entry.Count);
                for (int k = 0; k < count; k++) units.Add(unit);
            }
            if (units.Count == 0) return outp;

            // Stable echelon sort: melee infantry front, cavalry & missiles behind, general rear.
            units = SortByTacticalEchelon(units);

            Vector2 forward = faceDir;
            if (forward.sqrMagnitude < 0.0001f) forward = new Vector2(1f, 0f);
            forward = forward.normalized;
            Vector2 right = new Vector2(-forward.y, forward.x);

            // Divide the world-aligned rectangle into cells. Fit the rotated rank footprint
            // in its cell before spawning, so wide ranks never spill outside the marked area
            // or overlap another formation even when armies face diagonally.
            int n = units.Count;
            var files = new int[n];
            var candidate = new int[n];
            var area = new Vector2(Mathf.Max(0.5f, halfExtent.x * 2f - 1f),
                Mathf.Max(0.5f, halfExtent.y * 2f - 1f));
            int columns = Mathf.CeilToInt(Mathf.Sqrt(n));
            int rows = Mathf.CeilToInt(n / (float)columns);
            float bestScore = float.PositiveInfinity;
            for (int cols = 1; cols <= n; cols++)
            {
                int rowCount = Mathf.CeilToInt(n / (float)cols);
                var cell = new Vector2(area.x / cols, area.y / rowCount);
                float score = (cols * rowCount - n) * 0.4f + Mathf.Abs(cols - rowCount) * 2.5f;
                if (n >= 4 && (cols == 1 || rowCount == 1)) score += 100f;
                for (int i = 0; i < n; i++)
                {
                    UnitDefinition unit = units[i];
                    int fit = FindDeploymentFiles(unit, cell, right, forward);
                    if (fit == 0)
                    {
                        score += 10000f;
                        fit = Mathf.Min(unit.Files, Mathf.CeilToInt(Mathf.Sqrt(unit.UnitSize)));
                    }
                    candidate[i] = fit;
                    score += Mathf.Abs(fit - unit.Files);
                }
                if (score >= bestScore) continue;
                bestScore = score;
                columns = cols;
                rows = rowCount;
                System.Array.Copy(candidate, files, n);
            }

            var positions = new List<Vector2>(columns * rows);
            for (int row = 0; row < rows; row++)
            for (int col = 0; col < columns; col++)
                positions.Add(new Vector2(((col + 0.5f) / columns - 0.5f) * area.x,
                    ((row + 0.5f) / rows - 0.5f) * area.y));

            positions.Sort((a, b) =>
            {
                int front = Mathf.RoundToInt(Vector2.Dot(b, forward)).CompareTo(
                    Mathf.RoundToInt(Vector2.Dot(a, forward)));
                return front != 0 ? front : Vector2.Dot(a, right).CompareTo(Vector2.Dot(b, right));
            });
            float yaw = Mathf.Atan2(forward.x, forward.y);
            for (int i = 0; i < n; i++)
            {
                Vector2 position = zoneCenter + positions[i];
                outp.Add(new FormationSpec
                {
                    Anchor = new Vector3(position.x, 0f, position.y),
                    Yaw = yaw,
                    Files = files[i],
                    Team = team,
                    Color = faction.FactionColor,
                    Def = units[i],
                    UnitName = units[i].UnitName,
                });
            }
            return outp;
        }

        private static List<UnitDefinition> SortByTacticalEchelon(List<UnitDefinition> units)
        {
            var indexed = new List<(UnitDefinition unit, int echelon, int index)>(units.Count);
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                int echelon = u.IsGeneral ? 3
                    : (u.WeaponType == WeaponType.Missile ? 2
                    : (u.UnitClass == UnitClass.Cavalry ? 1 : 0));
                indexed.Add((u, echelon, i));
            }
            indexed.Sort((a, b) =>
            {
                int cmp = a.echelon.CompareTo(b.echelon);
                return cmp != 0 ? cmp : a.index.CompareTo(b.index);
            });
            var sorted = new List<UnitDefinition>(units.Count);
            for (int i = 0; i < indexed.Count; i++) sorted.Add(indexed[i].unit);
            return sorted;
        }

        private static int FindDeploymentFiles(UnitDefinition unit, Vector2 cell, Vector2 right, Vector2 forward)
        {
            for (int files = Mathf.Clamp(unit.Files, 1, unit.UnitSize); files >= 1; files--)
            {
                float width = (files - 1) * unit.Spacing;
                float depth = (Mathf.CeilToInt(unit.UnitSize / (float)files) - 1) * unit.Spacing;
                float x = Mathf.Abs(right.x) * width + Mathf.Abs(forward.x) * depth;
                float z = Mathf.Abs(right.y) * width + Mathf.Abs(forward.y) * depth;
                if (x + 0.75f <= cell.x && z + 0.75f <= cell.y) return files;
            }
            return 0;
        }
    }
}