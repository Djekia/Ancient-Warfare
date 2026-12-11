using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // City siege: gate integrity and breach bookkeeping. Pure sim data — no scene objects, no
    // RNG, so the 20 Hz deterministic tick and the existing combat/projectile streams are
    // untouched. A formation ordered to attack a gate drains its integrity while its soldiers
    // are within AssaultReach of the gate footprint; at zero the store clears the blocked cells
    // and the gate becomes a real opening in the wall ring.
    public sealed class SiegeSystem
    {
        public const float AssaultReach = 3.2f;
        public const float DamagePerSoldierPerSecond = 2.6f;
        public const float AxeDamageMult = 1.35f;
        public const float RamLayoutMult = 1.6f;
        public const float MaxGateDamagePerTick = 45f;
        // Depth: towers punish assaulting soldiers, a defended gate resists.
        public const float TowerRange = 22f;
        public const float TowerVolleyDamage = 14f;
        public const float TowerVolleyInterval = 2.5f;
        public const float DefenderStiffenRadius = 8f;
        public const float DefendedGateMult = 0.6f;
        // Battering ram constants (max 2 rams per attacking army, equippable by 1 infantry unit).
        public const float RamSpeed = 3.2f;
        public const float RamReach = 3.6f;
        public const float RamPickupReach = 7.0f;
        public const float RamDamagePerHit = 40f;
        public const float RamHitInterval = 1.7f;
        public const float MountReach = 7.5f;

        public sealed class BatteringRam
        {
            public int Id;
            public int Team;
            public int CrewFormationId = -1;
            public int TargetGateId = -1;
            public Vector3 Position;
            public float Yaw;
            public float SwingPhase;
            public float HitCooldown;
            public bool Active = true;
            public bool Swinging;
            public bool IsCrewed => CrewFormationId >= 0;
        }

        public BattleSimulation Sim;
        public StructureStore Structures;
        public SoldierStore Soldiers;
        public List<UnitDefinition> Defs;

        // Structure indices breached since Setup; presentation reads this to drop gate meshes.
        public readonly List<int> BreachEvents = new List<int>();
        public readonly List<BatteringRam> Rams = new List<BatteringRam>(2);
        public int RamImpactCount;

        private readonly List<float> _damage = new List<float>();
        private float[] _towerCooldown = new float[0];
        // Visual feed: tower volley origins for the presentation layer.
        public readonly List<Vector3> TowerVolleys = new List<Vector3>(16);

        public bool Active => Structures != null && Structures.GateCount > 0;
        public bool AnyBreach => Structures != null && Structures.AnyBreach;
        public int BreachedCount => Structures != null ? Structures.BreachedCount : 0;

        public void Setup(BattleSimulation sim)
        {
            Sim = sim;
            Structures = sim != null && sim.Services != null ? sim.Services.Structures : null;
            Soldiers = sim != null ? sim.Soldiers : null;
            Defs = sim != null ? sim.FormationDefs : null;
            BreachEvents.Clear();
            TowerVolleys.Clear();
            Rams.Clear();
            RamImpactCount = 0;
            _damage.Clear();
            if (Structures == null) return;
            for (int i = 0; i < Structures.Count; i++) _damage.Add(0f);
            _towerCooldown = new float[Structures.Count];
        }

        // Spawn up to 2 battering rams for the besieging army outside the walls, aimed at intact gates.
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
                int gate = gates[r % gates.Count];
                Vector2 gp = Structures.GatePosition(gate);
                Vector2 dir = (gp - attackerZone);
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
                dir.Normalize();
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float lateral = clamped == 2 ? (r == 0 ? -5.5f : 5.5f) : 0f;
                Vector2 spawn = attackerZone + dir * 16f + perp * lateral;
                if (Sim?.Services?.Terrain != null)
                    spawn = Sim.Services.Terrain.NearestPassable(spawn, 20f, 1.5f);
                float gy = Sim?.Services?.Terrain != null ? Sim.Services.Terrain.SampleHeight(spawn) : 0f;
                Rams.Add(new BatteringRam
                {
                    Id = r,
                    Team = attackerTeam,
                    TargetGateId = gate,
                    Position = new Vector3(spawn.x, gy, spawn.y),
                    Yaw = Mathf.Atan2(gp.x - spawn.x, gp.y - spawn.y),
                    Active = true,
                });
            }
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
            if (best != null) best.TargetGateId = gateId;
        }

        public int RamAtWorld(Vector2 world, int team, float radius = 5.5f)
        {
            float bestD = radius * radius;
            int best = -1;
            for (int i = 0; i < Rams.Count; i++)
            {
                var ram = Rams[i];
                if (!ram.Active || (team >= 0 && ram.Team != team)) continue;
                float d = Vector2.SqrMagnitude(new Vector2(ram.Position.x, ram.Position.z) - world);
                if (d <= bestD) { bestD = d; best = ram.Id; }
            }
            return best;
        }

        public int NearestFreeRam(Vector2 world, int team)
        {
            float bestD = float.MaxValue;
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

        public bool CanCrewRam(int fid)
        {
            if (Sim == null || Sim.FormationSystem == null || Sim.FormationDefs == null) return false;
            var forms = Sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count || fid >= Sim.FormationDefs.Count) return false;
            if (Sim.AliveCount(fid) <= 0) return false;
            if (Sim.Morale != null && Sim.Morale.IsRouting(fid)) return false;
            var def = Sim.FormationDefs[fid];
            if (def == null || def.IsGeneral || def.UnitClass != UnitClass.Infantry) return false;
            return forms[fid].GarrisonStructureId < 0;
        }

        public bool AttachCrew(int fid, int ramId)
        {
            if (!CanCrewRam(fid) || ramId < 0 || ramId >= Rams.Count) return false;
            var ram = Rams[ramId];
            var f = Sim.FormationSystem.Formations[fid];
            if (!ram.Active || ram.Team != f.Team) return false;
            if (ram.CrewFormationId >= 0 && ram.CrewFormationId != fid) return false;

            if (f.RamId >= 0 && f.RamId != ramId) DetachCrew(fid);
            ram.CrewFormationId = fid;
            f.RamId = ramId;
            f.PendingRamId = -1;
            f.HasOrder = false;
            f.AttackTargetId = -1;
            f.SiegeGateId = -1;
            f.Path = new Vector3[0];
            f.PathIndex = 0;
            if (Structures != null && (!Structures.IsGate(ram.TargetGateId) || Structures.IsBreached(ram.TargetGateId)))
                ram.TargetGateId = Structures.GateIndexAt(new Vector2(ram.Position.x, ram.Position.z), float.MaxValue);
            PlaceCrewOnRam(fid, ram);
            return true;
        }

        public void DetachCrew(int fid)
        {
            if (Sim == null || Sim.FormationSystem == null) return;
            var forms = Sim.FormationSystem.Formations;
            if (fid < 0 || fid >= forms.Count) return;
            var f = forms[fid];
            int rid = f.RamId;
            f.RamId = -1;
            f.PendingRamId = -1;
            if (rid >= 0 && rid < Rams.Count && Rams[rid].CrewFormationId == fid)
            {
                Rams[rid].CrewFormationId = -1;
                Rams[rid].Swinging = false;
            }
        }

        private void PlaceCrewOnRam(int fid, BatteringRam ram)
        {
            var f = Sim.FormationSystem.Formations[fid];
            var terrain = Sim.Services?.Terrain;
            Vector3 fwd = new Vector3(Mathf.Sin(ram.Yaw), 0f, Mathf.Cos(ram.Yaw));
            Vector3 right = new Vector3(Mathf.Cos(ram.Yaw), 0f, -Mathf.Sin(ram.Yaw));
            f.Anchor = f.PrevAnchor = ram.Position - fwd * 1.4f;
            f.Yaw = f.PrevYaw = ram.Yaw;
            f.Velocity = Vector3.zero;

            int end = Mathf.Min(f.MemberStart + f.MemberCount, Soldiers.Count);
            int idx = 0;
            for (int s = f.MemberStart; s < end; s++)
            {
                if (!Soldiers.IsAlive(s)) continue;
                int side = (idx % 2 == 0) ? -1 : 1;
                int rank = idx / 2;
                float lat = side * (1.25f + (rank % 2) * 0.55f);
                float lon = 1.6f - (rank * 0.55f);
                Vector3 wp = ram.Position + right * lat + fwd * lon;
                if (terrain != null) wp.y = terrain.SampleHeight(new Vector2(wp.x, wp.z));
                Soldiers.Positions[s] = wp;
                Soldiers.PrevPositions[s] = wp;
                Soldiers.Velocities[s] = Vector3.zero;
                Soldiers.Facings[s] = ram.Yaw;
                Soldiers.PrevFacings[s] = ram.Yaw;
                Soldiers.States[s] = (int)(ram.Swinging ? SoldierState.Fighting : SoldierState.Moving);
                idx++;
            }
        }

        public void Tick(float dt)
        {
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
                // A formed column works as a ram crew: concentrated effort on one point.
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
                // Defenders at the gate brace it: men on the inside slow the work.
                if (team >= 0 && DefendersAtGate(gate, team) > 0) amount *= DefendedGateMult;
                if (Structures.DamageGate(gate, amount, team))
                {
                    BreachEvents.Add(gate);
                    // An opened gate no longer needs assault orders; let those formations
                    // fall back to their normal formation/order behaviour on the next tick.
                    for (int fid = 0; fid < formations.Count; fid++)
                    {
                        FormationData f = formations[fid];
                        if (f.SiegeGateId != gate) continue;
                        f.SiegeGateId = -1;
                        f.HasOrder = false;
                        f.Path = new Vector3[0];
                        f.PathIndex = 0;
                    }
                }
            }

            TickRams(dt);
            TickTowers(dt);
        }

        // Equippable battering rams: infantry crews pick up rams, push them to intact gates,
        // smash the doors open, and automatically release the ram once the entrance breaks.
        private void TickRams(float dt)
        {
            if (Rams.Count == 0 || Structures == null || Sim == null) return;
            var terrain = Sim.Services?.Terrain;
            var forms = Sim.FormationSystem.Formations;

            // Complete pending ram pickups when infantry reach the ram.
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
                    AttachCrew(fid, rid);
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

                Vector2 toGate = gp - rp;
                if (toGate.sqrMagnitude > 0.001f)
                    ram.Yaw = Mathf.Atan2(toGate.x, toGate.y);

                if (dist > RamReach)
                {
                    ram.Swinging = false;
                    Vector2 step = toGate.normalized * (RamSpeed * dt);
                    Vector2 next = rp + step;
                    if (terrain != null && terrain.BlockedAt(next))
                    {
                        Vector2 side = new Vector2(-toGate.y, toGate.x).normalized * (RamSpeed * dt);
                        if (!terrain.BlockedAt(rp + side)) next = rp + side;
                        else if (!terrain.BlockedAt(rp - side)) next = rp - side;
                    }
                    float gy = terrain != null ? terrain.SampleHeight(next) : ram.Position.y;
                    ram.Position = new Vector3(next.x, gy, next.y);
                    PlaceCrewOnRam(crewFid, ram);
                }
                else
                {
                    ram.Swinging = true;
                    ram.SwingPhase += dt * 3.8f;
                    PlaceCrewOnRam(crewFid, ram);
                    ram.HitCooldown -= dt;
                    if (ram.HitCooldown <= 0f)
                    {
                        ram.HitCooldown = RamHitInterval;
                        RamImpactCount++;
                        float crewRatio = Mathf.Clamp(Sim.AliveCount(crewFid) / (float)Mathf.Max(1, forms[crewFid].MemberCount), 0.4f, 1f);
                        float dmg = RamDamagePerHit * crewRatio;
                        if (DefendersAtGate(ram.TargetGateId, ram.Team) > 0) dmg *= DefendedGateMult;
                        int hitGate = ram.TargetGateId;
                        if (Structures.DamageGate(hitGate, dmg, ram.Team))
                        {
                            BreachEvents.Add(hitGate);
                            // Gate broke: release ram crew and clear assault orders so units can enter the city.
                            DetachCrew(crewFid);
                            for (int fid = 0; fid < forms.Count; fid++)
                            {
                                if (forms[fid].SiegeGateId != hitGate) continue;
                                forms[fid].SiegeGateId = -1;
                                forms[fid].HasOrder = false;
                                forms[fid].Path = new Vector3[0];
                                forms[fid].PathIndex = 0;
                            }
                        }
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

                // Board pending wall/tower once formation reaches its base.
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
                    }
                }

                if (f.GarrisonStructureId < 0) continue;
                PlaceFormationOnStructure(fid, f.GarrisonStructureId);
            }
        }

        public bool MountFormationNow(int fid, int structureId)
        {
            if (Structures == null || Sim == null || !Structures.IsMountable(structureId)) return false;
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
            PlaceFormationOnStructure(fid, structureId);
            return true;
        }

        public void DismountFormation(int fid, Vector2 towards)
        {
            if (Structures == null || Sim == null) return;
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

        private void PlaceFormationOnStructure(int fid, int sid)
        {
            var f = Sim.FormationSystem.Formations[fid];
            Vector3 top = Structures.GarrisonTopCenter(sid);
            Vector2 he = Structures.RectHalfExtents[sid];
            bool tower = Structures.IsTower(sid);
            bool alongX = he.x >= he.y;

            // Face outward away from city/fort centre (0,0), or toward nearest enemy if present.
            float yaw = Mathf.Atan2(top.x, top.z);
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
                Soldiers.PrevPositions[s] = pos;
                Soldiers.Velocities[s] = Vector3.zero;
                Soldiers.Facings[s] = yaw;
                Soldiers.PrevFacings[s] = yaw;
                Soldiers.States[s] = (int)SoldierState.Forming;
                idx++;
            }
        }

        // Wall towers loose a volley at the nearest soldier assaulting a gate in their shadow.
        // Deterministic: soldier index order, strict improvement on distance, fixed cooldown.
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
                    int gate = formations[fid].SiegeGateId;
                    if (!Structures.IsGate(gate) || Structures.IsBreached(gate)) continue;
                    Vector3 p = Soldiers.Positions[s];
                    float dx = p.x - tp.x, dz = p.z - tp.y;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < bestD) { bestD = d2; best = s; }
                }
                if (best < 0) continue;
                int bfid = Soldiers.FormationIds[best];
                Layout layout = bfid >= 0 && bfid < formations.Count ? formations[bfid].Layout : Layout.Line;
                Vector3 pos = Soldiers.Positions[best];
                float dmg = TowerVolleyDamage * FormationTactics.MissileDamageMult(layout)
                    * Structures.CoverFactorAt(new Vector2(pos.x, pos.z));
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

        // Distance from a soldier to the gate's rectangular footprint (0 when inside it).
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
