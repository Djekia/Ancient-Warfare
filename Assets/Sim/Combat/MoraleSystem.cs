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

        // Per-formation parallel state (M04 CombatSystem.casualties pattern).
        public float[] formationMorale;
        public bool[] routed;
        public bool[] hasRally;
        public Vector3[] rallyPoints;
        public int[] prevCasualties;
        // Per-soldier parallel state.
        public Vector3[] fleeTargets;
        public int[] generalIds;
        public bool[] generalWasAlive;
        public List<Dictionary<string, object>> events = new List<Dictionary<string, object>>();

        List<int> _neighborBuf = new List<int>();
        SpatialHashGrid _pressureGrid = new SpatialHashGrid(1f); // fine 1 m grid for pressure queries
        int[] _teams;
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
        }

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

            bool[] aura = new bool[nf];
            for (int f = 0; f < nf; f++) aura[f] = AuraActive(f);
            _tickSoldiers(dt, aura);
            _tickFormations(aura);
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
                    events.Add(new Dictionary<string, object> { ["type"] = "general_death", ["id"] = id });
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
                    // A nearby friendly general suppresses the break.
                    if (avg < RoutBelow && !fAura) _rout(f);
                }
                else if (hasRally[f] && avg > RallyAbove
                    && Vector2.Distance(new Vector2(centroid.x, centroid.z),
                                        new Vector2(rallyPoints[f].x, rallyPoints[f].z)) <= RallyArrive)
                {
                    _rally(f);
                }
                if (!routed[f]) continue;
                Vector3 baseP = hasRally[f] ? rallyPoints[f]
                    : form.Anchor - form.Forward() * DefaultRallyDist;
                for (int s = 0; s < form.MemberCount; s++)
                {
                    int j = form.MemberStart + s;
                    if (j >= 0 && j < fleeTargets.Length)
                        fleeTargets[j] = baseP + (form.WorldSlot(s) - form.Anchor);
                }
            }
        }

        void _rout(int f)
        {
            routed[f] = true;
            var form = formationSystem.Formations[f];
            form.AttackTargetId = -1;
            form.HasOrder = false;
            form.Path = new Vector3[0];
            form.PathIndex = 0;
            if (combat != null) combat.ClearEngagement(f);
            for (int s = 0; s < form.MemberCount; s++)
            {
                int i = form.MemberStart + s;
                if (i < 0 || i >= soldiers.Count || soldiers.States[i] == (int)SoldierState.Dead) continue;
                soldiers.States[i] = (int)SoldierState.Routing;
                if (i < combat.targets.Length) combat.targets[i] = -1;
            }
            events.Add(new Dictionary<string, object> { ["type"] = "rout", ["formation"] = f });
        }

        void _rally(int f)
        {
            routed[f] = false;
            hasRally[f] = false;
            var form = formationSystem.Formations[f];
            form.Anchor = rallyPoints[f];
            form.HasOrder = false;
            form.Path = new Vector3[0];
            form.PathIndex = 0;
            for (int s = 0; s < form.MemberCount; s++)
            {
                int i = form.MemberStart + s;
                if (i >= 0 && i < soldiers.Count && soldiers.States[i] == (int)SoldierState.Routing)
                    soldiers.States[i] = (int)SoldierState.Forming;
            }
            events.Add(new Dictionary<string, object> { ["type"] = "rally", ["formation"] = f });
        }

        /// <summary>Orders: queued by BattleSimulation.enqueue_rally, applied at the tick boundary.</summary>
        public void SetRally(int fid, Vector3 point)
        {
            if (fid < 0 || fid >= rallyPoints.Length) return;
            rallyPoints[fid] = point;
            hasRally[fid] = true;
            events.Add(new Dictionary<string, object> { ["type"] = "rally_order", ["formation"] = fid, ["pos"] = point });
        }

        /// <summary>M06 seam: incoming missile fire lowers morale.</summary>
        public void OnProjectileImpact(int targetId)
        {
            if (targetId < 0 || targetId >= soldiers.Count) return;
            if (soldiers.States[targetId] == (int)SoldierState.Dead) return;
            soldiers.Morale[targetId] = Mathf.Max(0f, soldiers.Morale[targetId] - ProjectileShock);
        }

        /// <summary>M07 charge morale shock: ONE hit per landed cavalry charge.</summary>
        public void ApplyChargeShock(int fid, int arc)
        {
            if (fid < 0 || fid >= formationSystem.Formations.Count) return;
            float amount = ChargeShockFront;
            if (arc == 1) amount = ChargeShockSide;
            else if (arc == 2) amount = ChargeShockRear;
            var form = formationSystem.Formations[fid];
            for (int s = 0; s < form.MemberCount; s++)
            {
                int i = form.MemberStart + s;
                if (i < 0 || i >= soldiers.Count || soldiers.States[i] == (int)SoldierState.Dead) continue;
                soldiers.Morale[i] = Mathf.Max(0f, soldiers.Morale[i] - amount);
            }
            events.Add(new Dictionary<string, object>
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
