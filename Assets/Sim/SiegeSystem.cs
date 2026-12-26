using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // City siege: gate integrity, usable battering rams, wall garrisons, and tower defense.
    // Pure deterministic sim data (no scene objects, no RNG).
    public sealed class SiegeSystem
    {
        public const float AssaultReach = 3.2f;
        public const float DamagePerSoldierPerSecond = 2.6f;
        public const float AxeDamageMult = 1.35f;
        public const float RamLayoutMult = 1.6f;
        public const float MaxGateDamagePerTick = 45f;
        // Depth: towers punish assaulting soldiers, a defended gate resists.
        public const float TowerRange = 24f;
        public const float TowerVolleyDamage = 14f;
        public const float TowerVolleyInterval = 2.5f;
        public const float DefenderStiffenRadius = 8f;
        public const float DefendedGateMult = 0.6f;
        // Battering ram constants (max 2 rams per attacking army, equippable by 1 infantry unit).
        public const float RamSpeed = 3.6f;
        public const float RamReach = 3.6f;
        public const float RamPickupReach = 7.5f;
        public const float RamDamagePerHit = 44f;
        public const float RamHitInterval = 1.7f;
        public const float RamPenthouseCoverMult = 0.32f;
        public const float MountReach = 7.5f;

        public sealed class BatteringRam
        {
            public int Id;
            public int Team;
            public int CrewFormationId = -1;
            public int TargetGateId = -1;
            public Vector3 Position;
            public Vector3 PrevPosition;
            public float Yaw;
            public float PrevYaw;
            public float WheelSpin;
            public float SwingPhase;
            public float HitCooldown;
            public int ImpactCount;
            public Vector3[] Path = new Vector3[0];
            public int PathIndex;
            public int PathGateId = -1;
            public float PathRetryTimer;
            public bool Active = true;
            public bool Swinging;
            public bool IsCrewed => CrewFormationId >= 0;
        }

        public BattleSimulation Sim;
        public StructureStore Structures;
        public SoldierStore Soldiers;
        public List<UnitDefinition> Defs;

        // Structure indices breached since Setup; presentation reads this to update gate meshes.
        public readonly List<int> BreachEvents = new List<int>();
        public readonly List<BatteringRam> Rams = new List<BatteringRam>(2);
        public int RamImpactCount;

        private readonly List<float> _damage = new List<float>();
        private float[] _towerCooldown = new float[0];
        public readonly List<Vector3> TowerVolleys = new List<Vector3>(16);

        public bool Active => Structures != null && Structures.GateCount > 0;
        public bool AnyBreach => Structures != null && Structures.AnyBreach;
        public int BreachedCount => Structures != null ? Structures.BreachedCount : 0;

        public void Setup(BattleSimulation sim)
        {
            Sim = sim;
            SyncBindings();
            BreachEvents.Clear();
            TowerVolleys.Clear();
            Rams.Clear();
            RamImpactCount = 0;
            _damage.Clear();
            if (Structures == null) return;
            for (int i = 0; i < Structures.Count; i++) _damage.Add(0f);
            _towerCooldown = new float[Structures.Count];
        }

        // Keep live references synchronized with Sim even if BattleSimulation.Setup() runs after
        // SetupBattlefield() (as BattleBootstrap.BuildBattle does).
        private void SyncBindings()
        {
            if (Sim == null) return;
            if (Sim.Services != null && Sim.Services.Structures != null)
                Structures = Sim.Services.Structures;
            if (Sim.Soldiers != null)
                Soldiers = Sim.Soldiers;
            if (Sim.FormationDefs != null)
                Defs = Sim.FormationDefs;
            if (Structures != null)
            {
                while (_damage.Count < Structures.Count) _damage.Add(0f);
                if (_towerCooldown.Length < Structures.Count)
                    _towerCooldown = new float[Structures.Count];
            }
        }

        // Spawn up to 2 battering rams for the besieging army clearly in front of the attacker's
        // deployment zone, oriented toward the nearest intact gates.
        public void SetupRams(int attackerTeam, int count, Vector2 attackerZone)
        {
            Rams.Clear();
            RamImpactCount = 0;
            if (Structures == null || Structures.GateCount == 0 || count <= 0) return;
            int clamped = Mathf.Clamp(count, 0, BattleRules.MaxSiegeRams);
            var gates = new List<int>();
            for (int i = 0; i < Structures.Count; i++)
                if (Structures.IsGate(i) && !Structures.IsBreached(i)) gates.Add(i);
            if (gates.Count == 0) return;

            gates.Sort((a, b) =>
                Vector2.SqrMagnitude(Structures.GatePosition(a) - attackerZone)
                .CompareTo(Vector2.SqrMagnitude(Structures.GatePosition(b) - attackerZone)));

            for (int r = 0; r < clamped; r++)
            {
                // Concentrate rams on the nearest gate first so the player (and AI) can focus a
                // breach immediately without dragging the second ram around the whole city.
                int gate = gates[0];
                Vector2 gp = Structures.GatePosition(gate);
                Vector2 toGate = gp - attackerZone;
                float distToGate = toGate.magnitude;
                Vector2 dir = distToGate > 0.01f ? toGate / distToGate : Vector2.right;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float lateral = clamped == 2 ? (r == 0 ? -7.5f : 7.5f) : 0f;
                // Place at the forward edge of deployment (clear of troops behind it, safe from towers).
                float forward = distToGate > 55f ? Mathf.Min(32f, distToGate - 26f)
                    : (distToGate > 22f ? 10f : 4f);
                Vector2 spawn = attackerZone + dir * forward + perp * lateral;
                if (Sim?.Services?.Terrain != null)
                    spawn = Sim.Services.Terrain.NearestPassable(spawn, 20f, 1.5f);
                float gy = Sim?.Services?.Terrain != null ? Sim.Services.Terrain.SampleHeight(spawn) : 0f;
                Vector3 pos = new Vector3(spawn.x, gy, spawn.y);
                float yaw = Mathf.Atan2(gp.x - spawn.x, gp.y - spawn.y);
                Rams.Add(new BatteringRam
                {
                    Id = r,
                    Team = attackerTeam,
                    TargetGateId = gate,
                    Position = pos,
                    PrevPosition = pos,
                    Yaw = yaw,
                    PrevYaw = yaw,
                    Active = true,
                });
            }
        }

        // Compute a clean passable approach point directly outside a gate's reachable face so
        // pathing around walls to far/side gates (e.g. west ram -> south gate) never picks a cell
        // inside the sealed city walls.
        public Vector3 GateApproachPoint(int gateId, Vector3 fromPos)
        {
            if (Structures == null || !Structures.IsGate(gateId)) return fromPos;
            Vector2 gp = Structures.GatePosition(gateId);
            Vector2 he = Structures.RectHalfExtents[gateId];
            bool alongX = he.x >= he.y;
            float outSign = alongX
                ? (gp.y >= 0f ? 1f : -1f)
                : (gp.x >= 0f ? 1f : -1f);
            Vector2 outerOff = alongX ? new Vector2(0f, outSign * (he.y + 2.6f)) : new Vector2(outSign * (he.x + 2.6f), 0f);
            Vector2 innerOff = -outerOff;
            Vector2 outerPt = gp + outerOff;
            Vector2 innerPt = gp + innerOff;
            var terrain = Sim?.Services?.Terrain;
            Vector2 chosen = outerPt;
            if (terrain != null)
            {
                outerPt = terrain.NearestPassable(outerPt, 10f, 1.2f);
                innerPt = terrain.NearestPassable(innerPt, 10f, 1.2f);
                int n = terrain.GridSize;
                Vector2 fg = terrain.WorldToGrid(new Vector2(fromPos.x, fromPos.z));
                int fgx = Mathf.Clamp(Mathf.RoundToInt(fg.x), 0, n - 1);
                int fgz = Mathf.Clamp(Mathf.RoundToInt(fg.y), 0, n - 1);
                int fromReg = terrain.RegionOfCell(fgx, fgz);
                Vector2 og = terrain.WorldToGrid(outerPt);
                int outReg = terrain.RegionOfCell(Mathf.Clamp(Mathf.RoundToInt(og.x), 0, n - 1), Mathf.Clamp(Mathf.RoundToInt(og.y), 0, n - 1));
                Vector2 ig = terrain.WorldToGrid(innerPt);
                int inReg = terrain.RegionOfCell(Mathf.Clamp(Mathf.RoundToInt(ig.x), 0, n - 1), Mathf.Clamp(Mathf.RoundToInt(ig.y), 0, n - 1));
                if (fromReg != 0)
                {
                    if (outReg == fromReg && inReg != fromReg) chosen = outerPt;
                    else if (inReg == fromReg && outReg != fromReg) chosen = innerPt;
                    else
                    {
                        float dOut = Vector2.SqrMagnitude(new Vector2(fromPos.x, fromPos.z) - outerPt);
                        float dIn = Vector2.SqrMagnitude(new Vector2(fromPos.x, fromPos.z) - innerPt);
                        chosen = dOut <= dIn ? outerPt : innerPt;
                    }
                }
                else
                {
                    chosen = outerPt;
                }
            }
            float gy = terrain != null ? terrain.SampleHeight(chosen) : 0f;
            return new Vector3(chosen.x, gy, chosen.y);
        }

        public void OrderRamToGate(int team, int gateId)
        {
            if (Structures == null || !Structures.IsGate(gateId) || Structures.IsBreached(gateId)) return;
            Vector2 gp = Structures.GatePosition(gateId);
            BatteringRam best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < Rams.Count; i++)
            {
                var ram = Rams[i];
                if (!ram.Active || ram.Team != team) continue;
                float d = Vector2.SqrMagnitude(new Vector2(ram.Position.x, ram.Position.z) - gp);
                if (ram.IsCrewed) d *= 0.25f;
                if (d < bestD) { bestD = d; best = ram; }
            }
            if (best != null) OrderSpecificRamToGate(best.Id, gateId);
        }

        public void OrderSpecificRamToGate(int ramId, int gateId)
        {
            if (ramId < 0 || ramId >= Rams.Count) return;
            if (Structures == null || !Structures.IsGate(gateId) || Structures.IsBreached(gateId)) return;
            var ram = Rams[ramId];
            if (!ram.Active) return;
            if (ram.TargetGateId != gateId)
            {
                ram.TargetGateId = gateId;
                ram.PathGateId = -1;
                ram.Path = new Vector3[0];
                ram.PathIndex = 0;
                ram.Swinging = false;
            }
        }

        public int RamAtWorld(Vector2 world, int team, float radius = 5.5f, bool onlyUncrewed = false)
        {
            float bestD = radius * radius;
            int best = -1;
            for (int i = 0; i < Rams.Count; i++)
            {
                var ram = Rams[i];
                if (!ram.Active || (team >= 0 && ram.Team != team)) continue;
                if (onlyUncrewed && ram.IsCrewed) continue;
                float d = Vector2.SqrMagnitude(new Vector2(ram.Position.x, ram.Position.z) - world);
                if (d <= bestD) { bestD = d; best = ram.Id; }
            }
            return best;
        }

        public int NearestFreeRam(Vector2 world, int team, float maxDist = float.MaxValue)
        {
            float bestD = maxDist < float.MaxValue ? maxDist * maxDist : float.MaxValue;
            int best = -1;
            for (int i = 0; i < Rams.Count; i++)
            {
                var ram = Rams[i];
                if (!ram.Active || ram.Team != team || ram.IsCrewed) continue;
                float d = Vector2.SqrMagnitude(new Vector2(ram.Position.x, ram.Position.z) - world);
                if (d < bestD) { bestD = d; best = ram.Id; }
            }
            return best;
        }

        public bool IsNearBreachedGate(Vector2 pos, float radius = 9f)
        {
            if (Structures == null) return false;
            float r2 = radius * radius;
            for (int i = 0; i < Structures.Count; i++)
            {
                if (!Structures.IsGate(i) || !Structures.IsBreached(i)) continue;
                if (Vector2.SqrMagnitude(Structures.GatePosition(i) - pos) <= r2) return true;
            }
            return false;
        }

        // Any living, non-routing, non-mounted player/AI formation can equip and push a battering ram.
        public bool CanCrewRam(int fid)
        {
            SyncBindings();
            if (Sim == null || Sim.FormationSystem == null || Sim.FormationDefs == null) return false;
            var forms = Sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count || fid >= Sim.FormationDefs.Count) return false;
            if (Sim.AliveCount(fid) <= 0) return false;
            if (Sim.Morale != null && Sim.Morale.IsRouting(fid)) return false;
            if (Sim.FormationDefs[fid] == null) return false;
            return forms[fid].GarrisonStructureId < 0;
        }

        public bool AttachCrew(int fid, int ramId)
        {
            SyncBindings();
            if (Soldiers == null || !CanCrewRam(fid) || ramId < 0 || ramId >= Rams.Count) return false;
            var ram = Rams[ramId];
            var f = Sim.FormationSystem.Formations[fid];
            if (!ram.Active || ram.Team != f.Team) return false;
            if (ram.CrewFormationId >= 0 && ram.CrewFormationId != fid) return false;

            if (f.RamId >= 0 && f.RamId != ramId) DetachCrew(fid);
            ram.CrewFormationId = fid;
            ram.HitCooldown = RamHitInterval * 0.5f; // sync first smash with full visual lunge
            ram.SwingPhase = 0f;
            ram.PathGateId = -1;
            ram.Path = new Vector3[0];
            ram.PathIndex = 0;
            f.RamId = ramId;
            f.PendingRamId = -1;
            f.HasOrder = false;
            f.AttackTargetId = -1;
            f.SiegeGateId = -1;
            f.Path = new Vector3[0];
            f.PathIndex = 0;
            if (Structures != null && (!Structures.IsGate(ram.TargetGateId) || Structures.IsBreached(ram.TargetGateId)))
                ram.TargetGateId = Structures.GateIndexAt(new Vector2(ram.Position.x, ram.Position.z), float.MaxValue);
            PlaceCrewOnRam(fid, ram, snapImmediate: true, dt: GameClock.FIXED_DT);
            return true;
        }

        public void DetachCrew(int fid)
        {
            SyncBindings();
            if (Sim == null || Sim.FormationSystem == null) return;
            var forms = Sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count) return;
            var f = forms[fid];
            int rid = f.RamId;
            f.RamId = -1;
            f.PendingRamId = -1;
            f.Velocity = Vector3.zero;
            if (rid >= 0 && rid < Rams.Count && Rams[rid].CrewFormationId == fid)
            {
                var ram = Rams[rid];
                ram.CrewFormationId = -1;
                ram.Swinging = false;
                var terrain = Sim.Services?.Terrain;
                if (terrain != null)
                {
                    Vector2 back = new Vector2(ram.Position.x - Mathf.Sin(ram.Yaw) * 2.2f,
                        ram.Position.z - Mathf.Cos(ram.Yaw) * 2.2f);
                    back = terrain.NearestPassable(back, 10f, BattleTerrain.AgentClearance);
                    f.Anchor = new Vector3(back.x, terrain.SampleHeight(back), back.y);
                }
            }
        }

        // Compact 4-column pushing formation tucked beside & under the protective ram penthouse,
        // preserving PrevPositions during ticks so soldiers smoothly interpolate and animate walking.
        private void PlaceCrewOnRam(int fid, BatteringRam ram, bool snapImmediate, float dt)
        {
            var f = Sim.FormationSystem.Formations[fid];
            var terrain = Sim.Services?.Terrain;
            Vector3 fwd = new Vector3(Mathf.Sin(ram.Yaw), 0f, Mathf.Cos(ram.Yaw));
            Vector3 right = new Vector3(Mathf.Cos(ram.Yaw), 0f, -Mathf.Sin(ram.Yaw));
            Vector3 anchor = ram.Position - fwd * 1.2f;
            if (snapImmediate)
            {
                f.Anchor = f.PrevAnchor = anchor;
                f.Yaw = f.PrevYaw = ram.Yaw;
            }
            else
            {
                f.Anchor = anchor;
                f.Yaw = ram.Yaw;
            }
            Vector3 ramVel = dt > 0.001f ? (ram.Position - ram.PrevPosition) / dt : Vector3.zero;
            f.Velocity = ramVel;

            float[] cols = { -1.48f, -0.92f, 0.92f, 1.48f };
            int end = Mathf.Min(f.MemberStart + f.MemberCount, Soldiers.Count);
            int idx = 0;
            for (int s = f.MemberStart; s < end; s++)
            {
                if (!Soldiers.IsAlive(s)) continue;
                int col = idx % 4;
                int rank = idx / 4;
                float lat = cols[col];
                float lon = 1.45f - rank * 0.56f;
                Vector3 wp = ram.Position + right * lat + fwd * lon;
                if (terrain != null)
                {
                    Vector2 p2 = new Vector2(wp.x, wp.z);
                    if (terrain.BlockedAt(p2))
                        p2 = terrain.NearestPassable(p2, 2.5f, 0.2f);
                    wp = new Vector3(p2.x, terrain.SampleHeight(p2), p2.y);
                }
                if (snapImmediate)
                {
                    Soldiers.PrevPositions[s] = wp;
                    Soldiers.PrevFacings[s] = ram.Yaw;
                    Soldiers.Velocities[s] = Vector3.zero;
                }
                else
                {
                    Soldiers.Velocities[s] = ramVel;
                }
                Soldiers.Positions[s] = wp;
                Soldiers.Facings[s] = ram.Yaw;
                Soldiers.States[s] = (int)(ram.Swinging ? SoldierState.Fighting
                    : (ramVel.sqrMagnitude > 0.05f ? SoldierState.Moving : SoldierState.Forming));
                idx++;
            }
        }

        public void Tick(float dt)
        {
            SyncBindings();
            if (Soldiers == null || dt <= 0f) return;
            TickWallGarrisons();
            if (!Active) return;
            for (int i = 0; i < _damage.Count; i++) _damage[i] = 0f;

            var formations = Sim.FormationSystem.Formations;
            for (int s = 0; s < Soldiers.Count; s++)
            {
                if (!Soldiers.IsAlive(s)) continue;
                int fid = Soldiers.FormationIds[s];
                if (fid < 0 || fid >= formations.Count) continue;
                int gate = formations[fid].SiegeGateId;
                if (!Structures.IsGate(gate) || Structures.IsBreached(gate)) continue;
                if (GateDistance(s, gate) > AssaultReach) continue;
                float mult = 1f;
                if (fid < Defs.Count && Defs[fid] != null && Defs[fid].WeaponType == WeaponType.Axe)
                    mult = AxeDamageMult;
                if (formations[fid].Layout == Layout.Column) mult *= RamLayoutMult;
                _damage[gate] += DamagePerSoldierPerSecond * mult * dt;
            }

            for (int gate = 0; gate < _damage.Count; gate++)
            {
                float amount = Mathf.Min(_damage[gate], MaxGateDamagePerTick);
                if (amount <= 0f) continue;
                int team = -1;
                for (int fid = 0; fid < formations.Count; fid++)
                    if (formations[fid].SiegeGateId == gate && formations[fid].Team >= 0) { team = formations[fid].Team; break; }
                if (team >= 0 && DefendersAtGate(gate, team) > 0) amount *= DefendedGateMult;
                if (Structures.DamageGate(gate, amount, team))
                    OnGateBreached(gate, formations);
            }

            TickRams(dt);
            TickTowers(dt);
        }

        private void OnGateBreached(int gate, List<FormationData> formations)
        {
            BreachEvents.Add(gate);
            // Clear assault orders for infantry that were hacking this gate.
            for (int fid = 0; fid < formations.Count; fid++)
            {
                FormationData f = formations[fid];
                if (f.SiegeGateId != gate) continue;
                f.SiegeGateId = -1;
                f.HasOrder = false;
                f.Path = new Vector3[0];
                f.PathIndex = 0;
            }
            // Release ALL rams targeting this broken gate so crews can immediately storm through
            // the open breach instead of getting dragged across the city to another gate.
            for (int r = 0; r < Rams.Count; r++)
            {
                var ram = Rams[r];
                if (!ram.Active || ram.TargetGateId != gate) continue;
                ram.Swinging = false;
                ram.TargetGateId = -1;
                if (ram.CrewFormationId >= 0) DetachCrew(ram.CrewFormationId);
            }
        }

        private void TickRams(float dt)
        {
            if (Rams.Count == 0 || Structures == null || Sim == null) return;
            var terrain = Sim.Services?.Terrain;
            var forms = Sim.FormationSystem.Formations;

            // Snapshot previous ram transforms for smooth presentation interpolation.
            for (int i = 0; i < Rams.Count; i++)
            {
                Rams[i].PrevPosition = Rams[i].Position;
                Rams[i].PrevYaw = Rams[i].Yaw;
            }

            // Complete pending ram pickups when infantry reach the ram (and recover if march stalled).
            for (int fid = 0; fid < forms.Count; fid++)
            {
                var f = forms[fid];
                if (f.PendingRamId < 0 || f.RamId >= 0) continue;
                int rid = f.PendingRamId;
                if (rid >= Rams.Count || !Rams[rid].Active || Rams[rid].IsCrewed || !CanCrewRam(fid))
                {
                    f.PendingRamId = -1;
                    continue;
                }
                Vector3 center = Sim.FormationCenter(fid);
                float d = Vector2.Distance(new Vector2(center.x, center.z),
                    new Vector2(Rams[rid].Position.x, Rams[rid].Position.z));
                if (d <= RamPickupReach)
                {
                    AttachCrew(fid, rid);
                }
                else if (!f.HasOrder && f.NavRetryTimer <= 0f)
                {
                    // Stall recovery: re-issue NavQuery march toward the ram so unit never freezes.
                    f.OrderTarget = Rams[rid].Position;
                    f.HasOrder = true;
                    f.PathIndex = 0;
                    f.Path = Sim.NavQuery != null ? Sim.NavQuery.GetPath(f.Anchor, Rams[rid].Position) : new Vector3[0];
                    f.NavRetryTimer = FormationSystem.NavRetryInterval;
                }
            }

            for (int i = 0; i < Rams.Count; i++)
            {
                var ram = Rams[i];
                if (!ram.Active) continue;
                int crewFid = ram.CrewFormationId;
                if (crewFid < 0)
                {
                    ram.Swinging = false;
                    continue;
                }
                if (crewFid >= forms.Count || forms[crewFid].RamId != ram.Id || !CanCrewRam(crewFid))
                {
                    if (crewFid >= 0 && crewFid < forms.Count) DetachCrew(crewFid);
                    else { ram.CrewFormationId = -1; ram.Swinging = false; }
                    continue;
                }

                if (!Structures.IsGate(ram.TargetGateId) || Structures.IsBreached(ram.TargetGateId))
                {
                    ram.TargetGateId = Structures.GateIndexAt(new Vector2(ram.Position.x, ram.Position.z), float.MaxValue);
                    ram.PathGateId = -1;
                    ram.Swinging = false;
                    if (ram.TargetGateId < 0)
                    {
                        DetachCrew(crewFid);
                        continue;
                    }
                }

                Vector2 gp = Structures.GatePosition(ram.TargetGateId);
                Vector2 he = Structures.RectHalfExtents[ram.TargetGateId];
                Vector2 rp = new Vector2(ram.Position.x, ram.Position.z);
                float dx = Mathf.Max(Mathf.Abs(rp.x - gp.x) - he.x, 0f);
                float dz = Mathf.Max(Mathf.Abs(rp.y - gp.y) - he.y, 0f);
                float dist = Mathf.Sqrt(dx * dx + dz * dz);

                if (dist > RamReach)
                {
                    ram.Swinging = false;
                    if (ram.PathRetryTimer > 0f) ram.PathRetryTimer = Mathf.Max(0f, ram.PathRetryTimer - dt);
                    // Build/follow NavQuery path toward passable approach point outside the gate
                    // so rams navigate cleanly around towers/houses and never ghost through walls.
                    if (ram.PathGateId != ram.TargetGateId && ram.PathRetryTimer <= 0f)
                    {
                        ram.PathGateId = ram.TargetGateId;
                        Vector3 approach = GateApproachPoint(ram.TargetGateId, ram.Position);
                        ram.Path = Sim.NavQuery != null ? Sim.NavQuery.GetPath(ram.Position, approach) : new Vector3[0];
                        ram.PathIndex = 0;
                        ram.PathRetryTimer = FormationSystem.NavRetryInterval;
                    }

                    Vector2 steerTarget = gp;
                    while (ram.Path != null && ram.PathIndex < ram.Path.Length)
                    {
                        Vector2 wp = new Vector2(ram.Path[ram.PathIndex].x, ram.Path[ram.PathIndex].z);
                        if (Vector2.SqrMagnitude(wp - rp) < 4.5f) { ram.PathIndex++; continue; }
                        steerTarget = wp;
                        break;
                    }

                    Vector2 toStep = steerTarget - rp;
                    if (toStep.sqrMagnitude > 0.001f)
                    {
                        Vector2 dir = toStep.normalized;
                        ram.Yaw = Mathf.Atan2(dir.x, dir.y);
                        float stepDist = RamSpeed * dt;
                        Vector2 next = rp + dir * stepDist;
                        if (terrain != null && terrain.BlockedAt(next))
                        {
                            Vector2 side = new Vector2(-dir.y, dir.x) * stepDist;
                            if (!terrain.BlockedAt(rp + side)) next = rp + side;
                            else if (!terrain.BlockedAt(rp - side)) next = rp - side;
                            else
                            {
                                // Truly blocked: never ghost through walls; replan on cooldown.
                                next = rp;
                                ram.PathGateId = -1;
                                ram.PathRetryTimer = FormationSystem.NavRetryInterval;
                            }
                        }
                        float moved = Vector2.Distance(rp, next);
                        ram.WheelSpin += moved / 0.46f; // wheel radius ~0.46m
                        float gy = terrain != null ? terrain.SampleHeight(next) : ram.Position.y;
                        ram.Position = new Vector3(next.x, gy, next.y);
                    }
                    PlaceCrewOnRam(crewFid, ram, snapImmediate: false, dt: dt);
                }
                else
                {
                    Vector2 toGate = gp - rp;
                    if (toGate.sqrMagnitude > 0.001f)
                        ram.Yaw = Mathf.Atan2(toGate.x, toGate.y);
                    ram.Swinging = true;
                    // Lock swing angular frequency directly to RamHitInterval so peak forward lunge
                    // (sin = +1) lands at exact impact moment!
                    float omega = (2f * Mathf.PI) / RamHitInterval;
                    ram.SwingPhase += dt * omega;
                    PlaceCrewOnRam(crewFid, ram, snapImmediate: false, dt: dt);
                    ram.HitCooldown -= dt;
                    if (ram.HitCooldown <= 0f)
                    {
                        ram.HitCooldown = RamHitInterval;
                        ram.SwingPhase = Mathf.PI * 0.5f; // snap phase to peak forward strike
                        ram.ImpactCount++;
                        RamImpactCount++;
                        float crewRatio = Mathf.Clamp(Sim.AliveCount(crewFid) / (float)Mathf.Max(1, forms[crewFid].MemberCount), 0.45f, 1f);
                        float dmg = RamDamagePerHit * crewRatio;
                        if (DefendersAtGate(ram.TargetGateId, ram.Team) > 0) dmg *= DefendedGateMult;
                        int hitGate = ram.TargetGateId;
                        if (Structures.DamageGate(hitGate, dmg, ram.Team))
                            OnGateBreached(hitGate, forms);
                    }
                }
            }
        }

        // Keep wall/tower-mounted ranged formations perched cleanly on the rampart/tower deck,
        // and auto-board pending formations once they reach the base of their target structure.
        public void TickWallGarrisons()
        {
            if (Structures == null || Sim == null || Sim.FormationSystem == null) return;
            var forms = Sim.FormationSystem.Formations;
            for (int fid = 0; fid < forms.Count; fid++)
            {
                var f = forms[fid];
                int aliveCount = Sim.AliveCount(fid);
                if (aliveCount <= 0)
                {
                    if (f.GarrisonStructureId >= 0)
                    {
                        if (f.GarrisonStructureId < Structures.GarrisonOwner.Count
                            && Structures.GarrisonOwner[f.GarrisonStructureId] == fid)
                            Structures.GarrisonOwner[f.GarrisonStructureId] = -1;
                        f.GarrisonStructureId = -1;
                    }
                    f.PendingGarrisonId = -1;
                    continue;
                }

                // Board pending wall/tower once formation reaches its base (recover if stalled).
                if (f.PendingGarrisonId >= 0 && f.GarrisonStructureId < 0)
                {
                    int sid = f.PendingGarrisonId;
                    if (!Structures.IsMountable(sid) || (Structures.GarrisonOwner[sid] >= 0 && Structures.GarrisonOwner[sid] != fid))
                    {
                        f.PendingGarrisonId = -1;
                    }
                    else
                    {
                        Vector3 center = Sim.FormationCenter(fid);
                        Vector2 sp = Structures.Positions[sid];
                        Vector2 he = Structures.RectHalfExtents[sid];
                        float dx = Mathf.Max(Mathf.Abs(center.x - sp.x) - he.x, 0f);
                        float dz = Mathf.Max(Mathf.Abs(center.z - sp.y) - he.y, 0f);
                        if (Mathf.Sqrt(dx * dx + dz * dz) <= MountReach)
                            MountFormationNow(fid, sid);
                        else if (!f.HasOrder && f.NavRetryTimer <= 0f)
                        {
                            Vector2 board = Structures.SafeDismountPoint(sid, new Vector2(f.Anchor.x, f.Anchor.z));
                            float by = Sim.Services?.Terrain != null ? Sim.Services.Terrain.SampleHeight(board) : 0f;
                            f.OrderTarget = new Vector3(board.x, by, board.y);
                            f.HasOrder = true;
                            f.PathIndex = 0;
                            f.Path = Sim.NavQuery != null ? Sim.NavQuery.GetPath(f.Anchor, f.OrderTarget) : new Vector3[0];
                            f.NavRetryTimer = FormationSystem.NavRetryInterval;
                        }
                    }
                }

                if (f.GarrisonStructureId < 0) continue;
                PlaceFormationOnStructure(fid, f.GarrisonStructureId, snapImmediate: false);
            }
        }

        public bool MountFormationNow(int fid, int structureId)
        {
            SyncBindings();
            if (Structures == null || Sim == null || Soldiers == null || !Structures.IsMountable(structureId)) return false;
            var forms = Sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count) return false;
            int owner = Structures.GarrisonOwner[structureId];
            if (owner >= 0 && owner != fid) return false;
            var f = forms[fid];
            if (f.GarrisonStructureId >= 0 && f.GarrisonStructureId != structureId
                && Structures.GarrisonOwner[f.GarrisonStructureId] == fid)
                Structures.GarrisonOwner[f.GarrisonStructureId] = -1;
            f.GarrisonStructureId = structureId;
            f.PendingGarrisonId = -1;
            f.HasOrder = false;
            f.AttackTargetId = -1;
            f.SiegeGateId = -1;
            f.Path = new Vector3[0];
            f.PathIndex = 0;
            Structures.GarrisonOwner[structureId] = fid;
            PlaceFormationOnStructure(fid, structureId, snapImmediate: true);
            return true;
        }

        public void DismountFormation(int fid, Vector2 towards)
        {
            SyncBindings();
            if (Structures == null || Sim == null || Soldiers == null) return;
            var forms = Sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count) return;
            var f = forms[fid];
            int sid = f.GarrisonStructureId;
            f.GarrisonStructureId = -1;
            f.PendingGarrisonId = -1;
            if (sid < 0 || sid >= Structures.Count) return;
            if (Structures.GarrisonOwner[sid] == fid) Structures.GarrisonOwner[sid] = -1;

            Vector2 safe = Structures.SafeDismountPoint(sid, towards);
            float gy = Sim.Services?.Terrain != null ? Sim.Services.Terrain.SampleHeight(safe) : 0f;
            f.Anchor = f.PrevAnchor = new Vector3(safe.x, gy, safe.y);
            int end = Mathf.Min(f.MemberStart + f.MemberCount, Soldiers.Count);
            int slot = 0;
            for (int s = f.MemberStart; s < end; s++)
            {
                if (!Soldiers.IsAlive(s)) continue;
                int col = slot % 6;
                int row = slot / 6;
                Vector2 p = safe + new Vector2((col - 2.5f) * 1.1f, (row - 1f) * 1.1f);
                float sy = Sim.Services?.Terrain != null ? Sim.Services.Terrain.SampleHeight(p) : gy;
                var wp = new Vector3(p.x, sy, p.y);
                Soldiers.Positions[s] = wp;
                Soldiers.PrevPositions[s] = wp;
                Soldiers.Velocities[s] = Vector3.zero;
                Soldiers.States[s] = (int)SoldierState.Forming;
                slot++;
            }
        }

        private void PlaceFormationOnStructure(int fid, int sid, bool snapImmediate)
        {
            var f = Sim.FormationSystem.Formations[fid];
            Vector3 top = Structures.GarrisonTopCenter(sid);
            Vector2 he = Structures.RectHalfExtents[sid];
            bool tower = Structures.IsTower(sid);
            bool alongX = he.x >= he.y;

            // Default facing outward away from city/fort centre (0,0), BUT dynamically track the
            // nearest living enemy within weapon reach (including enemies inside the city!) so
            // wall-mounted archers can turn inward and fire down on breachers.
            float yaw = Mathf.Atan2(top.x, top.z);
            float range = fid < Defs.Count && Defs[fid] != null && Defs[fid].WeaponRange > 5f ? Defs[fid].WeaponRange * 1.15f : 55f;
            float bestD2 = range * range;
            var allForms = Sim.FormationSystem.Formations;
            for (int e = 0; e < allForms.Count; e++)
            {
                if (allForms[e].Team == f.Team || Sim.AliveCount(e) <= 0) continue;
                Vector3 ec = Sim.FormationCenter(e);
                float d2 = (ec.x - top.x) * (ec.x - top.x) + (ec.z - top.z) * (ec.z - top.z);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    yaw = Mathf.Atan2(ec.x - top.x, ec.z - top.z);
                }
            }

            f.Anchor = f.PrevAnchor = top;
            f.Yaw = f.PrevYaw = yaw;
            f.Velocity = Vector3.zero;

            int end = Mathf.Min(f.MemberStart + f.MemberCount, Soldiers.Count);
            int alive = Sim.AliveCount(fid);
            int idx = 0;
            for (int s = f.MemberStart; s < end; s++)
            {
                if (!Soldiers.IsAlive(s)) continue;
                Vector3 pos;
                if (tower)
                {
                    int cols = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(alive)));
                    int c = idx % cols;
                    int r = idx / cols;
                    float rx = Mathf.Max(0.8f, he.x * 0.72f);
                    float rz = Mathf.Max(0.8f, he.y * 0.72f);
                    float ox = cols > 1 ? Mathf.Lerp(-rx, rx, c / (float)(cols - 1)) : 0f;
                    int rows = Mathf.Max(1, Mathf.CeilToInt(alive / (float)cols));
                    float oz = rows > 1 ? Mathf.Lerp(-rz, rz, r / (float)(rows - 1)) : 0f;
                    pos = new Vector3(top.x + ox, top.y, top.z + oz);
                }
                else
                {
                    float span = Mathf.Max(1.2f, (alongX ? he.x : he.y) * 0.88f);
                    int rows = alive > 10 ? 2 : 1;
                    int perRow = Mathf.CeilToInt(alive / (float)rows);
                    int c = idx % perRow;
                    int r = idx / perRow;
                    float u = perRow > 1 ? Mathf.Lerp(-span, span, c / (float)(perRow - 1)) : 0f;
                    float v = rows > 1 ? (r == 0 ? -0.35f : 0.35f) : 0f;
                    pos = alongX
                        ? new Vector3(top.x + u, top.y, top.z + v)
                        : new Vector3(top.x + v, top.y, top.z + u);
                }
                Soldiers.Positions[s] = pos;
                if (snapImmediate)
                {
                    Soldiers.PrevPositions[s] = pos;
                    Soldiers.PrevFacings[s] = yaw;
                }
                Soldiers.Velocities[s] = Vector3.zero;
                Soldiers.Facings[s] = yaw;
                Soldiers.States[s] = (int)SoldierState.Forming;
                idx++;
            }
        }

        // Wall towers loose volleys at soldiers assaulting gates OR pushing battering rams nearby.
        void TickTowers(float dt)
        {
            if (Sim == null || Sim.Combat == null || _towerCooldown.Length < Structures.Count) return;
            var formations = Sim.FormationSystem.Formations;
            for (int ti = 0; ti < Structures.Count; ti++)
            {
                _towerCooldown[ti] = Mathf.Max(0f, _towerCooldown[ti] - dt);
                if (Structures.Kinds[ti] != (int)BattlefieldDefinition.Structure.StructureKind.Tower) continue;
                if (_towerCooldown[ti] > 0f) continue;
                Vector2 tp = Structures.Positions[ti];
                int best = -1;
                float bestD = TowerRange * TowerRange;
                for (int s = 0; s < Soldiers.Count; s++)
                {
                    if (!Soldiers.IsAlive(s)) continue;
                    int fid = Soldiers.FormationIds[s];
                    if (fid < 0 || fid >= formations.Count) continue;
                    var f = formations[fid];
                    bool assaultingGate = Structures.IsGate(f.SiegeGateId) && !Structures.IsBreached(f.SiegeGateId);
                    bool crewingRam = f.RamId >= 0;
                    if (!assaultingGate && !crewingRam) continue;
                    Vector3 p = Soldiers.Positions[s];
                    float dx = p.x - tp.x, dz = p.z - tp.y;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < bestD) { bestD = d2; best = s; }
                }
                if (best < 0) continue;
                int bfid = Soldiers.FormationIds[best];
                Layout layout = bfid >= 0 && bfid < formations.Count ? formations[bfid].Layout : Layout.Line;
                bool underRamRoof = bfid >= 0 && bfid < formations.Count && formations[bfid].RamId >= 0;
                Vector3 pos = Soldiers.Positions[best];
                float dmg = TowerVolleyDamage * FormationTactics.MissileDamageMult(layout)
                    * Structures.CoverFactorAt(new Vector2(pos.x, pos.z))
                    * (underRamRoof ? RamPenthouseCoverMult : 1f);
                Sim.Combat.DamageSoldier(best, dmg, new Vector3(tp.x, Structures.Heights[ti], tp.y), -1);
                if (TowerVolleys.Count >= 16) TowerVolleys.RemoveAt(0);
                TowerVolleys.Add(new Vector3(tp.x, Structures.Heights[ti], tp.y));
                _towerCooldown[ti] = TowerVolleyInterval;
            }
        }

        int DefendersAtGate(int gate, int attackerTeam)
        {
            int n = 0;
            Vector2 p = Structures.GatePosition(gate);
            for (int s = 0; s < Soldiers.Count; s++)
            {
                if (!Soldiers.IsAlive(s)) continue;
                int fid = Soldiers.FormationIds[s];
                if (fid < 0 || fid >= Sim.FormationSystem.Formations.Count) continue;
                if (Sim.FormationSystem.Formations[fid].Team == attackerTeam) continue;
                Vector3 sp = Soldiers.Positions[s];
                float dx = sp.x - p.x, dz = sp.z - p.y;
                if (dx * dx + dz * dz <= DefenderStiffenRadius * DefenderStiffenRadius) n++;
            }
            return n;
        }

        private float GateDistance(int soldier, int gate)
        {
            Vector2 p = Structures.GatePosition(gate);
            Vector2 he = Structures.RectHalfExtents[gate];
            Vector3 pos = Soldiers.Positions[soldier];
            float dx = Mathf.Max(Mathf.Abs(pos.x - p.x) - he.x, 0f);
            float dz = Mathf.Max(Mathf.Abs(pos.z - p.y) - he.y, 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public int BreachedBy(int gate)
            => Structures != null && Structures.IsGate(gate) ? Structures.GateBreachedBy[gate] : -1;

        public float GateHealthFraction(int gate)
        {
            if (Structures == null || !Structures.IsGate(gate)) return 0f;
            float max = Structures.GateMaxHealth[gate];
            return max > 0f ? Mathf.Clamp01(Structures.GateHealth[gate] / max) : 0f;
        }

        // 0 = intact, 1 = battered (< 2/3), 2 = critical (< 1/3), 3 = breached.
        public int GateStage(int gate)
        {
            if (Structures == null || !Structures.IsGate(gate)) return 0;
            if (Structures.IsBreached(gate)) return 3;
            float frac = GateHealthFraction(gate);
            return frac < 1f / 3f ? 2 : frac < 2f / 3f ? 1 : 0;
        }
    }
}
