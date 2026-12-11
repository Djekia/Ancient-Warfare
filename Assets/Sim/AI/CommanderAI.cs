using System;
using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // One deterministic commander per CPU team. Orders travel through the same queue as input.
    public class CommanderAI
    {
        public int Team;
        public float ThinkInterval = 0.75f;

        private BattleSimulation _sim;
        private BattleFlow _flow;
        private Vector2? _rear;
        private float _thinkAccumulator;
        private Vector3[] _centers = Array.Empty<Vector3>();
        private int[] _alive = Array.Empty<int>();
        private int[] _assigned = Array.Empty<int>();
        private bool[] _routing = Array.Empty<bool>();
        private bool[] _flankStarted = Array.Empty<bool>();
        private bool[] _flankFinished = Array.Empty<bool>();
        private float[] _flankSign = Array.Empty<float>();
        private SimRandom _rng = new SimRandom(1ul);
        private bool _layoutsApplied;
        private int _gateAssaultFormation = -1;
        private int _gateAssaultGate = -1;

        // ---- three-layer command -------------------------------------------------
        // Plan (slow): what the army is trying to do this phase.
        // Operational (per think): who holds the line, who is in reserve, who rotates out.
        // Tactical (per formation): the existing engage/flank/standoff orders.
        public enum BattlePlan { Hold, Advance, Flank, Assault }
        public BattlePlan Plan { get; private set; } = BattlePlan.Advance;
        private float _planTimer;
        private bool _planInitialized;
        private int _reserveFormation = -1;
        private int _rotationTarget = -1;
        private const float ReserveCommitEnemyRadius = 22f;
        private const float FatigueReliefBelow = 30f;

        public void Setup(BattleSimulation sim, int team, ulong seed)
        {
            _sim = sim;
            Team = team;
            _rng = new SimRandom(seed == 0 ? 1ul : seed);
            _layoutsApplied = false;
            _gateAssaultFormation = -1;
            _gateAssaultGate = -1;
            int count = sim.FormationSystem.Formations.Count;
            _centers = new Vector3[count];
            _alive = new int[count];
            _assigned = new int[count];
            _routing = new bool[count];
            _flankStarted = new bool[count];
            _flankFinished = new bool[count];
            _flankSign = new float[count];
            for (int i = 0; i < count; i++) _flankSign[i] = _rng.NextInt(2) == 0 ? 1f : -1f;
            _thinkAccumulator = ThinkInterval;
        }

        // Per-formation buffers are sized in Setup, but formations can be added/replaced
        // without recreating the commander. Grow them here so Think cannot index past them.
        private void EnsureCapacity(int count)
        {
            if (_alive.Length == count) return;
            int oldLen = _alive.Length;
            Array.Resize(ref _centers, count);
            Array.Resize(ref _alive, count);
            Array.Resize(ref _assigned, count);
            Array.Resize(ref _routing, count);
            Array.Resize(ref _flankStarted, count);
            Array.Resize(ref _flankFinished, count);
            Array.Resize(ref _flankSign, count);
            for (int i = oldLen; i < count; i++) _flankSign[i] = _rng.NextInt(2) == 0 ? 1f : -1f;
        }

        public void Configure(BattleFlow flow, Vector2 rear)
        {
            _flow = flow;
            _rear = rear;
            ThinkInterval = flow.Rules.Difficulty switch
            {
                BattleDifficulty.Easy => 1.5f,
                BattleDifficulty.Hard => 0.45f,
                _ => 0.75f
            };
            PlanCadenceSeconds = PlanCadenceFor(flow.Rules.Difficulty);
        }

        // Difficulty is reaction speed, not just weights: Easy re-plans slowly and
        // never dodges missile fire; Hard re-plans fast and routes around it.
        public float PlanCadenceSeconds { get; private set; } = 4f;

        public static float PlanCadenceFor(BattleDifficulty difficulty) => difficulty switch
        {
            BattleDifficulty.Easy => 8f,
            BattleDifficulty.Hard => 2.5f,
            _ => 4f
        };

        public void Tick(float dt)
        {
            if (_sim == null) return;
            _thinkAccumulator += dt;
            if (_thinkAccumulator + 0.0001f < ThinkInterval) return;
            _thinkAccumulator = 0f;
            Think();
        }

        // Attacking CPU formations storm intact gates until a breach opens; defenders never
        // assault their own gates.
        private void AssignGateAssault(List<FormationData> formations)
        {
            var structures = _sim.Services != null ? _sim.Services.Structures : null;
            bool siege = _flow != null && _flow.IsSiege && structures != null && structures.GateCount > 0;
            if (!siege || _flow.IsDefender(Team) || structures.AnyBreach)
            {
                _gateAssaultFormation = -1;
                _gateAssaultGate = -1;
                return;
            }
            // Assign infantry units to crew any available friendly battering rams first.
            if (_sim.Siege != null && _sim.Siege.Rams.Count > 0)
            {
                for (int r = 0; r < _sim.Siege.Rams.Count; r++)
                {
                    var ram = _sim.Siege.Rams[r];
                    if (!ram.Active || ram.Team != Team || ram.IsCrewed) continue;
                    bool alreadyPending = false;
                    for (int k = 0; k < formations.Count; k++)
                        if (formations[k].Team == Team && _alive[k] > 0 && formations[k].PendingRamId == ram.Id)
                        { alreadyPending = true; break; }
                    if (alreadyPending) continue;

                    int bestCrew = -1;
                    float bestRamDist = float.MaxValue;
                    Vector2 rp = new Vector2(ram.Position.x, ram.Position.z);
                    for (int i = 0; i < formations.Count; i++)
                    {
                        if (formations[i].Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                        if (formations[i].RamId >= 0 || formations[i].PendingRamId >= 0) continue;
                        if (!_sim.Siege.CanCrewRam(i)) continue;
                        float d = Vector2.SqrMagnitude(new Vector2(_centers[i].x, _centers[i].z) - rp);
                        if (d < bestRamDist) { bestRamDist = d; bestCrew = i; }
                    }
                    if (bestCrew >= 0)
                        _sim.EnqueueEquipRam(bestCrew, ram.Id);
                }
            }
            if (_gateAssaultFormation >= 0)
            {
                if (structures.IsBreached(_gateAssaultGate) || _alive[_gateAssaultFormation] <= 0)
                { _gateAssaultFormation = -1; _gateAssaultGate = -1; }
                else return;
            }
            int bestFormation = -1, bestGate = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < formations.Count; i++)
            {
                if (formations[i].Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.IsGeneral || def.WeaponType == WeaponType.Missile) continue;
                int gate = structures.GateIndexAt(new Vector2(_centers[i].x, _centers[i].z), float.MaxValue);
                if (gate < 0) continue;
                float d = Vector2.Distance(new Vector2(_centers[i].x, _centers[i].z), structures.GatePosition(gate));
                if (d < bestDistance) { bestDistance = d; bestFormation = i; bestGate = gate; }
            }
            if (bestFormation >= 0)
            {
                _gateAssaultFormation = bestFormation;
                _gateAssaultGate = bestGate;
                _sim.EnqueueAttackGate(bestFormation, bestGate);
            }
        }

        // Mount CPU ranged units onto city walls (City Siege defenders) or fort watchtowers (Hold Ground).
        private void AssignWallGarrisons(List<FormationData> formations)
        {
            var structures = _sim.Services != null ? _sim.Services.Structures : null;
            if (structures == null || _flow == null) return;
            bool isSiegeDef = _flow.IsDefender(Team);
            bool isHoldFort = _flow.Rules.Mode == BattleMode.HoldGround && _flow.HasObjective;
            if (!isSiegeDef && !isHoldFort) return;

            int mountedOrPending = 0;
            for (int i = 0; i < formations.Count; i++)
                if (formations[i].Team == Team && _alive[i] > 0
                    && (formations[i].GarrisonStructureId >= 0 || formations[i].PendingGarrisonId >= 0))
                    mountedOrPending++;
            int cap = isSiegeDef ? 4 : 2;
            if (mountedOrPending >= cap) return;

            for (int i = 0; i < formations.Count && mountedOrPending < cap; i++)
            {
                var f = formations[i];
                if (f.Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                if (f.GarrisonStructureId >= 0 || f.PendingGarrisonId >= 0) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.WeaponType != WeaponType.Missile) continue;

                // Pick nearest unoccupied tower (HoldGround) or wall/tower (CitySiege defender).
                int bestStruct = -1;
                float bestScore = float.MaxValue;
                Vector2 own2 = new Vector2(_centers[i].x, _centers[i].z);
                for (int s = 0; s < structures.Count; s++)
                {
                    if (!structures.IsMountable(s)) continue;
                    if (isHoldFort && !structures.IsTower(s)) continue;
                    if (structures.GarrisonOwner[s] >= 0) continue;
                    float score = Vector2.SqrMagnitude(structures.Positions[s] - own2);
                    if (score < bestScore) { bestScore = score; bestStruct = s; }
                }
                if (bestStruct >= 0)
                {
                    _sim.EnqueueMountWall(i, bestStruct);
                    mountedOrPending++;
                }
            }
        }

        private void Think()
        {
            var formations = _sim.FormationSystem.Formations;
            EnsureCapacity(formations.Count);
            Array.Clear(_assigned, 0, _assigned.Length);
            int objectiveGuard = -1;
            float objectiveDistance = float.PositiveInfinity;
            bool hasObjective = _flow != null && _flow.HasObjective;
            Vector3 objective = hasObjective ? ToWorld(_flow.Objective) : Vector3.zero;
            for (int i = 0; i < formations.Count; i++)
            {
                _alive[i] = _sim.AliveCount(i);
                if (_alive[i] == 0) continue;
                _centers[i] = _sim.FormationCenter(i);
                _routing[i] = _sim.Morale != null && _sim.Morale.IsRouting(i);
                var def = _sim.FormationDefs[i];
                if (!hasObjective || formations[i].Team != Team || _routing[i] || def == null) continue;
                float distance = (_centers[i] - objective).sqrMagnitude;
                // Prefer a line unit, but still contest with the available army.
                if (def.WeaponType == WeaponType.Missile || def.IsGeneral) distance += 450f;
                if (distance >= objectiveDistance) continue;
                objectiveGuard = i;
                objectiveDistance = distance;
            }

            bool easy = _flow != null && _flow.Rules.Difficulty == BattleDifficulty.Easy;
            int ownLiving = 0;
            int enemyLiving = 0;
            for (int i = 0; i < formations.Count; i++)
            {
                if (_alive[i] <= 0) continue;
                if (formations[i].Team == Team) { if (!_routing[i]) ownLiving++; }
                else enemyLiving++;
            }

            if (!easy) AssignGateAssault(formations);
            if (!easy) AssignWallGarrisons(formations);
            UpdatePlan(ownLiving, enemyLiving, formations);
            UpdateGeneralRally();
            if (!easy) UpdateReserve(formations);

            if (!easy && !_layoutsApplied && ownLiving >= 3)
            {
                _layoutsApplied = true;
                ApplyTacticalLayouts(formations);
            }

            bool useBattleLine = false;
            int[] infantryLine = Array.Empty<int>();
            int infantryCount = 0;
            int[] wingCav = Array.Empty<int>();
            int cavCount = 0;
            if (!easy && !hasObjective && ownLiving >= 3
                && TryBuildBattleLine(formations, out Vector3 lineCenter, out Vector3 lineFwd, out Vector3 lineRight,
                    out float lineYaw, out float minFrontDist, out infantryLine, out infantryCount,
                    out wingCav, out cavCount)
                && minFrontDist > 20f)
            {
                useBattleLine = true;
                float advanceDist = Plan == BattlePlan.Hold ? 0f
                    : Mathf.Min(12f, Mathf.Max(4f, minFrontDist - 12f));
                Vector3 advanceCenter = lineCenter + lineFwd * advanceDist;
                const float SlotGap = 10f;
                float halfSpan = (infantryCount - 1) * 0.5f * SlotGap;
                for (int k = 0; k < infantryCount; k++)
                {
                    int fid = infantryLine[k];
                    if (fid == _reserveFormation) continue;
                    if (cavCount == 0 && k == infantryCount - 1) continue;
                    if (IsFormationInMelee(fid)) continue;
                    float lateral = -halfSpan + k * SlotGap;
                    Vector3 slot = Passable(advanceCenter + lineRight * lateral);
                    MoveFacingIfChanged(formations[fid], slot, lineYaw);
                }
            }

            for (int i = 0; i < formations.Count; i++)
            {
                FormationData form = formations[i];
                if (form.Team != Team || _alive[i] <= 0) continue;
                UnitDefinition def = _sim.FormationDefs[i];
                if (def == null) continue;
                Vector3 own = _centers[i];

                if (_routing[i])
                {
                    if (!_sim.Morale.hasRally[i]) _sim.EnqueueRally(i, RallyPoint(own));
                    continue;
                }

                // Keep mounted or boarding wall/tower archers on their elevated firing posts,
                // and keep infantry currently crewing or marching to equip a battering ram on task.
                if (form.GarrisonStructureId >= 0 || form.PendingGarrisonId >= 0
                    || form.RamId >= 0 || form.PendingRamId >= 0)
                    continue;

                // City Siege Defender: hold the city interior and intercept enemies who breach inside.
                if (_flow != null && _flow.IsDefender(Team) && !easy)
                {
                    int nearestIn = NearestEnemy(own);
                    bool enemyInside = nearestIn >= 0 && (_centers[nearestIn] - objective).sqrMagnitude <= 46f * 46f;
                    if (!enemyInside)
                    {
                        if ((own - objective).sqrMagnitude > 22f * 22f)
                            MoveIfChanged(form, Passable(AvoidMissileZone(own, objective)));
                        else if (form.HasOrder && form.AttackTargetId >= 0)
                            _sim.EnqueueHalt(i);
                        continue;
                    }
                }

                // City Siege Attacker (after breach): push aggressively into the central plaza to conquer.
                if (_flow != null && _flow.IsAttacker(Team) && _flow.SiegeBreachOpen && !easy
                    && def.WeaponType != WeaponType.Missile && !def.IsGeneral && !IsFormationInMelee(i))
                {
                    int ne = NearestEnemy(own);
                    float dEnemy = ne >= 0 ? Vector3.Distance(own, _centers[ne]) : float.MaxValue;
                    if (dEnemy > 14f && (own - objective).sqrMagnitude > 14f * 14f)
                    {
                        MoveIfChanged(form, Passable(AvoidMissileZone(own, objective)));
                        continue;
                    }
                }

                // Operational layer: the reserve waits behind the line unless the line is in
                // trouble; an exhausted front formation swaps out with it.
                if (i == _reserveFormation)
                {
                    Vector3 post = ReservePoint(own);
                    if ((post - own).sqrMagnitude > 64f) MoveIfChanged(form, Passable(post));
                    else if (form.HasOrder) _sim.EnqueueHalt(i);
                    continue;
                }
                if (_reserveFormation >= 0 && IsFormationInMelee(i) && AvgFatigue(i) < FatigueReliefBelow)
                {
                    int reliefTarget = form.AttackTargetId >= 0 && IsEnemy(form.AttackTargetId)
                        ? form.AttackTargetId : NearestEnemy(own);
                    if (reliefTarget >= 0)
                    {
                        _rotationTarget = reliefTarget;
                        _sim.EnqueueAttack(_reserveFormation, reliefTarget, _centers[reliefTarget],
                            Yaw(_centers[reliefTarget] - _centers[_reserveFormation]));
                        MoveIfChanged(form, Passable(ReservePoint(own)));
                        _reserveFormation = -1;
                        continue;
                    }
                }

                int nearest = NearestEnemy(own);
                if (nearest < 0) continue;
                Vector3 enemy = _centers[nearest];
                float distance = Vector3.Distance(own, enemy);
                if (i == objectiveGuard && distance > 7f)
                {
                    if ((own - objective).sqrMagnitude > 16f)
                        MoveIfChanged(form, objective);
                    else if (form.HasOrder && form.AttackTargetId >= 0)
                        _sim.EnqueueHalt(i);
                    // Missile guards must still face the enemy: previously they stood on the
                    // objective with their backs to the attack and never fired.
                    if (def.WeaponType == WeaponType.Missile) FaceTarget(i, form.Yaw, own, enemy);
                    continue;
                }

                if (def.IsGeneral)
                {
                    // A general never seeks a fight. Stay behind the escort, or fall back to
                    // the rear edge when no escort remains; the old fallthrough charged it in.
                    Vector3 retreat = BackEdge(own);
                    int escort = FindEscort(i);
                    if (escort >= 0)
                    {
                        Vector3 behind = _centers[escort];
                        Vector3 away = behind - enemy;
                        away.y = 0f;
                        if (distance > 10f) retreat = behind + away.normalized * 7f;
                    }
                    if ((retreat - own).sqrMagnitude > 9f)
                        MoveIfChanged(form, Passable(retreat));
                    else if (form.HasOrder)
                        _sim.EnqueueHalt(i);
                    continue;
                }

                if (def.WeaponType == WeaponType.Missile && HasAmmo(form))
                {
                    float range = def.WeaponRange;
                    // Aim at the closest living soldier, not the centroid: the centroid can sit
                    // several ranks behind the front and made archers walk into contact.
                    Vector3 aim = TryNearestEnemySoldier(nearest, own, out Vector3 front) ? front : enemy;
                    float aimDistance = Vector3.Distance(own, aim);
                    float hold = range * (form.HasOrder ? 0.88f : 1.02f);
                    if (aimDistance <= hold)
                    {
                        if (form.HasOrder) _sim.EnqueueHalt(i);
                        FaceTarget(i, form.Yaw, own, aim);
                    }
                    else
                    {
                        Vector3 direction = (aim - own).normalized;
                        float standoff = Mathf.Min(range * 0.9f, aimDistance * 0.95f);
                        Vector3 stand = aim - direction * standoff;
                        if (!PathOkay(own, stand, aimDistance))
                        {
                            // No usable route: hold and shoot rather than ordering a walk
                            // through water to a standoff point on the far side.
                            if (form.HasOrder) _sim.EnqueueHalt(i);
                            FaceTarget(i, form.Yaw, own, aim);
                        }
                        else MoveIfChanged(form, Passable(stand));
                    }
                    continue;
                }

                if (useBattleLine && def.UnitClass != UnitClass.Cavalry
                    && (cavCount > 0 || i != infantryLine[infantryCount - 1])) continue;

                // Keep engaged melee units locked on their living target instead of breaking off and spinning.
                if (IsFormationInMelee(i) && form.AttackTargetId >= 0 && IsEnemy(form.AttackTargetId))
                {
                    _assigned[form.AttackTargetId]++;
                    continue;
                }

                int best = ChooseAttack(i);
                if (best < 0) continue;
                // Pursuit policy: cavalry may ride down a breaking enemy (short leash when
                // holding); infantry never abandons the line to chase routers.
                if (_routing[best])
                {
                    if (def.UnitClass == UnitClass.Cavalry)
                    {
                        float leash = Plan == BattlePlan.Hold ? 12f : 42f;
                        if (Vector3.Distance(own, _centers[best]) > leash) continue;
                    }
                    else if (Plan != BattlePlan.Assault) continue;
                }
                _assigned[best]++;
                Vector3 target = _centers[best];
                if (TryFlank(form, def, own, target)) continue;
                if (form.AttackTargetId != best)
                    _sim.EnqueueAttack(i, best, target, Yaw(target - own));
            }
        }

        private int ChooseAttack(int id)
        {
            var formations = _sim.FormationSystem.Formations;
            var form = formations[id];
            bool easy = _flow != null && _flow.Rules.Difficulty == BattleDifficulty.Easy;
            bool hard = _flow != null && _flow.Rules.Difficulty == BattleDifficulty.Hard;
            // Keep the three cheapest candidates. The cheapest by straight line can sit across
            // open water and need a long detour, so the choice is confirmed with a real path.
            int c0 = -1, c1 = -1, c2 = -1;
            float f0 = float.PositiveInfinity, f1 = float.PositiveInfinity, f2 = float.PositiveInfinity;
            for (int j = 0; j < formations.Count; j++)
            {
                if (!IsEnemy(j)) continue;
                float cost = Vector3.Distance(_centers[id], _centers[j]);
                if (form.AttackTargetId == j) cost -= 3f;
                if (_routing[j]) cost += 18f;
                if (!easy)
                {
                    float strength = _alive[j] / (float)Mathf.Max(1, formations[j].MemberCount);
                    cost += _assigned[j] * (hard ? 7f : 5f) + strength * 3f;
                    var ownDef = _sim.FormationDefs[id];
                    var enemyDef = _sim.FormationDefs[j];
                    if (hard && ownDef?.UnitClass == UnitClass.Cavalry)
                    {
                        if (enemyDef?.WeaponType == WeaponType.Missile) cost -= 7f;
                        if (_assigned[j] > 0) cost -= 5f; // hammer-and-anvil onto pinned enemy
                    }
                    if (ownDef?.WeaponType == WeaponType.Spear && enemyDef?.UnitClass == UnitClass.Cavalry
                        && IsEnemyNearAlliedBackline(j, 24f))
                    {
                        cost -= hard ? 14f : 10f; // screen cavalry threatening missiles/general
                    }
                }
                if (cost < f0) { c2 = c1; f2 = f1; c1 = c0; f1 = f0; c0 = j; f0 = cost; }
                else if (cost < f1) { c2 = c1; f2 = f1; c1 = j; f1 = cost; }
                else if (cost < f2) { c2 = j; f2 = cost; }
            }
            if (c0 < 0) return -1;
            // Difficulty changes target weighting, not physical reachability. Only skip the
            // path check when no navigation service exists at all.
            if (_sim.NavQuery == null) return c0;
            return Reachable(id, c0, c1, c2);
        }

        // Confirm the straight-line choice with a real path: an unreachable target is skipped and
        // a target whose route is a long detour around water loses to a neighbour that is
        // actually close on foot. Returns -1 when no candidate has a usable path so the caller
        // holds position instead of ordering a march through impassable terrain.
        private int Reachable(int id, int c0, int c1, int c2)
        {
            Vector3 own = _centers[id];
            int best = -1;
            float bestLen = float.PositiveInfinity;
            for (int k = 0; k < 3; k++)
            {
                int candidate = k == 0 ? c0 : (k == 1 ? c1 : c2);
                if (candidate < 0) continue;
                float straight = Vector3.Distance(own, _centers[candidate]);
                var path = _sim.NavQuery.GetPath(own, _centers[candidate]);
                if (path == null || path.Length == 0)
                {
                    if (straight < 3f) return candidate; // same cell, nothing to route
                    continue;                            // no route at all
                }
                float len = PathLength(path);
                if (len <= straight * 1.5f + 12f) return candidate;
                if (len < bestLen) { bestLen = len; best = candidate; }
            }
            return best;
        }

        private static float PathLength(Vector3[] path)
        {
            float total = 0f;
            for (int i = 1; i < path.Length; i++) total += Vector3.Distance(path[i - 1], path[i]);
            return total;
        }

        // Closest living soldier of a formation to `own`. Ranged standoff needs the front rank,
        // not the formation centroid, otherwise archers walk into melee range.
        private bool TryNearestEnemySoldier(int fid, Vector3 own, out Vector3 point)
        {
            point = Vector3.zero;
            var store = _sim.Soldiers;
            if (fid < 0 || fid >= _alive.Length || store == null) return false;
            var form = _sim.FormationSystem.Formations[fid];
            float best = float.PositiveInfinity;
            bool found = false;
            int end = form.MemberStart + form.MemberCount;
            for (int s = form.MemberStart; s < end; s++)
            {
                if (s < 0 || s >= store.Count) continue;
                if (store.States[s] == (int)SoldierState.Dead) continue;
                Vector3 p = store.Positions[s];
                float dx = p.x - own.x, dz = p.z - own.z;
                float d2 = dx * dx + dz * dz;
                if (d2 < best) { best = d2; point = p; found = true; }
            }
            return found;
        }

        private void FaceTarget(int fid, float yaw, Vector3 own, Vector3 point)
        {
            float turn = Mathf.DeltaAngle(yaw * Mathf.Rad2Deg, Yaw(point - own) * Mathf.Rad2Deg);
            if (Mathf.Abs(turn) > 12f)
                _sim.EnqueueRotate(fid, Mathf.Clamp(turn, -35f, 35f) * Mathf.Deg2Rad);
        }

        // A standoff point is only useful if the unit can actually walk to it. A detour over
        // several times the straight-line distance is treated as unreachable.
        private bool PathOkay(Vector3 from, Vector3 to, float straight)
        {
            if (_sim.NavQuery == null) return true;
            var path = _sim.NavQuery.GetPath(from, to);
            if (path == null || path.Length == 0) return straight < 3f;
            return PathLength(path) <= straight * 1.5f + 12f;
        }

        // Missile-zone avoidance (Standard/Hard): if the destination sits inside a
        // living enemy missile unit's range and we start outside it, shift the
        // destination sideways just enough to exit that disc (+2 m margin), keeping
        // the alternate side if the first is impassable. Easy never dodges; a unit
        // already under fire stays committed (no sideways shuffle mid-volley).
        private Vector3 AvoidMissileZone(Vector3 own, Vector3 target)
        {
            if (_flow == null || _flow.Rules.Difficulty == BattleDifficulty.Easy) return target;
            var forms = _sim.FormationSystem.Formations;
            Vector2 ownXZ = ToXZ(own), tgtXZ = ToXZ(target);
            for (int j = 0; j < forms.Count; j++)
            {
                if (forms[j].Team == Team || _alive[j] <= 0 || _routing[j]) continue;
                var edef = _sim.FormationDefs[j];
                if (edef == null || edef.WeaponType != WeaponType.Missile || edef.MissileAmmo <= 0) continue;
                Vector2 center = ToXZ(_centers[j]);
                float range = edef.WeaponRange;
                if ((tgtXZ - center).sqrMagnitude >= range * range) continue;
                if ((ownXZ - center).sqrMagnitude < range * range) continue; // already committed
                Vector2 dir = tgtXZ - ownXZ;
                if (dir.sqrMagnitude < 0.01f) return target;
                dir.Normalize();
                Vector2 perp = new Vector2(dir.y, -dir.x);
                // Nearest point P + perp*t (|t| minimal, both signs tried) that lies
                // outside the disc inflated by the safety margin. |rel + perp*t| = R'
                // is a quadratic in t with a = 1; take the smaller-magnitude root that
                // moves away from the center, then verify it truly exited.
                float inflated = range + 2f;
                Vector2 rel = tgtXZ - center;
                float along = Vector2.Dot(rel, perp);
                float disc = inflated * inflated - (rel.sqrMagnitude - along * along);
                if (disc < 0f) continue; // line of travel misses the inflated disc entirely
                float root = Mathf.Sqrt(disc);
                float tNear = -along - root; // exits on the near side
                float tFar = -along + root;  // exits on the far side
                float t = Mathf.Abs(tNear) <= Mathf.Abs(tFar) ? tNear : tFar;
                var terrain = _sim.Services.Terrain;
                Vector2 pushed = ClampInBounds(tgtXZ + perp * t);
                if ((pushed - center).sqrMagnitude < range * range
                    || !terrain.IsPassable(pushed, 1.2f))
                {
                    float other = t == tNear ? tFar : tNear;
                    pushed = ClampInBounds(tgtXZ + perp * other);
                    if ((pushed - center).sqrMagnitude < range * range
                        || !terrain.IsPassable(pushed, 1.2f)) continue;
                }
                return ToWorld(pushed);
            }
            return target;
        }

        private Vector2 ClampInBounds(Vector2 p)
        {
            var terrain = _sim.Services.Terrain;
            return terrain.ClampToBounds(p, 3f);
        }

        private bool TryFlank(FormationData form, UnitDefinition def, Vector3 own, Vector3 target)
        {
            if (_flow == null || _flow.Rules.Difficulty == BattleDifficulty.Easy
                || def.UnitClass != UnitClass.Cavalry || form.Id < 0
                || form.Id >= _flankStarted.Length || _flankFinished[form.Id]) return false;
            Vector3 direction = target - own;
            direction.y = 0f;
            if (_flankStarted[form.Id])
            {
                if (form.HasOrder && direction.sqrMagnitude > 100f
                    && (form.OrderTarget - own).sqrMagnitude > 12f) return true;
                _flankFinished[form.Id] = true;
                return false;
            }
            if (direction.sqrMagnitude < 18f * 18f || direction.sqrMagnitude > 48f * 48f) return false;
            Vector3 right = new Vector3(direction.z, 0f, -direction.x).normalized;
            Vector3 approach = own + direction * 0.60f;
            float side = form.Id >= 0 && form.Id < _flankSign.Length
                ? _flankSign[form.Id]
                : ((form.Id % 2 == 0) ? 1f : -1f);
            Vector3 flank = approach + right * (side * 11f);
            var terrain = _sim.Services.Terrain;
            if (!terrain.IsPassable(ToXZ(flank), 2f)) flank = approach - right * (side * 11f);
            if (!terrain.IsPassable(ToXZ(flank), 2f)) return false;
            _sim.EnqueueMove(form.Id, AvoidMissileZone(own, flank));
            _flankStarted[form.Id] = true;
            return true;
        }

        private int FindEscort(int id)
        {
            var forms = _sim.FormationSystem.Formations;
            int best = -1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < forms.Count; i++)
            {
                if (i == id || forms[i].Team != Team || _alive[i] == 0 || _routing[i]) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.IsGeneral || def.UnitClass != UnitClass.Infantry || def.WeaponType == WeaponType.Missile) continue;
                float distance = (_centers[i] - _centers[id]).sqrMagnitude;
                if (distance >= bestDistance) continue;
                best = i;
                bestDistance = distance;
            }
            return best;
        }

        private bool IsEnemyNearAlliedBackline(int enemyFid, float radius)
        {
            float rSq = radius * radius;
            Vector3 enemyPos = _centers[enemyFid];
            var formations = _sim.FormationSystem.Formations;
            for (int k = 0; k < formations.Count; k++)
            {
                if (formations[k].Team != Team || _alive[k] <= 0 || _routing[k]) continue;
                var def = _sim.FormationDefs[k];
                if (def == null || (def.WeaponType != WeaponType.Missile && !def.IsGeneral)) continue;
                Vector3 d = _centers[k] - enemyPos;
                d.y = 0f;
                if (d.sqrMagnitude <= rSq) return true;
            }
            return false;
        }

        private bool HasAmmo(FormationData form)
        {
            for (int i = form.MemberStart; i < form.MemberStart + form.MemberCount; i++)
                if (_sim.Soldiers.States[i] != (int)SoldierState.Dead && _sim.Projectiles.AmmoOf(i) > 0)
                    return true;
            return false;
        }

        private bool IsEnemy(int id)
        {
            int team = _sim.FormationSystem.Formations[id].Team;
            return team >= 0 && team != Team && _alive[id] > 0;
        }

        private int NearestEnemy(Vector3 own)
        {
            int best = -1;
            float bestCost = float.PositiveInfinity;
            for (int j = 0; j < _alive.Length; j++)
            {
                if (!IsEnemy(j)) continue;
                float cost = Vector3.Distance(own, _centers[j]) + (_routing[j] ? 12f : 0f);
                if (cost >= bestCost) continue;
                bestCost = cost;
                best = j;
            }
            return best;
        }

        private void ApplyTacticalLayouts(System.Collections.Generic.List<FormationData> formations)
        {
            for (int i = 0; i < formations.Count; i++)
            {
                if (formations[i].Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                var def = _sim.FormationDefs[i];
                if (def == null) continue;
                if (def.WeaponType == WeaponType.Spear && formations[i].MemberCount >= 12)
                    _sim.EnqueueSetLayout(i, (int)Layout.Phalanx);
                else if (def.UnitClass == UnitClass.Cavalry)
                    _sim.EnqueueSetLayout(i, (int)Layout.Wedge);
                else if (def.UnitClass == UnitClass.Archer && def.Armor < 4f)
                    _sim.EnqueueSetLayout(i, (int)Layout.Loose);
            }
        }

        private bool TryBuildBattleLine(System.Collections.Generic.List<FormationData> formations,
            out Vector3 lineCenter, out Vector3 lineFwd, out Vector3 lineRight,
            out float lineYaw, out float minFrontDist,
            out int[] infantryLine, out int infantryCount,
            out int[] wingCav, out int cavCount)
        {
            int n = formations.Count;
            infantryLine = new int[n];
            wingCav = new int[n];
            infantryCount = 0;
            cavCount = 0;
            lineCenter = Vector3.zero;
            lineFwd = Vector3.forward;
            lineRight = Vector3.right;
            lineYaw = 0f;
            minFrontDist = float.PositiveInfinity;

            Vector3 enemySum = Vector3.zero;
            int enemyCount = 0;
            for (int i = 0; i < n; i++)
            {
                if (IsEnemy(i)) { enemySum += _centers[i]; enemyCount++; }
                if (formations[i].Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.IsGeneral || def.WeaponType == WeaponType.Missile) continue;
                if (def.UnitClass == UnitClass.Cavalry) wingCav[cavCount++] = i;
                else
                {
                    infantryLine[infantryCount++] = i;
                    lineCenter += _centers[i];
                }
            }
            if (infantryCount == 0 || enemyCount == 0) return false;
            lineCenter /= infantryCount;
            Vector3 enemyCenter = enemySum / enemyCount;
            Vector3 toEnemy = enemyCenter - lineCenter;
            toEnemy.y = 0f;
            if (toEnemy.sqrMagnitude < 0.01f) return false;
            lineFwd = toEnemy.normalized;
            lineRight = new Vector3(lineFwd.z, 0f, -lineFwd.x);
            lineYaw = Mathf.Atan2(lineFwd.x, lineFwd.z);

            for (int k = 0; k < infantryCount; k++)
            {
                Vector3 pos = _centers[infantryLine[k]];
                for (int e = 0; e < n; e++)
                {
                    if (!IsEnemy(e)) continue;
                    float d = Vector3.Distance(pos, _centers[e]);
                    if (d < minFrontDist) minFrontDist = d;
                }
            }
            return true;
        }

        private bool IsFormationInMelee(int fid)
        {
            if (_sim.Soldiers == null || fid < 0 || fid >= _sim.FormationSystem.Formations.Count) return false;
            var f = _sim.FormationSystem.Formations[fid];
            int alive = 0, fighting = 0;
            for (int s = 0; s < f.MemberCount; s++)
            {
                int idx = f.MemberStart + s;
                if (idx < 0 || idx >= _sim.Soldiers.Count) continue;
                int st = _sim.Soldiers.States[idx];
                if (st == (int)SoldierState.Dead) continue;
                alive++;
                if (st == (int)SoldierState.Fighting) fighting++;
            }
            return alive > 0 && fighting * 5 >= alive;
        }

        private void MoveFacingIfChanged(FormationData form, Vector3 target, float yaw)
        {
            if (!form.HasOrder || form.AttackTargetId >= 0 || (form.OrderTarget - target).sqrMagnitude > 16f)
                _sim.EnqueueMoveFacing(form.Id, target, yaw);
        }

        private void MoveIfChanged(FormationData form, Vector3 target)
        {
            if (!form.HasOrder || form.AttackTargetId >= 0 || (form.OrderTarget - target).sqrMagnitude > 16f)
                _sim.EnqueueMove(form.Id, target);
        }

        private Vector3 BackEdge(Vector3 own)
        {
            if (_rear.HasValue) return ToWorld(_rear.Value);
            float half = _sim.Services.Terrain.HalfExtent;
            return new Vector3(Team == 0 ? -half + 5f : half - 5f, 0f, own.z);
        }

        private Vector3 RallyPoint(Vector3 own)
        {
            Vector3 point = BackEdge(own);
            int enemy = NearestEnemy(own);
            if (enemy >= 0)
            {
                Vector3 away = own - _centers[enemy];
                away.y = 0f;
                point += away.normalized * 6f;
            }
            return Passable(point);
        }

        // ---- plan / operational layer helpers ---------------------------------

        // One rally per battle: spend it when the army is buckling, not at first contact.
        private bool _rallyUsed;
        private void UpdateGeneralRally()
        {
            if (_rallyUsed || _sim.Morale == null) return;
            if (_sim.Morale.ArmyMorale(Team) > 0.45f) return;
            if (_sim.Morale.TryUseGeneralAbility(Team)) _rallyUsed = true;
        }

        private void UpdatePlan(int ownLiving, int enemyLiving, List<FormationData> formations)
        {
            _planTimer -= ThinkInterval;
            if (_planInitialized && _planTimer > 0f) return;
            _planTimer = PlanCadenceSeconds;
            _planInitialized = true;
            if (_sim.Siege != null && _sim.Siege.Active) { Plan = BattlePlan.Assault; return; }
            if (ownLiving * 1.25f < enemyLiving) { Plan = BattlePlan.Hold; return; }
            if (CavalryAdvantage(formations)) { Plan = BattlePlan.Flank; return; }
            Plan = BattlePlan.Advance;
        }

        private bool CavalryAdvantage(List<FormationData> formations)
        {
            int ownCav = 0, enemyCav = 0;
            for (int i = 0; i < formations.Count; i++)
            {
                if (_alive[i] <= 0 || _routing[i]) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.UnitClass != UnitClass.Cavalry) continue;
                if (formations[i].Team == Team) ownCav++; else enemyCav++;
            }
            return ownCav > enemyCav;
        }

        private void UpdateReserve(List<FormationData> formations)
        {
            if (_reserveFormation >= 0)
            {
                bool valid = _reserveFormation < formations.Count && _alive[_reserveFormation] > 0
                    && !_routing[_reserveFormation];
                if (!valid) _reserveFormation = -1;
                else if (Plan == BattlePlan.Assault || ReserveShouldCommit(formations))
                {
                    int target = _rotationTarget >= 0 && IsEnemy(_rotationTarget) && _alive[_rotationTarget] > 0
                        ? _rotationTarget : NearestEnemy(_centers[_reserveFormation]);
                    if (target >= 0)
                    {
                        _sim.EnqueueAttack(_reserveFormation, target, _centers[target],
                            Yaw(_centers[target] - _centers[_reserveFormation]));
                        _reserveFormation = -1;
                    }
                }
                else return;
            }
            if (Plan == BattlePlan.Assault || CountOwnLiving(formations) < 4) return;
            int best = -1;
            float bestScore = -1f;
            for (int i = 0; i < formations.Count; i++)
            {
                var f = formations[i];
                if (f.Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.IsGeneral || def.WeaponType == WeaponType.Missile) continue;
                if (def.UnitClass != UnitClass.Infantry) continue;
                if (i == _gateAssaultFormation || IsFormationInMelee(i)) continue;
                float score = _alive[i] * 10f + AvgFatigue(i);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            _reserveFormation = best;
        }

        private bool ReserveShouldCommit(List<FormationData> formations)
        {
            int ownFront = 0, enemyFront = 0;
            for (int i = 0; i < formations.Count; i++)
            {
                if (_alive[i] <= 0) continue;
                if (formations[i].Team == Team)
                {
                    if (_routing[i]) return true;
                    ownFront++;
                }
                else if (!_routing[i]) enemyFront++;
            }
            if (ownFront < enemyFront) return true;
            if (_reserveFormation >= 0)
            {
                Vector3 post = _centers[_reserveFormation];
                for (int i = 0; i < formations.Count; i++)
                {
                    if (_alive[i] <= 0 || _routing[i] || formations[i].Team == Team) continue;
                    if ((_centers[i] - post).sqrMagnitude < ReserveCommitEnemyRadius * ReserveCommitEnemyRadius)
                        return true;
                }
            }
            return false;
        }

        private int CountOwnLiving(List<FormationData> formations)
        {
            int count = 0;
            for (int i = 0; i < formations.Count; i++)
                if (formations[i].Team == Team && _alive[i] > 0 && !_routing[i]) count++;
            return count;
        }

        private float AvgFatigue(int fid)
        {
            FormationData form = _sim.FormationSystem.Formations[fid];
            if (form.MemberCount <= 0) return 100f;
            float sum = 0f;
            int count = 0;
            for (int s = 0; s < form.MemberCount; s++)
            {
                int idx = form.MemberStart + s;
                if (!_sim.Soldiers.IsAlive(idx)) continue;
                sum += _sim.Soldiers.Fatigue[idx];
                count++;
            }
            return count > 0 ? sum / count : 100f;
        }

        // A spot just behind the line: the reserve should be close enough to plug a gap but
        // far enough not to eat missiles meant for the front.
        private Vector3 ReservePoint(Vector3 own)
        {
            Vector3 rear = BackEdge(own);
            Vector3 dir = rear - own;
            dir.y = 0f;
            float dist = Mathf.Min(20f, dir.magnitude);
            Vector3 offset = dir.sqrMagnitude > 0.01f ? dir.normalized * dist : Vector3.zero;
            return Passable(own + offset);
        }

        private Vector3 Passable(Vector3 p)
        {
            var terrain = _sim.Services.Terrain;
            return ToWorld(terrain.NearestPassable(terrain.ClampToBounds(ToXZ(p), 3f),
                14f, BattleTerrain.AgentClearance));
        }

        private static Vector2 ToXZ(Vector3 v) => new Vector2(v.x, v.z);
        private static Vector3 ToWorld(Vector2 v) => new Vector3(v.x, 0f, v.y);
        private static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z);
    }
}
