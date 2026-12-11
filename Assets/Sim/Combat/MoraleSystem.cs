using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AncientWarfare.Tests.EditMode")]

namespace AncientWarfare.Sim
{
    // M05 morale / routing / rallying / general aura. Per-soldier morale (0..1) lives in
    // SoldierStore.morale; formation + per-soldier M05 state lives in parallel arrays exactly
    // like CombatSystem.cooldowns / targets / casualties. Death stays a tombstone: M05 never
    // removes, swaps or reorders a soldier index.
    public sealed class MoraleSystem
    {
        const float RoutBelow = 0.30f;
        const float RallyAbove = 0.55f;
        const float GeneralRadius = 12f;
        const float GeneralRegen = 0.10f;
        const float PressureRadius = 3f;
        const float PressureRadiusSq = 9f;
        const float PressurePerEnemy = 0.006f;
        const int MaxPressureNeighbors = 24;
        const float FlankDrain = 0.02f;
        const float RearDrain = 0.04f;
        const float CasualtyShock = 0.18f;
        const float ProjectileShock = 0.06f;
        const float BaseRecovery = 0.035f;
        const float SafeRecovery = 0.12f;
        const float PressureFloor = 0.45f;
        const float RallyRecovery = 0.05f;
        const float GeneralDeathShock = 0.15f;
        const float ChargeShockFront = 0.05f;
        const float ChargeShockSide = 0.09f;
        const float ChargeShockRear = 0.14f;
        const float DefaultRallyDist = 80f;
        const float RallyArrive = 3f;

        public SoldierStore soldiers;
        public FormationSystem formationSystem;
        public SpatialHashGrid spatial;
        public UnitDefinition[] defs;
        public CombatSystem combat;
        public TerrainEffects servicesEffects = null; // M11: high-ground morale (nullable)
        public WeatherSystem servicesWeather = null;     // M11: weather morale drain (nullable)
        public BattleTerrain terrain = null;             // retreat snapping (nullable)
        public NavQuery navQuery = null;                 // retreat pathing (nullable)

        // Per-formation parallel state (M04 CombatSystem.casualties pattern).
        public float[] formationMorale;
        public bool[] routed;
        public bool[] hasRally;
        public Vector3[] rallyPoints;
        public int[] prevCasualties;
        // Army-level morale pool per team (0..1). Slow strategic meter: losses, routs and a
        // dead general drain it; a stable line lets it recover. Near collapse it raises the
        // rout threshold, and at ArmyBreakBelow every remaining formation breaks at once.
        public float[] armyMorale;
        public const float ArmyBreakBelow = 0.12f;
        bool[] _armyBroke;
        int[] _teamStartCount;
        // Per-soldier parallel state.
        public Vector3[] fleeTargets;
        public int[] generalIds;
        public bool[] generalWasAlive;
        public bool EmitEvents = true;
        public List<Dictionary<string, object>> events = new List<Dictionary<string, object>>();

        // Visual-only feed: the presentation layer drains these to draw expanding shock rings.
        // Kept independent of EmitEvents so gameplay diagnostics stay allocation-free in builds,
        // and capped so a long barrage can never grow the list without bound.
        public struct ShockPulse
        {
            public Vector3 Pos;
            public float Radius;
            public float Strength;
        }
        public readonly List<ShockPulse> ShockPulses = new List<ShockPulse>(16);

        List<int> _neighborBuf = new List<int>();
        SpatialHashGrid _pressureGrid = new SpatialHashGrid(1f); // fine 1 m grid for pressure queries
        int[] _teams;
        // Retreat base point per formation, refreshed about once a second from the live centroid.
        Vector3[] _retreatPoints;
        int[] _retreatAge;
        const float CoarseCell = 8f;
        float _coarseInv = 1f / CoarseCell;
        List<Dictionary<Vector2i, bool>> _coarseEnemy = new List<Dictionary<Vector2i, bool>>();
        bool _coarseAllTeams;

        public void Setup(SoldierStore store, FormationSystem fs, SpatialHashGrid grid,
            UnitDefinition[] unitDefs, CombatSystem combatSys)
        {
            soldiers = store;
            formationSystem = fs;
            spatial = grid;
            _pressureGrid.CellSize = 1f;
            defs = unitDefs;
            combat = combatSys;
            generalIds = new int[0];
            generalWasAlive = new bool[0];

            // SoldierStore.morale was authored 0..100 (unit_def.morale = 60) and is unused by M01-M04.
            // M05 owns it as a 0..1 float; normalise once here.
            for (int i = 0; i < soldiers.Count; i++)
            {
                float baseM = soldiers.Morale[i];
                soldiers.Morale[i] = baseM > 1f ? Mathf.Clamp01(baseM / 100f) : Mathf.Clamp01(baseM);
            }

            // Perf gate: only use the coarse enemy-presence fast path when every formation has
            // an explicit team.
            _coarseAllTeams = true;
            int maxTeam = -1;
            foreach (var f in fs.Formations)
            {
                if (f.Team < 0) { _coarseAllTeams = false; break; }
                maxTeam = Mathf.Max(maxTeam, f.Team);
            }
            if (_coarseAllTeams)
            {
                _coarseEnemy = new List<Dictionary<Vector2i, bool>>(maxTeam + 1);
                for (int t = 0; t < maxTeam + 1; t++) _coarseEnemy.Add(new Dictionary<Vector2i, bool>());
            }

            int nf = fs.Formations.Count;
            formationMorale = new float[nf];
            routed = new bool[nf];
            hasRally = new bool[nf];
            rallyPoints = new Vector3[nf];
            prevCasualties = new int[nf];
            _retreatPoints = new Vector3[nf];
            _retreatAge = new int[nf];
            // Stagger refreshes so a battle-wide rout does not run every retreat path on one tick.
            for (int f = 0; f < nf; f++) _retreatAge[f] = (f * 7) % 40;
            for (int f = 0; f < nf; f++)
            {
                formationMorale[f] = 1f;
                routed[f] = false;
                hasRally[f] = false;
                rallyPoints[f] = fs.Formations[f].Anchor;
                prevCasualties[f] = 0;
            }
            fleeTargets = new Vector3[soldiers.Count > 0 ? soldiers.Count : 1];
            for (int i = 0; i < soldiers.Count; i++) fleeTargets[i] = soldiers.Positions[i];

            // A "general" is the lead soldier (slot 0) of a formation whose UnitDefinition.is_general
            // is true. No separate general object.
            var gs = new List<int>();
            var ga = new List<bool>();
            for (int i = 0; i < soldiers.Count; i++)
            {
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= defs.Length || defs[fid] == null) continue;
                if (defs[fid].IsGeneral && soldiers.SlotIndices[i] == 0)
                {
                    gs.Add(i); ga.Add(true);
                }
            }
            generalIds = gs.ToArray();
            generalWasAlive = ga.ToArray();

            int lastTeam = -1;
            foreach (var form in fs.Formations) lastTeam = Mathf.Max(lastTeam, form.Team);
            armyMorale = new float[Mathf.Max(1, lastTeam + 1)];
            _armyBroke = new bool[armyMorale.Length];
            _generalAbilityUsed = new bool[armyMorale.Length];
            _teamStartCount = new int[armyMorale.Length];
            for (int t = 0; t < armyMorale.Length; t++) armyMorale[t] = 1f;
            for (int i = 0; i < soldiers.Count; i++)
            {
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= fs.Formations.Count) continue;
                int tm = fs.Formations[fid].Team;
                if (tm >= 0 && tm < _teamStartCount.Length) _teamStartCount[tm]++;
            }
        }

        private bool[] _aura = System.Array.Empty<bool>();

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            _syncCasualties();
            _updateGenerals();
            _pressureGrid.Rebuild(soldiers.Positions, soldiers.Count);
            int nf = formationSystem.Formations.Count;
            if (_teams == null || _teams.Length != nf) _teams = new int[nf];
            for (int f = 0; f < nf; f++) _teams[f] = formationSystem.Formations[f].Team;
            if (_coarseAllTeams) _rebuildCoarse();

            if (_aura.Length != nf) _aura = new bool[nf];
            System.Array.Clear(_aura, 0, nf);
            bool[] aura = _aura;
            for (int f = 0; f < nf; f++) aura[f] = AuraActive(f);
            _tickSoldiers(dt, aura);
            _tickFormations(aura);
            _tickArmyMorale(dt);
        }

        // Army morale is deliberately slow: it summarises the whole army's will to fight and
        // feeds back only near collapse, so ordinary formation-level behaviour is unchanged.
        void _tickArmyMorale(float dt)
        {
            if (armyMorale == null || armyMorale.Length == 0) return;
            if (_teamAlive == null || _teamAlive.Length != armyMorale.Length) _teamAlive = new int[armyMorale.Length];
            System.Array.Clear(_teamAlive, 0, _teamAlive.Length);
            for (int i = 0; i < soldiers.Count; i++)
            {
                if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= formationSystem.Formations.Count) continue;
                int tm = formationSystem.Formations[fid].Team;
                if (tm >= 0 && tm < _teamAlive.Length) _teamAlive[tm]++;
            }
            for (int t = 0; t < armyMorale.Length; t++)
            {
                if (_armyBroke[t]) continue;
                float avg = 0f;
                int forms = 0;
                for (int f = 0; f < formationSystem.Formations.Count; f++)
                {
                    var form = formationSystem.Formations[f];
                    if (form.Team != t) continue;
                    int alive = 0;
                    for (int s = 0; s < form.MemberCount; s++)
                        if (soldiers.States[form.MemberStart + s] != (int)SoldierState.Dead) alive++;
                    if (alive == 0) continue;
                    avg += formationMorale[f];
                    forms++;
                }
                if (forms > 0) avg /= forms;
                // A steady, unbroken line restores confidence; a failing one bleeds it.
                float drift = avg > 0.55f && !AnyRoutingForTeam(t) ? 0.012f : -0.010f;
                armyMorale[t] = Mathf.Clamp01(armyMorale[t] + drift * dt);
                if (armyMorale[t] <= ArmyBreakBelow) _armyBreak(t);
            }
        }

        int[] _teamAlive;

        bool AnyRoutingForTeam(int team)
        {
            for (int f = 0; f < formationSystem.Formations.Count; f++)
                if (formationSystem.Formations[f].Team == team && routed[f]) return true;
            return false;
        }

        void _armyBreak(int team)
        {
            if (team < 0 || team >= _armyBroke.Length) return;
            _armyBroke[team] = true;
            armyMorale[team] = 0f;
            for (int f = 0; f < formationSystem.Formations.Count; f++)
            {
                if (formationSystem.Formations[f].Team != team || routed[f]) continue;
                _rout(f);
            }
            if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "army_break", ["team"] = team });
        }

        /// <summary>Army morale for one team, 0..1 (1 = confident).</summary>
        public float ArmyMorale(int team)
            => team >= 0 && armyMorale != null && team < armyMorale.Length ? armyMorale[team] : 1f;

        public bool ArmyBroken(int team)
            => team >= 0 && _armyBroke != null && team < _armyBroke.Length && _armyBroke[team];

        // ---- general's rally: one morale-boost ability per army, per battle ----------------
        // Medium range (twice the standing aura) and a small boost, so it steadies a sector
        // rather than deciding the battle. Deterministic: no RNG, fixed scan order.
        public const float GeneralAbilityRadius = 24f;
        public const float GeneralAbilityBoost = 0.12f;
        public const float GeneralAbilityArmyBoost = 0.04f;
        bool[] _generalAbilityUsed;

        public bool GeneralAbilityUsed(int team)
            => _generalAbilityUsed != null && team >= 0 && team < _generalAbilityUsed.Length && _generalAbilityUsed[team];

        // Formation carrying the army's general (his lead soldier), or -1 if he is dead.
        public int GeneralFormation(int team)
        {
            if (soldiers == null || formationSystem == null || generalIds == null) return -1;
            for (int g = 0; g < generalIds.Length; g++)
            {
                int id = generalIds[g];
                if (id < 0 || id >= soldiers.Count || soldiers.States[id] == (int)SoldierState.Dead) continue;
                int fid = soldiers.FormationIds[id];
                if (fid >= 0 && fid < formationSystem.Formations.Count
                    && formationSystem.Formations[fid].Team == team) return fid;
            }
            return -1;
        }

        // Rally the general's nearby formations. False when already used, the general is dead
        // or the team has none. Events stay behind EmitEvents like every other morale event.
        public bool TryUseGeneralAbility(int team)
        {
            if (_generalAbilityUsed == null || team < 0 || team >= _generalAbilityUsed.Length) return false;
            if (_generalAbilityUsed[team]) return false;
            int gid = GeneralFormation(team);
            if (gid < 0) return false;
            _generalAbilityUsed[team] = true;
            Vector3 center = formationSystem.Formations[gid].Anchor;
            float r2 = GeneralAbilityRadius * GeneralAbilityRadius;
            int affected = 0;
            for (int fid = 0; fid < formationSystem.Formations.Count; fid++)
            {
                var form = formationSystem.Formations[fid];
                if (form.Team != team || routed[fid]) continue;
                float dx = form.Anchor.x - center.x;
                float dz = form.Anchor.z - center.z;
                if (dx * dx + dz * dz > r2) continue;
                formationMorale[fid] = Mathf.Min(1f, formationMorale[fid] + GeneralAbilityBoost);
                affected++;
            }
            armyMorale[team] = Mathf.Min(1f, armyMorale[team] + GeneralAbilityArmyBoost);
            if (EmitEvents && affected > 0)
                events.Add(new Dictionary<string, object>
                {
                    ["type"] = "general_rally", ["team"] = team, ["formations"] = affected
                });
            return true;
        }

        void _syncCasualties()
        {
            for (int f = 0; f < prevCasualties.Length; f++)
            {
                if (f >= combat.casualties.Length) continue;
                int delta = combat.casualties[f] - prevCasualties[f];
                prevCasualties[f] = combat.casualties[f];
                if (delta <= 0) continue;
                var form = formationSystem.Formations[f];
                float totalSize = Mathf.Max(1f, (float)form.MemberCount);
                int ownTotal = combat.casualties[f];
                int enemyTotal = 0;
                for (int e = 0; e < combat.casualties.Length; e++)
                    if (e != f && _friendly(f, e) == false) enemyTotal += combat.casualties[e];
                float lossShare = Mathf.Clamp(2f * (float)ownTotal / Mathf.Max(1f, (float)(ownTotal + enemyTotal)), 0.15f, 1f);
                float shock;
                if (delta >= 2)
                {
                    // Sudden mass casualty event: high panic shock.
                    shock = (float)delta * 0.16f * lossShare;
                }
                else
                {
                    // Gradual attritional losses.
                    float casualtyRatio = (float)ownTotal / totalSize;
                    float perCasualtyShock = Mathf.Lerp(0.025f, 0.075f, casualtyRatio);
                    shock = (float)delta * perCasualtyShock * lossShare;
                }
                shock *= Veterancy.MoraleShockMult(formationSystem.Formations[f].Rank);
                for (int s = 0; s < form.MemberCount; s++)
                {
                    int i = form.MemberStart + s;
                    if (i < 0 || i >= soldiers.Count || soldiers.States[i] == (int)SoldierState.Dead)
                        continue;
                    soldiers.Morale[i] = Mathf.Max(0f, soldiers.Morale[i] - shock);
                }
            }
        }

        void _updateGenerals()
        {
            for (int g = 0; g < generalIds.Length; g++)
            {
                int id = generalIds[g];
                if (id < 0 || id >= soldiers.Count) continue;
                bool alive = soldiers.States[id] != (int)SoldierState.Dead;
                if (generalWasAlive[g] && !alive)
                {
                    int gfid = soldiers.FormationIds[id];
                    for (int i = 0; i < soldiers.Count; i++)
                    {
                        if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                        if (_friendly(soldiers.FormationIds[i], gfid))
                            soldiers.Morale[i] = Mathf.Max(0f, soldiers.Morale[i] - GeneralDeathShock);
                    }
                    // The army feels a general's death too: a heavy hit to its morale pool.
                    if (armyMorale != null && gfid >= 0 && gfid < formationSystem.Formations.Count)
                    {
                        int team = formationSystem.Formations[gfid].Team;
                        if (team >= 0 && team < armyMorale.Length && !_armyBroke[team])
                            armyMorale[team] = Mathf.Max(0f, armyMorale[team] - 0.22f);
                    }
                    if (ShockPulses.Count >= 16) ShockPulses.RemoveAt(0);
                    ShockPulses.Add(new ShockPulse { Pos = soldiers.Positions[id], Radius = GeneralRadius, Strength = GeneralDeathShock });
                    if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "general_death", ["id"] = id });
                }
                generalWasAlive[g] = alive;
            }
        }

        bool _friendly(int aFid, int bFid) => formationSystem.IsFriendly(aFid, bFid);

        void _rebuildCoarse()
        {
            bool allTeams = true;
            int maxTeam = -1;
            foreach (var f in formationSystem.Formations)
            {
                if (f.Team < 0) { allTeams = false; break; }
                maxTeam = Mathf.Max(maxTeam, f.Team);
            }
            _coarseAllTeams = allTeams;
            if (!allTeams) return;
            if (_coarseEnemy.Count != maxTeam + 1)
            {
                _coarseEnemy = new List<Dictionary<Vector2i, bool>>(maxTeam + 1);
                for (int t = 0; t < maxTeam + 1; t++) _coarseEnemy.Add(new Dictionary<Vector2i, bool>());
            }
            for (int t = 0; t < _coarseEnemy.Count; t++) _coarseEnemy[t].Clear();
            for (int i = 0; i < soldiers.Count; i++)
            {
                if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= _teams.Length) continue;
                int tm = _teams[fid];
                if (tm < 0 || tm >= _coarseEnemy.Count) continue;
                Vector3 p = soldiers.Positions[i];
                Vector2i k = new Vector2i(Mathf.FloorToInt(p.x * _coarseInv), Mathf.FloorToInt(p.z * _coarseInv));
                _coarseEnemy[tm][k] = true;
            }
        }

        bool _coarseHasEnemy(Vector2i cell, int fidTeam)
        {
            for (int ot = 0; ot < _coarseEnemy.Count; ot++)
            {
                if (ot == fidTeam) continue;
                var cells = _coarseEnemy[ot];
                if (cells.Count == 0) continue;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (cells.ContainsKey(cell + new Vector2i(dx, dz))) return true;
                    }
                }
            }
            return false;
        }

        public bool AuraActive(int fid)
        {
            if (fid < 0 || fid >= formationSystem.Formations.Count) return false;
            var form = formationSystem.Formations[fid];
            // Inline equivalent of FormationSystem.LiveCentroidAndCounts (private).
            float sx = 0f, sz = 0f; int alive = 0;
            for (int s = 0; s < form.MemberCount; s++)
            {
                int idx = form.MemberStart + s;
                if (idx < 0 || idx >= soldiers.Count) continue;
                if (soldiers.States[idx] == (int)SoldierState.Dead) continue;
                sx += soldiers.Positions[idx].x;
                sz += soldiers.Positions[idx].z;
                alive++;
            }
            if (alive == 0) return false;
            Vector3 p = new Vector3(sx / alive, 0f, sz / alive);
            for (int g = 0; g < generalIds.Length; g++)
            {
                int id = generalIds[g];
                if (id < 0 || id >= soldiers.Count || soldiers.States[id] == (int)SoldierState.Dead) continue;
                int gfid = soldiers.FormationIds[id];
                if (!_friendly(fid, gfid) || gfid < 0 || gfid >= formationSystem.Formations.Count) continue;
                Vector3 gp = soldiers.Positions[id];
                float dxx = p.x - gp.x;
                float dzz = p.z - gp.z;
                if (dxx * dxx + dzz * dzz <= GeneralRadius * GeneralRadius) return true;
            }
            return false;
        }

        void _tickSoldiers(float dt, bool[] aura)
        {
            for (int i = 0; i < soldiers.Count; i++)
            {
                if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                int fid = soldiers.FormationIds[i];
                float pressure = 0f;
                float flank = 0f;
                Vector3 pi = soldiers.Positions[i];
                int fidTeam = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
                bool hasNearEnemy = true;
                if (_coarseAllTeams && fidTeam >= 0 && fidTeam < _coarseEnemy.Count)
                {
                    Vector2i cell = new Vector2i(Mathf.FloorToInt(pi.x * _coarseInv), Mathf.FloorToInt(pi.z * _coarseInv));
                    hasNearEnemy = _coarseHasEnemy(cell, fidTeam);
                }
                if (hasNearEnemy)
                {
                    var neighbors = _pressureGrid.QueryNeighbors(pi, PressureRadius, _neighborBuf);
                    float faceS = Mathf.Sin(soldiers.Facings[i]);
                    float faceC = Mathf.Cos(soldiers.Facings[i]);
                    int processed = 0;
                    foreach (int j in neighbors)
                    {
                        if (processed >= MaxPressureNeighbors) break;
                        if (j == i || j < 0 || j >= soldiers.Count) continue;
                        if (soldiers.States[j] == (int)SoldierState.Dead) continue;
                        int jfid = soldiers.FormationIds[j];
                        if (jfid == fid) continue;
                        if (fidTeam >= 0 && jfid >= 0 && jfid < _teams.Length && _teams[jfid] >= 0)
                        {
                            if (_teams[jfid] == fidTeam) continue;
                        }
                        else if (_friendly(fid, jfid)) continue;
                        Vector3 pj = soldiers.Positions[j];
                        float dx = pi.x - pj.x;
                        float dy = pi.y - pj.y;
                        float dz = pi.z - pj.z;
                        if (dx * dx + dy * dy + dz * dz > PressureRadiusSq) continue;
                        processed++;
                        pressure += PressurePerEnemy;
                        if (flank < RearDrain)
                        {
                            float adx = pj.x - pi.x;
                            float adz = pj.z - pi.z;
                            float alenSq = adx * adx + adz * adz;
                            if (alenSq >= 0.0001f)
                            {
                                float invLen = 1f / Mathf.Sqrt(alenSq);
                                float dot = (faceS * adx + faceC * adz) * invLen;
                                if (dot < -0.5f) flank = RearDrain;
                                else if (dot <= 0.5f) flank = Mathf.Max(flank, FlankDrain);
                            }
                        }
                    }
                }
                // Close, disciplined drills absorb crowding and flank panic better than open order.
                if (fid >= 0 && fid < formationSystem.Formations.Count)
                {
                    float drill = FormationTactics.MoralePressureMult(formationSystem.Formations[fid].Layout);
                    pressure *= drill;
                    flank *= drill;
                }
                float regen = BaseRecovery;
                if (fid >= 0 && fid < hasRally.Length && hasRally[fid]) regen += RallyRecovery;
                if (fid >= 0 && fid < aura.Length && aura[fid]) regen += GeneralRegen;
                if (pressure <= 0f) regen += SafeRecovery;
                // M11: high-ground morale + weather drain (null-safe).
                if (servicesEffects != null) regen += servicesEffects.HighGroundMorale(new Vector2(pi.x, pi.z));
                if (servicesWeather != null) regen += servicesWeather.MoraleDrain();
                float m = soldiers.Morale[i];
                float nextM = m + (regen - pressure - flank) * dt;
                if (pressure > 0f || flank > 0f)
                    nextM = Mathf.Max(nextM, Mathf.Min(m, PressureFloor));
                soldiers.Morale[i] = Mathf.Clamp(nextM, 0f, 1f);
            }
        }

        void _tickFormations(bool[] aura)
        {
            for (int f = 0; f < formationSystem.Formations.Count; f++)
            {
                var form = formationSystem.Formations[f];
                float total = 0f;
                Vector3 centroid = Vector3.zero;
                int alive = 0;
                for (int s = 0; s < form.MemberCount; s++)
                {
                    int i = form.MemberStart + s;
                    if (i < 0 || i >= soldiers.Count || soldiers.States[i] == (int)SoldierState.Dead) continue;
                    total += soldiers.Morale[i];
                    centroid += soldiers.Positions[i];
                    alive++;
                }
                float avg = total / Mathf.Max(1f, (float)alive);
                formationMorale[f] = avg;
                if (alive > 0) centroid /= (float)alive;
                bool fAura = f < aura.Length && aura[f];
                if (!routed[f])
                {
                    // A nearby friendly general suppresses the break. A collapsing army
                    // (low army morale) raises the threshold: men break sooner.
                    float routBelow = RoutBelow;
                    int team = form.Team;
                    if (armyMorale != null && team >= 0 && team < armyMorale.Length)
                        routBelow += Mathf.Max(0f, 0.4f - armyMorale[team]) * 0.3f;
                    if (avg < routBelow && !fAura) _rout(f);
                }
                else if (hasRally[f] && avg > RallyAbove
                    && Vector2.Distance(new Vector2(centroid.x, centroid.z),
                                        new Vector2(rallyPoints[f].x, rallyPoints[f].z)) <= RallyArrive)
                {
                    _rally(f, rallyPoints[f]);
                }
                else if (avg >= 0.72f && !HasEnemyNearby(f, centroid, 14f)
                    && (!hasRally[f] || avg >= 0.78f))
                {
                    _rally(f, centroid);
                }
                if (!routed[f]) continue;
                Vector3 baseP = hasRally[f] ? rallyPoints[f] : RetreatPoint(f, form, centroid);
                for (int s = 0; s < form.MemberCount; s++)
                {
                    int j = form.MemberStart + s;
                    if (j >= 0 && j < fleeTargets.Length)
                        fleeTargets[j] = baseP + (form.WorldSlot(s) - form.Anchor);
                }
            }
        }

        // Where a broken formation runs to. The plain "behind the anchor" point can be open water
        // or the far bank, so snap it to passable ground and, when navigation exists, aim at the
        // first leg of the real path from where the soldiers actually are: a retreat then funnels
        // over a bridge or ford instead of pressing the whole formation into the bank.
        Vector3 RetreatPoint(int f, FormationData form, Vector3 from)
        {
            Vector3 back = form.Anchor - form.Forward() * DefaultRallyDist;
            if (_retreatPoints == null || f < 0 || f >= _retreatPoints.Length) return back;
            bool refresh = _retreatAge[f]++ % 40 == 0 || _retreatPoints[f] == Vector3.zero;
            if (!refresh) return _retreatPoints[f];

            Vector3 point = back;
            if (terrain != null)
            {
                var xz = terrain.ClampToBounds(new Vector2(back.x, back.z), 2f);
                xz = terrain.NearestPassable(xz, 14f, BattleTerrain.AgentClearance);
                point = new Vector3(xz.x, 0f, xz.y);
            }
            // Retreats deliberately skip pathfinding: a battle-wide rout can ask for a dozen
            // flee points on the same tick, and even a straight-line clearance probe over 150 m
            // was costing tens of milliseconds. NearestPassable already keeps the target on
            // walkable ground; steering handles local obstacles on the way there.
            _retreatPoints[f] = point;
            return point;
        }

        void _rout(int f)
        {
            routed[f] = true;
            var form = formationSystem.Formations[f];
            if (armyMorale != null && form.Team >= 0 && form.Team < armyMorale.Length && !_armyBroke[form.Team])
                armyMorale[form.Team] = Mathf.Max(0f, armyMorale[form.Team] - 0.10f);
            form.AttackTargetId = -1;
            form.HasOrder = false;
            form.Path = new Vector3[0];
            form.PathIndex = 0;
            if (_retreatPoints != null && f >= 0 && f < _retreatPoints.Length) _retreatPoints[f] = Vector3.zero;
            if (combat != null) combat.ClearEngagement(f);
            for (int s = 0; s < form.MemberCount; s++)
            {
                int i = form.MemberStart + s;
                if (i < 0 || i >= soldiers.Count || soldiers.States[i] == (int)SoldierState.Dead) continue;
                soldiers.States[i] = (int)SoldierState.Routing;
                if (i < combat.targets.Length) combat.targets[i] = -1;
            }
            if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "rout", ["formation"] = f });
        }

        void _rally(int f, Vector3 anchorPos)
        {
            routed[f] = false;
            hasRally[f] = false;
            var form = formationSystem.Formations[f];
            if (armyMorale != null && form.Team >= 0 && form.Team < armyMorale.Length && !_armyBroke[form.Team])
                armyMorale[form.Team] = Mathf.Min(1f, armyMorale[form.Team] + 0.03f);
            if (terrain != null)
            {
                var xz = terrain.ClampToBounds(new Vector2(anchorPos.x, anchorPos.z), 2f);
                xz = terrain.NearestPassable(xz, 14f, BattleTerrain.AgentClearance);
                anchorPos = new Vector3(xz.x, terrain.SampleHeight(xz), xz.y);
            }
            form.Anchor = anchorPos;
            form.Velocity = Vector3.zero;
            form.AttackTargetId = -1;
            form.HasOrder = false;
            form.Path = new Vector3[0];
            form.PathIndex = 0;
            for (int s = 0; s < form.MemberCount; s++)
            {
                int i = form.MemberStart + s;
                if (i >= 0 && i < soldiers.Count && soldiers.States[i] == (int)SoldierState.Routing)
                    soldiers.States[i] = (int)SoldierState.Forming;
            }
            if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "rally", ["formation"] = f });
        }

        private bool HasEnemyNearby(int fid, Vector3 center, float radius)
        {
            float rSq = radius * radius;
            for (int i = 0; i < soldiers.Count; i++)
            {
                if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                int otherFid = soldiers.FormationIds[i];
                if (_friendly(fid, otherFid)) continue;
                Vector3 p = soldiers.Positions[i];
                float dx = p.x - center.x;
                float dz = p.z - center.z;
                if (dx * dx + dz * dz <= rSq) return true;
            }
            return false;
        }

        /// <summary>Orders: queued by BattleSimulation.enqueue_rally, applied at the tick boundary.</summary>
        public void SetRally(int fid, Vector3 point)
        {
            if (fid < 0 || fid >= rallyPoints.Length) return;
            if (terrain != null)
            {
                var xz = terrain.ClampToBounds(new Vector2(point.x, point.z), 2f);
                xz = terrain.NearestPassable(xz, 14f, BattleTerrain.AgentClearance);
                point = new Vector3(xz.x, 0f, xz.y);
            }
            rallyPoints[fid] = point;
            hasRally[fid] = true;
            if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "rally_order", ["formation"] = fid, ["pos"] = point });
        }

        /// <summary>M06 seam: incoming missile fire lowers morale.</summary>
        public void OnProjectileImpact(int targetId)
        {
            if (targetId < 0 || targetId >= soldiers.Count) return;
            if (soldiers.States[targetId] == (int)SoldierState.Dead) return;
            soldiers.Morale[targetId] = Mathf.Max(0f, soldiers.Morale[targetId] - ProjectileShock);
        }

        // v1.9: area shock from falling heavy shot and scythed chariot impacts. Deterministic:
        // the spatial grid iterates candidates in a fixed order, the radius test is exact and no
        // RNG is consumed. Only enemies inside the radius feel it, with linear falloff, so a
        // breaching battery can unsettle a massed line without a blanket morale wipe.
        public void ApplyAreaShock(Vector3 center, int attackerTeam, float radius, float amount, int skipSoldier = -1)
        {
            if (radius <= 0f || amount <= 0f || spatial == null || soldiers == null) return;
            float r2 = radius * radius;
            _neighborBuf.Clear();
            spatial.QueryNeighbors(center, radius, _neighborBuf);
            for (int n = 0; n < _neighborBuf.Count; n++)
            {
                int i = _neighborBuf[n];
                if (i == skipSoldier || i < 0 || i >= soldiers.Count) continue;
                if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= formationSystem.Formations.Count) continue;
                int team = formationSystem.Formations[fid].Team;
                if (attackerTeam < 0 || team < 0 || team == attackerTeam) continue;
                Vector3 p = soldiers.Positions[i];
                float dx = p.x - center.x, dz = p.z - center.z;
                float d2 = dx * dx + dz * dz;
                if (d2 > r2) continue;
                float falloff = 1f - Mathf.Sqrt(d2) / radius;
                soldiers.Morale[i] = Mathf.Max(0f, soldiers.Morale[i] - amount * falloff);
            }
            if (ShockPulses.Count >= 16) ShockPulses.RemoveAt(0);
            ShockPulses.Add(new ShockPulse { Pos = center, Radius = radius, Strength = amount });
            if (EmitEvents) events.Add(new Dictionary<string, object>
            {
                ["type"] = "area_shock", ["pos"] = center, ["radius"] = radius, ["amount"] = amount
            });
        }

        /// <summary>M07 charge morale shock: ONE hit per landed cavalry charge.</summary>
        public void ApplyChargeShock(int fid, int arc)
        {
            if (fid < 0 || fid >= formationSystem.Formations.Count) return;
            float amount = ChargeShockFront;
            if (arc == 1) amount = ChargeShockSide;
            else if (arc == 2) amount = ChargeShockRear;
            var form = formationSystem.Formations[fid];
            amount *= FormationTactics.ChargeShockMult(form.Layout);
            for (int s = 0; s < form.MemberCount; s++)
            {
                int i = form.MemberStart + s;
                if (i < 0 || i >= soldiers.Count || soldiers.States[i] == (int)SoldierState.Dead) continue;
                soldiers.Morale[i] = Mathf.Max(0f, soldiers.Morale[i] - amount);
            }
            if (EmitEvents) events.Add(new Dictionary<string, object>
            {
                ["type"] = "charge_shock", ["formation"] = fid, ["arc"] = arc, ["amount"] = amount
            });
        }

        public bool IsRouting(int fid) => fid >= 0 && fid < routed.Length && routed[fid];

        public bool AnyRouting(int[] ids)
        {
            foreach (int id in ids)
                if (id >= 0 && id < routed.Length && routed[id]) return true;
            return false;
        }

        public List<Dictionary<string, object>> DrainEvents()
        {
            var outList = events;
            events = new List<Dictionary<string, object>>();
            return outList;
        }
    }

    // 2D integer cell key for the coarse enemy-presence gate.
    internal struct Vector2i
    {
        public int X, Z;
        public Vector2i(int x, int z) { X = x; Z = z; }
        public static Vector2i operator +(Vector2i a, Vector2i b) => new Vector2i(a.X + b.X, a.Z + b.Z);
        public override bool Equals(object obj) => obj is Vector2i o && X == o.X && Z == o.Z;
        public override int GetHashCode() => X * 1000003 ^ Z;
        public static bool operator ==(Vector2i a, Vector2i b) => a.X == b.X && a.Z == b.Z;
        public static bool operator !=(Vector2i a, Vector2i b) => !(a == b);
    }
}
