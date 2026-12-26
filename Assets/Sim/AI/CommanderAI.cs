using System;
using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // Deterministic Rome II-style tactical commander per CPU team:
    //  - Field battles: coordinated infantry battle line, dynamic Square/Testudo/Phalanx/Wedge/Loose
    //    drills, real BattlePlan.Flank wing cavalry sweeps, anti-spear cavalry awareness, smart ranged
    //    target priority & skirmish kiting, proper behind-line reserve rotation, centered General aura.
    //  - Siege attack: concentrated battering ram crewing, assault staging outside tower range,
    //    archer wall suppression, aggressive breach exploitation in Column clearing the gatehouse throat.
    //  - Siege defense: attacker-facing wall/tower garrisons, spear/phalanx gatehouse killbox inside
    //    DefenderStiffenRadius, dynamic city-ring breach detection, reserve shifting, plaza last stand.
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
        private int _primarySiegeGate = -1;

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
            _primarySiegeGate = -1;
            _rallyUsed = false;
            _reserveFormation = -1;
            _rotationTarget = -1;
            _planInitialized = false;
            _planTimer = 0f;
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

        // ---- Siege Assault Coordination ----

        private int SelectPrimaryAssaultGate(StructureStore structures, Vector3 armyCenter)
        {
            if (structures == null || structures.GateCount == 0) return -1;
            int best = -1;
            float bestScore = float.MaxValue;
            Vector2 c2 = ToXZ(armyCenter);
            for (int i = 0; i < structures.Count; i++)
            {
                if (!structures.IsGate(i) || structures.IsBreached(i)) continue;
                float dist = Vector2.Distance(c2, structures.GatePosition(i));
                // Strongly prefer already-damaged gates to finish the breach.
                float hpFrac = structures.GateMaxHealth[i] > 0f
                    ? structures.GateHealth[i] / structures.GateMaxHealth[i] : 1f;
                float score = dist - (1f - hpFrac) * 45f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        private void AssignGateAssault(List<FormationData> formations, Vector3 ownArmyCenter)
        {
            var structures = _sim.Services != null ? _sim.Services.Structures : null;
            bool siege = _flow != null && _flow.IsSiege && structures != null && structures.GateCount > 0;
            if (!siege || _flow.IsDefender(Team))
            {
                _gateAssaultFormation = -1;
                _gateAssaultGate = -1;
                _primarySiegeGate = -1;
                return;
            }
            if (structures.AnyBreach)
            {
                _gateAssaultFormation = -1;
                _gateAssaultGate = -1;
                // Once a breach opens, release any ram crew still tied up on another intact gate
                // so the entire attacking force floods through the open doorway.
                for (int i = 0; i < formations.Count; i++)
                {
                    if (formations[i].Team == Team && _alive[i] > 0
                        && (formations[i].RamId >= 0 || formations[i].PendingRamId >= 0))
                        _sim.EnqueueDropRam(i);
                }
                return;
            }

            _primarySiegeGate = SelectPrimaryAssaultGate(structures, ownArmyCenter);
            if (_primarySiegeGate < 0) return;

            // 1) Crew all available friendly battering rams and focus them onto the primary gate.
            int activeRams = 0;
            if (_sim.Siege != null && _sim.Siege.Rams.Count > 0)
            {
                for (int r = 0; r < _sim.Siege.Rams.Count; r++)
                {
                    var ram = _sim.Siege.Rams[r];
                    if (!ram.Active || ram.Team != Team) continue;
                    _sim.Siege.OrderSpecificRamToGate(ram.Id, _primarySiegeGate);
                    if (ram.IsCrewed) { activeRams++; continue; }

                    bool alreadyPending = false;
                    for (int k = 0; k < formations.Count; k++)
                        if (formations[k].Team == Team && _alive[k] > 0 && formations[k].PendingRamId == ram.Id)
                        { alreadyPending = true; activeRams++; break; }
                    if (alreadyPending) continue;

                    int bestCrew = -1;
                    float bestRamDist = float.MaxValue;
                    Vector2 rp = new Vector2(ram.Position.x, ram.Position.z);
                    for (int i = 0; i < formations.Count; i++)
                    {
                        if (formations[i].Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                        if (formations[i].RamId >= 0 || formations[i].PendingRamId >= 0) continue;
                        if (!_sim.Siege.CanCrewRam(i)) continue;
                        var crewDef = _sim.FormationDefs[i];
                        // AI prefers melee infantry for pushing rams so generals/archers/cav stay free.
                        if (crewDef == null || crewDef.IsGeneral || crewDef.UnitClass != UnitClass.Infantry) continue;
                        float d = Vector2.SqrMagnitude(new Vector2(_centers[i].x, _centers[i].z) - rp);
                        if (d < bestRamDist) { bestRamDist = d; bestCrew = i; }
                    }
                    if (bestCrew >= 0)
                    {
                        _sim.EnqueueEquipRam(bestCrew, ram.Id);
                        activeRams++;
                    }
                }
            }

            // 2) Commit an assault infantry formation (preferring axes) in Column layout to help
            //    batter the gate alongside or in place of rams, recovering immediately if stalled.
            if (_gateAssaultFormation >= 0)
            {
                bool invalid = _gateAssaultFormation >= formations.Count
                    || _alive[_gateAssaultFormation] <= 0 || _routing[_gateAssaultFormation]
                    || formations[_gateAssaultFormation].RamId >= 0
                    || structures.IsBreached(_gateAssaultGate);
                if (invalid)
                {
                    _gateAssaultFormation = -1;
                    _gateAssaultGate = -1;
                }
                else
                {
                    var af = formations[_gateAssaultFormation];
                    if (af.SiegeGateId != _gateAssaultGate || !af.HasOrder)
                        _sim.EnqueueAttackGate(_gateAssaultFormation, _gateAssaultGate);
                    if (af.Layout != Layout.Column)
                        _sim.EnqueueSetLayout(_gateAssaultFormation, (int)Layout.Column);
                    return;
                }
            }

            if (activeRams >= 2) return; // both rams active; keep remaining infantry fresh for breach storm
            int bestFormation = -1;
            float bestCost = float.MaxValue;
            Vector2 gp = structures.GatePosition(_primarySiegeGate);
            for (int i = 0; i < formations.Count; i++)
            {
                if (formations[i].Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                if (formations[i].RamId >= 0 || formations[i].PendingRamId >= 0) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.IsGeneral || def.WeaponType == WeaponType.Missile || def.UnitClass == UnitClass.Cavalry) continue;
                float cost = Vector2.Distance(ToXZ(_centers[i]), gp);
                if (def.WeaponType == WeaponType.Axe) cost -= 16f; // axes hack gates 1.35x faster
                if (cost < bestCost) { bestCost = cost; bestFormation = i; }
            }
            if (bestFormation >= 0)
            {
                _gateAssaultFormation = bestFormation;
                _gateAssaultGate = _primarySiegeGate;
                _sim.EnqueueSetLayout(bestFormation, (int)Layout.Column);
                _sim.EnqueueAttackGate(bestFormation, _primarySiegeGate);
            }
        }

        // ---- Siege Defense Wall & Tower Garrisons ----

        private void AssignWallGarrisons(List<FormationData> formations, Vector3 enemyArmyCenter, Vector3 objective)
        {
            var structures = _sim.Services != null ? _sim.Services.Structures : null;
            if (structures == null || _flow == null) return;
            bool isSiegeDef = _flow.IsDefender(Team);
            bool isHoldFort = _flow.Rules.Mode == BattleMode.HoldGround && _flow.HasObjective;
            if (!isSiegeDef && !isHoldFort) return;

            // In City Siege, if attackers breach and press deep near the central plaza, dismount
            // out-of-range wall archers so they drop down to reinforce the capture courtyard.
            if (isSiegeDef && _flow.SiegeBreachOpen)
            {
                bool plazaThreat = AnyEnemyWithin(objective, 28f);
                if (plazaThreat)
                {
                    for (int i = 0; i < formations.Count; i++)
                    {
                        var f = formations[i];
                        if (f.Team != Team || _alive[i] <= 0 || f.GarrisonStructureId < 0) continue;
                        var def = _sim.FormationDefs[i];
                        float range = def != null ? def.WeaponRange : 45f;
                        int ne = NearestEnemy(_centers[i]);
                        if (ne < 0 || Vector3.Distance(_centers[i], _centers[ne]) > range * 1.1f)
                            _sim.EnqueueDismountWall(i, objective);
                    }
                    return;
                }
            }

            int mountedOrPending = 0;
            for (int i = 0; i < formations.Count; i++)
                if (formations[i].Team == Team && _alive[i] > 0
                    && (formations[i].GarrisonStructureId >= 0 || formations[i].PendingGarrisonId >= 0))
                    mountedOrPending++;
            int cap = isSiegeDef ? 4 : 2;
            if (mountedOrPending >= cap) return;

            Vector2 enemyDir2 = ToXZ(enemyArmyCenter - objective);
            if (enemyDir2.sqrMagnitude > 0.01f) enemyDir2.Normalize();
            Vector2 threatenedGatePos = FindThreatenedGatePosition(structures, enemyArmyCenter, objective);

            for (int i = 0; i < formations.Count && mountedOrPending < cap; i++)
            {
                var f = formations[i];
                if (f.Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                if (f.GarrisonStructureId >= 0 || f.PendingGarrisonId >= 0) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.WeaponType != WeaponType.Missile) continue;
                // In Hold Ground, only mount fort towers if already near/inside the fort.
                if (isHoldFort && Vector3.Distance(_centers[i], objective) > 46f) continue;

                // Prioritize towers & walls facing the attacker & flanking the threatened gate!
                int bestStruct = -1;
                float bestScore = float.MaxValue;
                Vector2 own2 = ToXZ(_centers[i]);
                for (int s = 0; s < structures.Count; s++)
                {
                    if (!structures.IsMountable(s)) continue;
                    if (isHoldFort && !structures.IsTower(s)) continue;
                    if (structures.GarrisonOwner[s] >= 0) continue;
                    Vector2 sp = structures.Positions[s];
                    float distOwn = Vector2.Distance(sp, own2);
                    float distThreatGate = Vector2.Distance(sp, threatenedGatePos);
                    float facingDot = enemyDir2.sqrMagnitude > 0.5f
                        ? Vector2.Dot((sp - ToXZ(objective)).normalized, enemyDir2)
                        : 0f;
                    // Prefer front-sector towers/walls commanding the threatened gate & approach.
                    float score = distThreatGate * 1.45f + distOwn * 0.35f - facingDot * 32f
                        - (structures.IsTower(s) ? 10f : 0f);
                    if (score < bestScore) { bestScore = score; bestStruct = s; }
                }
                if (bestStruct >= 0)
                {
                    _sim.EnqueueMountWall(i, bestStruct);
                    mountedOrPending++;
                }
            }
        }

        private Vector2 FindThreatenedGatePosition(StructureStore structures, Vector3 enemyCenter, Vector3 objective)
        {
            int gate = FindThreatenedGateIndex(structures, enemyCenter);
            return gate >= 0 ? structures.GatePosition(gate) : ToXZ(objective);
        }

        private int FindThreatenedGateIndex(StructureStore structures, Vector3 enemyCenter)
        {
            if (structures == null || structures.GateCount == 0) return -1;
            int best = -1;
            float bestScore = float.MaxValue;
            Vector2 ec = ToXZ(enemyCenter);
            for (int i = 0; i < structures.Count; i++)
            {
                if (!structures.IsGate(i)) continue;
                Vector2 gp = structures.GatePosition(i);
                float d = Vector2.Distance(ec, gp);
                float hpFrac = structures.GateMaxHealth[i] > 0f
                    ? structures.GateHealth[i] / structures.GateMaxHealth[i] : 1f;
                // Breached or actively battered gates get top priority!
                float score = d - (structures.IsBreached(i) ? 80f : (1f - hpFrac) * 60f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        private float CityRingRadius(StructureStore structures, Vector3 objective)
        {
            if (structures == null) return 46f;
            float maxR = 38f;
            Vector2 obj2 = ToXZ(objective);
            for (int i = 0; i < structures.Count; i++)
            {
                int k = structures.Kinds[i];
                if (k != (int)BattlefieldDefinition.Structure.StructureKind.Wall
                    && k != (int)BattlefieldDefinition.Structure.StructureKind.Gate
                    && k != (int)BattlefieldDefinition.Structure.StructureKind.Palisade) continue;
                float r = Vector2.Distance(structures.Positions[i], obj2);
                if (r > maxR) maxR = r;
            }
            return maxR + 6f;
        }

        // ---- Main Think Loop ----

        private void Think()
        {
            var formations = _sim.FormationSystem.Formations;
            EnsureCapacity(formations.Count);
            Array.Clear(_assigned, 0, _assigned.Length);

            int objectiveGuard = -1;
            float objectiveDistance = float.PositiveInfinity;
            bool hasObjective = _flow != null && _flow.HasObjective;
            Vector3 objective = hasObjective ? ToWorld(_flow.Objective) : Vector3.zero;
            Vector3 ownSum = Vector3.zero, enemySum = Vector3.zero;
            int ownTotal = 0, enemyTotal = 0;

            for (int i = 0; i < formations.Count; i++)
            {
                _alive[i] = _sim.AliveCount(i);
                if (_alive[i] == 0) continue;
                _centers[i] = _sim.FormationCenter(i);
                _routing[i] = _sim.Morale != null && _sim.Morale.IsRouting(i);
                if (formations[i].Team == Team)
                {
                    if (!_routing[i]) { ownSum += _centers[i]; ownTotal++; }
                }
                else
                {
                    enemySum += _centers[i];
                    enemyTotal++;
                }
                var def = _sim.FormationDefs[i];
                if (!hasObjective || formations[i].Team != Team || _routing[i] || def == null) continue;
                float distance = (_centers[i] - objective).sqrMagnitude;
                if (def.WeaponType == WeaponType.Missile || def.IsGeneral) distance += 450f;
                if (distance >= objectiveDistance) continue;
                objectiveGuard = i;
                objectiveDistance = distance;
            }

            Vector3 ownArmyCenter = ownTotal > 0 ? ownSum / ownTotal : Vector3.zero;
            Vector3 enemyArmyCenter = enemyTotal > 0 ? enemySum / enemyTotal : Vector3.zero;
            bool easy = _flow != null && _flow.Rules.Difficulty == BattleDifficulty.Easy;
            bool hard = _flow != null && _flow.Rules.Difficulty == BattleDifficulty.Hard;
            var structures = _sim.Services != null ? _sim.Services.Structures : null;

            if (!easy) AssignGateAssault(formations, ownArmyCenter);
            if (!easy) AssignWallGarrisons(formations, enemyArmyCenter, objective);
            UpdatePlan(ownTotal, enemyTotal, formations);
            UpdateGeneralRally(formations);
            if (!easy) UpdateReserve(formations);

            if (!easy && !_layoutsApplied && ownTotal >= 3)
            {
                _layoutsApplied = true;
                ApplyTacticalLayouts(formations);
            }
            if (!easy && ownTotal >= 2)
                UpdateDynamicDrills(formations);

            // Identify City Siege roles and gate-killbox defenders.
            bool isSiegeDef = _flow != null && _flow.IsDefender(Team) && !easy;
            bool isSiegeAtk = _flow != null && _flow.IsAttacker(Team) && !easy;
            int threatenedGate = (isSiegeDef && structures != null) ? FindThreatenedGateIndex(structures, enemyArmyCenter) : -1;
            float cityRingR = (isSiegeDef && structures != null) ? CityRingRadius(structures, objective) : 46f;
            bool anyEnemyInsideCity = isSiegeDef && (AnyEnemyWithin(objective, cityRingR) || (_flow != null && _flow.SiegeBreachOpen && AnyEnemyWithin(objective, cityRingR + 12f)));
            int gateKillboxA = -1, gateKillboxB = -1;
            if (isSiegeDef && threatenedGate >= 0)
                PickGateDefenders(formations, objectiveGuard, structures.GatePosition(threatenedGate), out gateKillboxA, out gateKillboxB);

            // Coordinated open-field battle line + flanking cavalry wings.
            bool useBattleLine = false;
            int[] infantryLine = Array.Empty<int>();
            int infantryCount = 0;
            int[] wingCav = Array.Empty<int>();
            int cavCount = 0;
            Vector3 frontLineCenter = ownArmyCenter;
            if (!easy && !hasObjective && ownTotal >= 3
                && TryBuildBattleLine(formations, out Vector3 lineCenter, out Vector3 lineFwd, out Vector3 lineRight,
                    out float lineYaw, out float minFrontDist, out infantryLine, out infantryCount,
                    out wingCav, out cavCount))
            {
                frontLineCenter = lineCenter;
                if (minFrontDist > 20f)
                {
                    useBattleLine = true;
                    float advanceDist = Plan == BattlePlan.Hold ? 0f
                        : Mathf.Min(12f, Mathf.Max(4f, minFrontDist - 12f));
                    Vector3 advanceCenter = lineCenter + lineFwd * advanceDist;
                    const float SlotGap = 11.5f;
                    float halfSpan = (infantryCount - 1) * 0.5f * SlotGap;
                    for (int k = 0; k < infantryCount; k++)
                    {
                        int fid = infantryLine[k];
                        if (fid == _reserveFormation) continue;
                        if (IsFormationInMelee(fid)) continue;
                        float lateral = -halfSpan + k * SlotGap;
                        Vector3 slot = Passable(advanceCenter + lineRight * lateral);
                        MoveFacingIfChanged(formations[fid], slot, lineYaw);
                    }
                    // Keep flanking wing cavalry screening on defensive Hold; on Advance/Flank/Assault
                    // let cavalry immediately select exposed flanks & skirmishers via ChooseAttack/TryFlank.
                    if (cavCount > 0 && Plan == BattlePlan.Hold)
                    {
                        for (int c = 0; c < cavCount; c++)
                        {
                            int cfid = wingCav[c];
                            if (IsFormationInMelee(cfid)) continue;
                            float side = (c % 2 == 0) ? 1f : -1f;
                            float wingLat = halfSpan + 14f + (c / 2) * 8f;
                            Vector3 wingPos = Passable(AvoidMissileZone(_centers[cfid],
                                lineCenter - lineFwd * 4f + lineRight * (side * wingLat)));
                            MoveFacingIfChanged(formations[cfid], wingPos, lineYaw);
                        }
                    }
                }
            }

            // Per-formation tactical decision pass.
            int stagingIndex = 0;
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

                // Keep mounted/boarding wall archers and active ram crews on task.
                if (form.GarrisonStructureId >= 0 || form.PendingGarrisonId >= 0
                    || form.RamId >= 0 || form.PendingRamId >= 0)
                    continue;

                // ---- City Siege Defense: Gate Killbox, Staged Fallback & Plaza Last Stand ----
                if (isSiegeDef)
                {
                    if (HandleCitySiegeDefense(i, form, def, own, objective, structures,
                        threatenedGate, gateKillboxA, gateKillboxB, objectiveGuard, anyEnemyInsideCity, enemyArmyCenter))
                        continue;
                }

                // ---- City Siege Attack: Staging, Wall Suppression & Breach Storm ----
                if (isSiegeAtk && structures != null && structures.GateCount > 0)
                {
                    if (HandleCitySiegeAttack(i, form, def, own, objective, structures, ref stagingIndex))
                        continue;
                }

                // Operational reserve holds behind the frontline centroid and swaps out exhausted melee units.
                if (i == _reserveFormation)
                {
                    Vector3 post = ReservePoint(frontLineCenter);
                    if ((post - own).sqrMagnitude > 49f) MoveIfChanged(form, Passable(post));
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
                        MoveIfChanged(form, Passable(ReservePoint(frontLineCenter)));
                        _reserveFormation = -1;
                        continue;
                    }
                }

                int nearest = NearestEnemy(own);
                if (nearest < 0) continue;
                Vector3 enemy = _centers[nearest];
                float distance = Vector3.Distance(own, enemy);

                if (i == objectiveGuard && distance > 9f)
                {
                    // Do not slam into sealed city walls before a breach opens.
                    if (!isSiegeAtk || (_flow != null && _flow.SiegeBreachOpen))
                    {
                        if ((own - objective).sqrMagnitude > 16f)
                            MoveIfChanged(form, objective);
                        else if (form.HasOrder && form.AttackTargetId >= 0)
                            _sim.EnqueueHalt(i);
                        if (def.WeaponType == WeaponType.Missile) FaceTarget(i, form.Yaw, own, enemy);
                        continue;
                    }
                }

                if (def.IsGeneral)
                {
                    // Center general's 12m morale aura behind the active frontline rather than
                    // shadowing a single distant escort; retreat to rear if threatened.
                    Vector3 retreat = BackEdge(own);
                    if (distance > 12f && ownTotal > 1)
                    {
                        Vector3 away = frontLineCenter - enemyArmyCenter;
                        away.y = 0f;
                        if (away.sqrMagnitude < 0.01f) away = retreat - frontLineCenter;
                        away.Normalize();
                        retreat = frontLineCenter + away * 9.5f;
                    }
                    else
                    {
                        int escort = FindEscort(i);
                        if (escort >= 0 && distance > 10f)
                        {
                            Vector3 away = _centers[escort] - enemy;
                            away.y = 0f;
                            retreat = _centers[escort] + (away.sqrMagnitude > 0.01f ? away.normalized * 8f : Vector3.zero);
                        }
                    }
                    if ((retreat - own).sqrMagnitude > 9f)
                        MoveIfChanged(form, Passable(retreat));
                    else if (form.HasOrder)
                        _sim.EnqueueHalt(i);
                    continue;
                }

                // ---- Ranged Units: Priority Targeting + Active Skirmish Kiting ----
                if (def.WeaponType == WeaponType.Missile && HasAmmo(form))
                {
                    float range = def.WeaponRange;
                    // Active skirmish kiting on Standard/Hard when enemy closes inside 13m.
                    if (!easy && distance < 13f && !IsFormationInMelee(i) && _flow != null)
                    {
                        Vector3 away = own - enemy;
                        away.y = 0f;
                        if (away.sqrMagnitude > 0.01f)
                        {
                            Vector3 kite = Passable(own + away.normalized * 12f);
                            if (Vector3.Distance(kite, enemy) > distance + 3f && PathOkay(own, kite, 14f))
                            {
                                MoveIfChanged(form, kite);
                                continue;
                            }
                        }
                    }

                    int missileTarget = (!easy) ? ChooseMissileTarget(i, own, range, nearest) : nearest;
                    Vector3 aim = TryNearestEnemySoldier(missileTarget, own, out Vector3 front) ? front : _centers[missileTarget];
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
                            if (form.HasOrder) _sim.EnqueueHalt(i);
                            FaceTarget(i, form.Yaw, own, aim);
                        }
                        else MoveIfChanged(form, Passable(stand));
                    }
                    continue;
                }

                // Battle line already issued march orders to infantry & defensive wing cavalry.
                if (useBattleLine && def.UnitClass != UnitClass.Cavalry
                    && (cavCount > 0 || i != infantryLine[infantryCount - 1])) continue;
                if (useBattleLine && def.UnitClass == UnitClass.Cavalry && Plan == BattlePlan.Hold) continue;

                // Keep engaged melee units locked on living targets instead of spinning.
                if (IsFormationInMelee(i) && form.AttackTargetId >= 0 && IsEnemy(form.AttackTargetId))
                {
                    _assigned[form.AttackTargetId]++;
                    continue;
                }

                // Hold Ground Fort Attackers: send cavalry through flanking side entrances instead of piling into one door.
                if (_flow != null && _flow.Rules.Mode == BattleMode.HoldGround && hasObjective
                    && !easy && def.UnitClass == UnitClass.Cavalry && Vector3.Distance(own, objective) > 36f)
                {
                    float side = _flankSign[i];
                    Vector3 sideDoor = new Vector3(0f, 0f, side * 34f);
                    if (Vector3.Distance(own, sideDoor) > 10f && !_flankStarted[i])
                    {
                        MoveIfChanged(form, Passable(AvoidMissileZone(own, sideDoor)));
                        _flankStarted[i] = true;
                        continue;
                    }
                }

                int best = ChooseAttack(i);
                if (best < 0) continue;
                if (_routing[best])
                {
                    if (def.UnitClass == UnitClass.Cavalry)
                    {
                        float leash = Plan == BattlePlan.Hold ? 14f : 44f;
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

        // ---- City Siege Defense Tactics ----

        private void PickGateDefenders(List<FormationData> formations, int objectiveGuard, Vector2 gatePos,
            out int defA, out int defB)
        {
            defA = -1; defB = -1;
            float bestA = float.MaxValue, bestB = float.MaxValue;
            for (int i = 0; i < formations.Count; i++)
            {
                if (i == objectiveGuard || formations[i].Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.IsGeneral || def.WeaponType == WeaponType.Missile || def.UnitClass != UnitClass.Infantry) continue;
                float score = Vector2.Distance(ToXZ(_centers[i]), gatePos);
                if (def.WeaponType == WeaponType.Spear) score -= 22f; // spears/phalanx anchor the gate killbox!
                if (score < bestA) { bestB = bestA; defB = defA; bestA = score; defA = i; }
                else if (score < bestB) { bestB = score; defB = i; }
            }
        }

        private bool HandleCitySiegeDefense(int i, FormationData form, UnitDefinition def, Vector3 own,
            Vector3 objective, StructureStore structures, int threatenedGate,
            int gateKillboxA, int gateKillboxB, int objectiveGuard, bool enemyInsideCity, Vector3 enemyArmyCenter)
        {
            if (structures == null || threatenedGate < 0) return false;
            Vector2 gp = structures.GatePosition(threatenedGate);
            Vector2 obj2 = ToXZ(objective);
            Vector2 inward = (obj2 - gp);
            if (inward.sqrMagnitude < 0.01f) inward = Vector2.right;
            inward.Normalize();
            Vector2 perp = new Vector2(-inward.y, inward.x);
            float faceOutYaw = Mathf.Atan2(-inward.x, -inward.y);
            bool breached = _flow != null && _flow.SiegeBreachOpen;
            bool plazaEmergency = AnyEnemyWithin(objective, 24f);

            // 1) Heavy spear/infantry killbox directly inside the threatened/breached gate
            //    (within DefenderStiffenRadius = 8m so intact gates gain 0.6x damage resistance,
            //    and breached gates become a brutal phalanx chokepoint!).
            if ((i == gateKillboxA || i == gateKillboxB) && !plazaEmergency)
            {
                float lat = (i == gateKillboxA) ? -2.8f : 2.8f;
                Vector2 post2 = gp + inward * (breached ? 7.2f : 5.6f) + perp * lat;
                Vector3 post = Passable(ToWorld(post2));
                if (IsFormationInMelee(i)) return true;
                int near = NearestEnemy(own);
                if (breached && near >= 0 && Vector3.Distance(own, _centers[near]) <= 14f
                    && Vector3.Distance(_centers[near], objective) <= CityRingRadius(structures, objective))
                {
                    _sim.EnqueueAttack(i, near, _centers[near], Yaw(_centers[near] - own));
                    return true;
                }
                if (def.WeaponType == WeaponType.Spear && form.Layout != Layout.Phalanx && form.MemberCount >= 12)
                    _sim.EnqueueSetLayout(i, (int)Layout.Phalanx);
                MoveFacingIfChanged(form, post, faceOutYaw);
                return true;
            }

            // 2) Ground archers stage 16-20m behind the threatened gate to pour arrows into the doorway.
            if (def.WeaponType == WeaponType.Missile && HasAmmo(form))
            {
                Vector2 firePost2 = plazaEmergency ? obj2 - inward * 5f : gp + inward * 18.5f;
                Vector3 firePost = Passable(ToWorld(firePost2));
                int near = NearestEnemy(own);
                if (near >= 0)
                {
                    float d = Vector3.Distance(own, _centers[near]);
                    if (d <= def.WeaponRange * 0.96f)
                    {
                        if (form.HasOrder) _sim.EnqueueHalt(i);
                        FaceTarget(i, form.Yaw, own, _centers[near]);
                        return true;
                    }
                }
                MoveFacingIfChanged(form, firePost, faceOutYaw);
                return true;
            }

            // 3) General anchors the central plaza morale aura.
            if (def.IsGeneral)
            {
                Vector3 stand = Passable(ToWorld(obj2 + inward * 6f));
                if ((stand - own).sqrMagnitude > 16f) MoveIfChanged(form, stand);
                else if (form.HasOrder) _sim.EnqueueHalt(i);
                return true;
            }

            // 4) Before attackers breach or enter the ring, stage remaining defenders & cavalry
            //    as a mobile inner reserve between the plaza and the threatened gate.
            if (!enemyInsideCity)
            {
                Vector2 reserve2 = def.UnitClass == UnitClass.Cavalry
                    ? Vector2.Lerp(obj2, gp, 0.45f) + perp * (_flankSign[i] * 9f)
                    : Vector2.Lerp(obj2, gp, 0.35f) + perp * (((i % 3) - 1) * 7f);
                Vector3 post = Passable(ToWorld(reserve2));
                if ((post - own).sqrMagnitude > 25f) MoveFacingIfChanged(form, post, faceOutYaw);
                else if (form.HasOrder && form.AttackTargetId >= 0) _sim.EnqueueHalt(i);
                return true;
            }

            // 5) Plaza Last Stand: keep the objective guard holding the 12m flag unless engaging inside plaza;
            //    never chase routing attackers outside the city walls!
            if (i == objectiveGuard && !IsFormationInMelee(i))
            {
                int near = NearestEnemy(own);
                if (near >= 0 && Vector3.Distance(_centers[near], objective) <= 18f)
                {
                    _sim.EnqueueAttack(i, near, _centers[near], Yaw(_centers[near] - own));
                    return true;
                }
                if ((own - objective).sqrMagnitude > 16f) MoveFacingIfChanged(form, objective, faceOutYaw);
                return true;
            }
            // Fall through to ChooseAttack for mobile defenders/cavalry counter-charging breachers inside!
            return false;
        }

        // ---- City Siege Attack Tactics ----

        private bool HandleCitySiegeAttack(int i, FormationData form, UnitDefinition def, Vector3 own,
            Vector3 objective, StructureStore structures, ref int stagingIndex)
        {
            if (i == _gateAssaultFormation && !structures.AnyBreach) return true;

            if (!structures.AnyBreach)
            {
                if (_primarySiegeGate < 0) return false;
                Vector2 gp = structures.GatePosition(_primarySiegeGate);
                Vector2 obj2 = ToXZ(objective);
                Vector2 outward = gp - obj2;
                if (outward.sqrMagnitude < 0.01f) outward = -Vector2.right;
                outward.Normalize();
                Vector2 perp = new Vector2(-outward.y, outward.x);
                float faceGateYaw = Mathf.Atan2(-outward.x, -outward.y);

                // Attacking archers advance to wall-suppression range outside the target gate to duel
                // wall-mounted defenders instead of standing idle at spawn!
                if (def.WeaponType == WeaponType.Missile && HasAmmo(form))
                {
                    int near = NearestEnemy(own);
                    if (near >= 0 && Vector3.Distance(own, _centers[near]) <= def.WeaponRange * 0.95f)
                    {
                        if (form.HasOrder) _sim.EnqueueHalt(i);
                        FaceTarget(i, form.Yaw, own, _centers[near]);
                        return true;
                    }
                    float supDist = Mathf.Clamp(def.WeaponRange * 0.78f, 26f, 44f);
                    float lat = ((stagingIndex++ % 3) - 1) * 9f;
                    Vector3 supPos = Passable(ToWorld(gp + outward * supDist + perp * lat));
                    MoveFacingIfChanged(form, supPos, faceGateYaw);
                    return true;
                }

                // General waits safely behind the staging line.
                if (def.IsGeneral)
                {
                    Vector3 genPos = Passable(ToWorld(gp + outward * 44f));
                    if ((genPos - own).sqrMagnitude > 25f) MoveIfChanged(form, genPos);
                    return true;
                }

                // Assault reserves stage outside tower volley range (28-36m from gate) ready to
                // flood through the instant the ram breaks the doors!
                int slot = stagingIndex++;
                float row = 28f + (slot / 3) * 8f;
                float latOff = ((slot % 3) - 1) * 10f;
                Vector3 stagePos = Passable(ToWorld(gp + outward * row + perp * latOff));
                MoveFacingIfChanged(form, stagePos, faceGateYaw);
                return true;
            }

            // ---- Post-Breach Storm ----
            if (def.IsGeneral || def.WeaponType == WeaponType.Missile || IsFormationInMelee(i)) return false;

            // Find closest breached gate; if we are still outside the walls, funnel through in Column
            // and clear defenders holding the gate throat before pushing to capture the plaza.
            int breachGate = NearestBreachedGate(structures, own);
            if (breachGate >= 0)
            {
                Vector2 bg = structures.GatePosition(breachGate);
                float ringR = Vector2.Distance(bg, ToXZ(objective));
                float myR = Vector2.Distance(ToXZ(own), ToXZ(objective));

                int throatDefender = NearestEnemyWithin(ToWorld(bg), 16f);
                if (throatDefender >= 0 && Vector3.Distance(own, _centers[throatDefender]) <= 34f)
                {
                    if (form.AttackTargetId != throatDefender)
                        _sim.EnqueueAttack(i, throatDefender, _centers[throatDefender], Yaw(_centers[throatDefender] - own));
                    return true;
                }

                if (myR > ringR + 2f)
                {
                    // Funnel through the breached doorway in Column so formations don't snag on jambs.
                    if (def.UnitClass == UnitClass.Infantry && form.Layout != Layout.Column && form.Layout != Layout.Testudo)
                        _sim.EnqueueSetLayout(i, (int)Layout.Column);
                    Vector2 inward = (ToXZ(objective) - bg).normalized;
                    Vector3 throughDoor = Passable(ToWorld(bg + inward * 10f));
                    MoveIfChanged(form, throughDoor);
                    return true;
                }
            }

            // Inside the city: switch back to combat formation and drive straight to capture plaza
            // (never use AvoidMissileZone sideways push inside tight city streets!).
            if (form.Layout == Layout.Column && def.UnitClass == UnitClass.Infantry)
                _sim.EnqueueSetLayout(i, (int)(def.WeaponType == WeaponType.Spear && form.MemberCount >= 12 ? Layout.Phalanx : Layout.Line));

            int ne = NearestEnemy(own);
            float dEnemy = ne >= 0 ? Vector3.Distance(own, _centers[ne]) : float.MaxValue;
            if (dEnemy > 13f && (own - objective).sqrMagnitude > 12f * 12f)
            {
                MoveIfChanged(form, Passable(objective));
                return true;
            }
            return false;
        }

        private int NearestBreachedGate(StructureStore structures, Vector3 own)
        {
            int best = -1;
            float bestD = float.MaxValue;
            Vector2 p = ToXZ(own);
            for (int i = 0; i < structures.Count; i++)
            {
                if (!structures.IsGate(i) || !structures.IsBreached(i)) continue;
                float d = Vector2.SqrMagnitude(structures.GatePosition(i) - p);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private bool AnyEnemyWithin(Vector3 center, float radius)
        {
            float r2 = radius * radius;
            for (int j = 0; j < _alive.Length; j++)
            {
                if (!IsEnemy(j) || _routing[j]) continue;
                Vector3 d = _centers[j] - center;
                d.y = 0f;
                if (d.sqrMagnitude <= r2) return true;
            }
            return false;
        }

        private int NearestEnemyWithin(Vector3 center, float radius)
        {
            float best = radius * radius;
            int id = -1;
            for (int j = 0; j < _alive.Length; j++)
            {
                if (!IsEnemy(j) || _routing[j]) continue;
                Vector3 d = _centers[j] - center;
                d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; id = j; }
            }
            return id;
        }

        // ---- Dynamic Tactical Drills ----

        private void UpdateDynamicDrills(List<FormationData> formations)
        {
            for (int i = 0; i < formations.Count; i++)
            {
                var f = formations[i];
                if (f.Team != Team || _alive[i] <= 0 || _routing[i]) continue;
                if (f.RamId >= 0 || f.GarrisonStructureId >= 0 || i == _gateAssaultFormation) continue;
                var def = _sim.FormationDefs[i];
                if (def == null || def.IsGeneral || def.UnitClass != UnitClass.Infantry || def.WeaponType == WeaponType.Missile) continue;
                if (IsFormationInMelee(i)) continue;

                // 1) Square anti-cavalry defense when enemy cavalry closes inside 18m.
                bool cavThreat = false;
                for (int e = 0; e < formations.Count; e++)
                {
                    if (!IsEnemy(e) || _routing[e]) continue;
                    var edef = _sim.FormationDefs[e];
                    if (edef == null || edef.UnitClass != UnitClass.Cavalry) continue;
                    if ((_centers[e] - _centers[i]).sqrMagnitude <= 18f * 18f) { cavThreat = true; break; }
                }
                if (cavThreat && f.Layout != Layout.Phalanx && f.Layout != Layout.Square)
                {
                    _sim.EnqueueSetLayout(i, (int)Layout.Square);
                    continue;
                }
                if (!cavThreat && f.Layout == Layout.Square)
                {
                    _sim.EnqueueSetLayout(i, (int)(def.WeaponType == WeaponType.Spear && f.MemberCount >= 12 ? Layout.Phalanx : Layout.Line));
                    continue;
                }

                // 2) Testudo shield roof when advancing under heavy missile fire (non-spear heavy infantry).
                if (def.WeaponType != WeaponType.Spear && def.Armor >= 4f)
                {
                    int ne = NearestEnemy(_centers[i]);
                    float dEnemy = ne >= 0 ? Vector3.Distance(_centers[i], _centers[ne]) : 99f;
                    if (f.MissileDisorder >= 0.24f && dEnemy > 15f && f.Layout != Layout.Testudo)
                        _sim.EnqueueSetLayout(i, (int)Layout.Testudo);
                    else if (f.Layout == Layout.Testudo && (dEnemy <= 14f || f.MissileDisorder < 0.05f))
                        _sim.EnqueueSetLayout(i, (int)Layout.Line);
                }
            }
        }

        // ---- Target Selection ----

        private int ChooseMissileTarget(int id, Vector3 own, float range, int fallbackNearest)
        {
            var formations = _sim.FormationSystem.Formations;
            int best = fallbackNearest;
            float bestScore = float.PositiveInfinity;
            float maxCheck = range * 1.12f;
            for (int j = 0; j < formations.Count; j++)
            {
                if (!IsEnemy(j)) continue;
                float d = Vector3.Distance(own, _centers[j]);
                if (d > maxCheck) continue;
                var edef = _sim.FormationDefs[j];
                float score = d;
                if (_routing[j]) score += 28f;
                if (formations[j].Layout == Layout.Testudo) score += 26f; // don't waste arrows on Testudo shields
                if (edef != null)
                {
                    if (edef.WeaponType == WeaponType.Missile) score -= 10f; // counter-battery enemy archers
                    if (edef.Armor < 4f) score -= 8f;                        // shred unarmored troops
                    if (edef.UnitClass == UnitClass.Cavalry && d < 28f) score -= 12f; // stop charging cav
                }
                if (formations[j].RamId >= 0) score -= 9f; // focus battering ram crews
                if (score < bestScore) { bestScore = score; best = j; }
            }
            return best;
        }

        private int ChooseAttack(int id)
        {
            var formations = _sim.FormationSystem.Formations;
            var form = formations[id];
            bool easy = _flow != null && _flow.Rules.Difficulty == BattleDifficulty.Easy;
            bool hard = _flow != null && _flow.Rules.Difficulty == BattleDifficulty.Hard;
            int c0 = -1, c1 = -1, c2 = -1;
            float f0 = float.PositiveInfinity, f1 = float.PositiveInfinity, f2 = float.PositiveInfinity;
            for (int j = 0; j < formations.Count; j++)
            {
                if (!IsEnemy(j)) continue;
                // Melee/cavalry cannot climb walls or towers to engage garrisoned archers;
                // skipping wall-mounted units prevents useless wall-hugging stalls.
                if (formations[j].GarrisonStructureId >= 0) continue;
                float cost = Vector3.Distance(_centers[id], _centers[j]);
                if (form.AttackTargetId == j) cost -= 3f;
                if (_routing[j]) cost += 18f;
                if (!easy)
                {
                    float strength = _alive[j] / (float)Mathf.Max(1, formations[j].MemberCount);
                    cost += _assigned[j] * (hard ? 7f : 5f) + strength * 3f;
                    var ownDef = _sim.FormationDefs[id];
                    var enemyDef = _sim.FormationDefs[j];
                    if (ownDef?.UnitClass == UnitClass.Cavalry)
                    {
                        if (enemyDef?.WeaponType == WeaponType.Missile) cost -= hard ? 11f : 8f;
                        if (_assigned[j] > 0) cost -= hard ? 7f : 5f; // hammer-and-anvil onto pinned enemy
                        // Avoid charging cavalry headlong into braced spears/phalanxes!
                        if (enemyDef?.WeaponType == WeaponType.Spear && _assigned[j] == 0
                            && (formations[j].Layout == Layout.Phalanx || formations[j].Layout == Layout.Square || formations[j].Layout == Layout.Line))
                            cost += hard ? 18f : 12f;
                    }
                    if (ownDef?.WeaponType == WeaponType.Axe && enemyDef != null && enemyDef.Armor >= 6f)
                        cost -= 6f; // armor-piercing axes seek heavy armor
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
            if (_sim.NavQuery == null) return c0;
            return Reachable(id, c0, c1, c2);
        }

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
                var path = _sim.NavQuery.GetPath(own, _centers[candidate], 8000);
                if (path == null || path.Length == 0)
                {
                    if (straight < 3f) return candidate;
                    continue;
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

        private bool PathOkay(Vector3 from, Vector3 to, float straight)
        {
            if (_sim.NavQuery == null) return true;
            var path = _sim.NavQuery.GetPath(from, to, 6000);
            if (path == null || path.Length == 0) return straight < 3f;
            return PathLength(path) <= straight * 1.5f + 12f;
        }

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
                if ((ownXZ - center).sqrMagnitude < range * range) continue;
                Vector2 dir = tgtXZ - ownXZ;
                if (dir.sqrMagnitude < 0.01f) return target;
                dir.Normalize();
                Vector2 perp = new Vector2(dir.y, -dir.x);
                float inflated = range + 2f;
                Vector2 rel = tgtXZ - center;
                float along = Vector2.Dot(rel, perp);
                float disc = inflated * inflated - (rel.sqrMagnitude - along * along);
                if (disc < 0f) continue;
                float root = Mathf.Sqrt(disc);
                float tNear = -along - root;
                float tFar = -along + root;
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
            if (direction.sqrMagnitude < 18f * 18f || direction.sqrMagnitude > 64f * 64f) return false;
            Vector3 right = new Vector3(direction.z, 0f, -direction.x).normalized;
            Vector3 approach = own + direction * 0.62f;
            float side = form.Id >= 0 && form.Id < _flankSign.Length
                ? _flankSign[form.Id]
                : ((form.Id % 2 == 0) ? 1f : -1f);
            float dist = direction.magnitude;
            float offset = (Plan == BattlePlan.Flank && dist > 40f) ? 18f : 11f;
            Vector3 flank = approach + right * (side * offset);
            var terrain = _sim.Services.Terrain;
            if (!terrain.IsPassable(ToXZ(flank), 2f)) flank = approach - right * (side * offset);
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

        private void ApplyTacticalLayouts(List<FormationData> formations)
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

        private bool TryBuildBattleLine(List<FormationData> formations,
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

        // ---- Plan & Operational Reserve ----

        private bool _rallyUsed;
        private void UpdateGeneralRally(List<FormationData> formations)
        {
            if (_rallyUsed || _sim.Morale == null) return;
            int wavering = 0;
            for (int i = 0; i < formations.Count; i++)
                if (formations[i].Team == Team && _alive[i] > 0 && (_routing[i] || _sim.Morale.formationMorale[i] < 40f))
                    wavering++;
            if (_sim.Morale.ArmyMorale(Team) > 0.52f && wavering < 2) return;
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
            bool anyMelee = false;
            for (int i = 0; i < formations.Count; i++)
            {
                if (_alive[i] <= 0) continue;
                if (formations[i].Team == Team)
                {
                    if (_routing[i]) return true;
                    if (IsFormationInMelee(i)) anyMelee = true;
                    ownFront++;
                }
                else if (!_routing[i]) enemyFront++;
            }
            if (anyMelee && ownFront < enemyFront) return true;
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

        // Anchored 16m behind the active frontline centroid (NOT behind the reserve's own
        // position, which previously walked the reserve backwards off the battlefield!).
        private Vector3 ReservePoint(Vector3 frontlineCenter)
        {
            Vector3 rear = BackEdge(frontlineCenter);
            Vector3 dir = rear - frontlineCenter;
            dir.y = 0f;
            float dist = Mathf.Min(16f, dir.magnitude);
            Vector3 offset = dir.sqrMagnitude > 0.01f ? dir.normalized * dist : Vector3.zero;
            return Passable(frontlineCenter + offset);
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
