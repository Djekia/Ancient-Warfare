using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // One formation spawn request. Mirrors the Godot setup spec dictionary.
    public class FormationSpec
    {
        public Vector3 Anchor;
        public float Yaw = 0f;
        public int Files; // zero uses the unit definition preference
        public int Team = -1;
        public Color Color = Color.white;
        public UnitDefinition Def = null;
        public string UnitName = "";
    }

    public struct LiveBounds
    {
        public Vector3 Center;
        public float Radius;
        public int Alive;
    }

    // Authoritative battle data + tick orchestration.
    // Tick order: snapshot_previous -> apply_orders -> formations -> spatial -> steering ->
    // combat -> projectiles -> morale -> fatigue -> weather. Ported from battle_simulation.gd.
    public class BattleSimulation
    {
        public SimServices Services;
        public SoldierStore Soldiers;
        public FormationSystem FormationSystem;
        public Steering Steering;
        public SpatialHashGrid Spatial;
        public CombatSystem Combat;
        public ProjectileSystem Projectiles;
        public MoraleSystem Morale;
        public FatigueSystem Fatigue;
        public SiegeSystem Siege;
        public UnitDefinition UnitDef;
        public List<UnitDefinition> FormationDefs = new List<UnitDefinition>();
        public NavQuery NavQuery = null;
        public float RenderAlpha = 0f;

        // v1.9: one automatic fall-back per skirmisher formation after its last shot.
        public bool[] SkirmishWithdrawn = System.Array.Empty<bool>();

        private readonly List<Order> _pendingOrders = new List<Order>();

        private class Order
        {
            public string Type;
            public int Id;
            public Vector3 Target;
            public bool HasYaw;
            public float Yaw;
            public int TargetId = -1;
            public int GateId = -1;
            public float Delta;
            public int Layout;
            public int Files;
            public Vector3 Point;
        }

        public void Setup(UnitDefinition def, FormationSpec[] specs, BattleTerrain terrain = null)
        {
            UnitDef = def;
            if (Services == null) Services = new SimServices();
            if (terrain != null) Services.Terrain = terrain;
            Soldiers = new SoldierStore();
            FormationDefs = new List<UnitDefinition>();
            FormationSystem = new FormationSystem();
            Spatial = new SpatialHashGrid(2f);
            Steering = new Steering();

            foreach (var spec in specs)
            {
                UnitDefinition specDef = spec.Def != null ? spec.Def : UnitDef;
                if (specDef == null) specDef = UnitDef;
                int files = spec.Files > 0 ? spec.Files : specDef.Files;
                var f = new FormationData
                {
                    Id = FormationSystem.Formations.Count,
                    Anchor = spec.Anchor,
                    Yaw = spec.Yaw,
                    Team = spec.Team,
                    Files = files,
                    BaseFiles = files,
                    Spacing = specDef.Spacing,
                    Speed = specDef.Speed,
                    Color = spec.Color,
                    Offsets = FormationLayout.Line(specDef.UnitSize, files, specDef.Spacing),
                    MemberStart = Soldiers.Count,
                    MemberCount = specDef.UnitSize,
                    Experience = specDef.Experience,
                    Rank = Veterancy.RankFor(specDef.Experience),
                };
                FormationSystem.Formations.Add(f);
                FormationDefs.Add(specDef);
                for (int s = 0; s < specDef.UnitSize; s++)
                {
                    Vector3 ws = f.WorldSlot(s);
                    ws.y = Services.Terrain.SampleHeight(new Vector2(ws.x, ws.z));
                    int soldier = Soldiers.Spawn(f.Id, s, ws, specDef.Health, specDef.Morale);
                    // UnitDefinition.Fatigue is the unit's starting stamina (100 = fresh).
                    Soldiers.Fatigue[soldier] = Mathf.Clamp(specDef.Fatigue, 0f, FatigueSystem.FatigueMax);
                    // Spawn with the formation's facing (and the matching previous facing), so a
                    // frozen deployment clock cannot render the stale default heading.
                    Soldiers.Facings[soldier] = spec.Yaw;
                    Soldiers.PrevFacings[soldier] = spec.Yaw;
                }
            }

            UnitDefinition[] defs = FormationDefs.ToArray();
            FormationSystem.Setup(Soldiers, Services.Terrain);
            FormationSystem.ServicesEffects = Services.Effects;
            Steering.Setup(Soldiers, FormationSystem, Spatial, Services.Terrain);
            Steering.ServicesEffects = Services.Effects;
            Steering.ServicesWeather = Services.Weather;
            Combat = new CombatSystem();
            Combat.Setup(Soldiers, FormationSystem, Spatial, defs, Services.Terrain);
            Combat.servicesEffects = Services.Effects;
            Combat.servicesWeather = Services.Weather;
            Steering.Combat = Combat;
            Morale = new MoraleSystem();
            Morale.Setup(Soldiers, FormationSystem, Spatial, defs, Combat);
            Morale.terrain = Services.Terrain;
            Morale.servicesEffects = Services.Effects;
            Morale.servicesWeather = Services.Weather;
            Steering.Morale = Morale;
            Projectiles = new ProjectileSystem();
            Projectiles.Setup(Soldiers, FormationSystem, Spatial, defs, Combat, Morale, Services.Terrain);
            Projectiles.servicesEffects = Services.Effects;
            Projectiles.servicesWeather = Services.Weather;
            Projectiles.servicesStructures = Services.Structures;
            Steering.Projectiles = Projectiles;
            Combat.Projectiles = Projectiles;
            Fatigue = new FatigueSystem();
            Fatigue.Setup(Soldiers, FormationSystem, defs);
            Fatigue.servicesEffects = Services.Effects;
            Fatigue.servicesWeather = Services.Weather;
            SkirmishWithdrawn = new bool[FormationSystem.Formations.Count];
            if (Siege != null) Siege.Setup(this);
            FormationSystem.Tick(0f);
        }

        public void SetupDefault()
        {
            Setup(new UnitDefinition(), new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Yaw = 0f, Color = new Color(0.85f, 0.25f, 0.25f) },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Yaw = 0f, Color = new Color(0.25f, 0.45f, 0.85f) },
            });
        }

        // Build anchor navigation from the terrain. Optional: without it, moves are straight-line.
        public void EnableNavigation()
        {
            NavQuery = new NavQuery(Services.Terrain);
            if (FormationSystem != null) FormationSystem.NavQuery = NavQuery;
            if (Morale != null) { Morale.terrain = Services.Terrain; Morale.navQuery = NavQuery; }
        }

        // Bind a battlefield bundle (TerrainEffects + StructureStore + WeatherSystem). Safe to call
        // before or after Setup(); re-injects effect hooks into already-built systems either way.
        public void SetupBattlefield(BattlefieldDefinition def)
        {
            if (Services == null) Services = new SimServices();
            BattlefieldBundle bundle = BattlefieldBuilder.Build(def);
            Services.Terrain = bundle.Terrain;
            Services.Effects = bundle.Effects;
            Services.Structures = bundle.Structures;
            Services.Weather = bundle.Weather;
            if (Siege == null) Siege = new SiegeSystem();
            Siege.Setup(this);
            // SetupBattlefield is also legal before Setup(), when there is no formation system yet.
            if (FormationSystem != null)
            {
                if (SkirmishWithdrawn.Length != FormationSystem.Formations.Count)
                    SkirmishWithdrawn = new bool[FormationSystem.Formations.Count];
                else System.Array.Clear(SkirmishWithdrawn, 0, SkirmishWithdrawn.Length);
            }

            if (Steering != null) { Steering.Terrain = bundle.Terrain; Steering.ServicesEffects = bundle.Effects; }
            if (Combat != null) { Combat.terrain = bundle.Terrain; Combat.servicesEffects = bundle.Effects; Combat.servicesWeather = bundle.Weather; }
            if (Steering != null) { Steering.ServicesEffects = bundle.Effects; Steering.ServicesWeather = bundle.Weather; }
            if (Morale != null) { Morale.servicesEffects = bundle.Effects; Morale.servicesWeather = bundle.Weather; }
            if (Projectiles != null)
            {
                Projectiles.servicesEffects = bundle.Effects;
                Projectiles.servicesWeather = bundle.Weather;
                Projectiles.servicesStructures = bundle.Structures;
                Projectiles.terrain = bundle.Terrain;
            }
            if (Fatigue != null)
            {
                Fatigue.servicesEffects = bundle.Effects;
                Fatigue.servicesWeather = bundle.Weather;
            }
            if (FormationSystem != null) { FormationSystem.Terrain = bundle.Terrain; FormationSystem.ServicesEffects = bundle.Effects; }

            // The heightfield changed under already-spawned soldiers: re-snap them now.
            if (Soldiers != null)
            {
                for (int i = 0; i < Soldiers.Count; i++)
                {
                    Vector3 p = Soldiers.Positions[i];
                    p.y = bundle.Terrain.SampleHeight(new Vector2(p.x, p.z));
                    Soldiers.Positions[i] = p;
                    Vector3 pp = Soldiers.PrevPositions[i];
                    pp.y = p.y;
                    Soldiers.PrevPositions[i] = pp;
                }
            }
            if (FormationSystem != null && Soldiers != null) FormationSystem.Tick(0f);
            if (NavQuery != null)
            {
                NavQuery = new NavQuery(bundle.Terrain);
                FormationSystem.NavQuery = NavQuery;
                if (Morale != null) { Morale.terrain = bundle.Terrain; Morale.navQuery = NavQuery; }
            }
        }

        public void SetupBattlefieldPreset(string mapName)
            => SetupBattlefield(BattlefieldBuilder.MakePreset(mapName));

        public void PlaceFormation(int fid, Vector3 target)
        {
            FormationData f = FormationSystem.Formations[fid];
            // Moving a unit during deployment detaches it from any ram or wall garrison so Battle
            // tick 1 never teleports it back.
            if (f.RamId >= 0 || f.PendingRamId >= 0) Siege?.DetachCrew(fid);
            if (f.GarrisonStructureId >= 0) Siege?.DismountFormation(fid, new Vector2(target.x, target.z));
            f.PendingGarrisonId = -1;
            Vector2 anchor = Services.Terrain.NearestPassable(new Vector2(target.x, target.z));
            f.Anchor = new Vector3(anchor.x, Services.Terrain.SampleHeight(anchor), anchor.y);
            f.PrevAnchor = f.Anchor;
            f.Velocity = Vector3.zero;
            f.OrderTarget = f.Anchor;
            f.HasOrder = false;
            f.AttackTargetId = -1;
            f.SiegeGateId = -1;
            for (int slot = 0; slot < f.MemberCount; slot++)
            {
                int soldier = f.MemberStart + slot;
                if (!Soldiers.IsAlive(soldier)) continue;
                Vector3 p = f.WorldSlot(slot);
                Vector2 ground = Services.Terrain.NearestPassable(new Vector2(p.x, p.z));
                p = new Vector3(ground.x, Services.Terrain.SampleHeight(ground), ground.y);
                Soldiers.Positions[soldier] = p;
                Soldiers.PrevPositions[soldier] = p;
                Soldiers.Velocities[soldier] = Vector3.zero;
                Soldiers.Facings[soldier] = f.Yaw;
                // Deployment placement happens while the clock is frozen, so no tick will snapshot
                // the new heading: without this the renderer keeps interpolating the old facing.
                Soldiers.PrevFacings[soldier] = f.Yaw;
                Soldiers.States[soldier] = (int)SoldierState.Forming;
            }
            Spatial.Rebuild(Soldiers.Positions, Soldiers.Count);
        }

        public void Tick(float dt)
        {
            Soldiers.SnapshotPrevious();
            FormationSystem.SnapshotPrevious();
            ApplyOrders();
            SyncHoldingMissileAnchors(dt);
            FormationSystem.Tick(dt);
            Spatial.Rebuild(Soldiers.Positions, Soldiers.Count);
            Steering.Tick(dt);
            Combat.Tick(dt);
            if (Siege != null) Siege.Tick(dt);
            Projectiles.Tick(dt);
            TickSkirmisherWithdrawal();
            Morale.Tick(dt);
            if (Fatigue != null) Fatigue.Tick(dt);
            if (Services.Weather != null) Services.Weather.Tick(dt);
        }

        public int AliveCount(int formationId)
        {
            if (formationId < 0 || formationId >= FormationSystem.Formations.Count) return 0;
            FormationData f = FormationSystem.Formations[formationId];
            int n = 0;
            for (int s = 0; s < f.MemberCount; s++)
            {
                int idx = f.MemberStart + s;
                if (idx >= 0 && idx < Soldiers.Count && Soldiers.States[idx] != (int)SoldierState.Dead) n++;
            }
            return n;
        }

        public Vector3 FormationCenter(int fid)
        {
            if (fid < 0 || fid >= FormationSystem.Formations.Count) return Vector3.zero;
            FormationData f = FormationSystem.Formations[fid];
            float sumX = 0f, sumZ = 0f; int n = 0;
            for (int s = 0; s < f.MemberCount; s++)
            {
                int i = f.MemberStart + s;
                if (i < 0 || i >= Soldiers.Count || Soldiers.States[i] == (int)SoldierState.Dead) continue;
                sumX += Soldiers.Positions[i].x; sumZ += Soldiers.Positions[i].z; n++;
            }
            if (n == 0) return Vector3.zero;
            return new Vector3(sumX / n, 0f, sumZ / n);
        }

        public float FormationLiveRadius(int fid, Vector3 center)
        {
            if (fid < 0 || fid >= FormationSystem.Formations.Count) return 0f;
            FormationData f = FormationSystem.Formations[fid];
            float rSq = 0f;
            for (int s = 0; s < f.MemberCount; s++)
            {
                int i = f.MemberStart + s;
                if (i < 0 || i >= Soldiers.Count || Soldiers.States[i] == (int)SoldierState.Dead) continue;
                float dx = Soldiers.Positions[i].x - center.x;
                float dz = Soldiers.Positions[i].z - center.z;
                float d2 = dx * dx + dz * dz;
                if (d2 > rSq) rSq = d2;
            }
            return Mathf.Sqrt(rSq);
        }

        public LiveBounds FormationLiveBounds(int fid)
        {
            if (fid < 0 || fid >= FormationSystem.Formations.Count)
                return new LiveBounds { Center = Vector3.zero, Radius = 0f, Alive = 0 };
            FormationData f = FormationSystem.Formations[fid];
            float sumX = 0f, sumZ = 0f; int n = 0;
            for (int s = 0; s < f.MemberCount; s++)
            {
                int i = f.MemberStart + s;
                if (i < 0 || i >= Soldiers.Count || Soldiers.States[i] == (int)SoldierState.Dead) continue;
                sumX += Soldiers.Positions[i].x; sumZ += Soldiers.Positions[i].z; n++;
            }
            if (n == 0) return new LiveBounds { Center = Vector3.zero, Radius = 0f, Alive = 0 };
            float cx = sumX / n, cz = sumZ / n, rSq = 0f;
            for (int s = 0; s < f.MemberCount; s++)
            {
                int i = f.MemberStart + s;
                if (i < 0 || i >= Soldiers.Count || Soldiers.States[i] == (int)SoldierState.Dead) continue;
                float dx = Soldiers.Positions[i].x - cx;
                float dz = Soldiers.Positions[i].z - cz;
                float d2 = dx * dx + dz * dz;
                if (d2 > rSq) rSq = d2;
            }
            return new LiveBounds { Center = new Vector3(cx, 0f, cz), Radius = Mathf.Sqrt(rSq), Alive = n };
        }

        public List<Dictionary<string, object>> DrainEvents()
        {
            var outp = Combat.DrainEvents();
            outp.AddRange(Projectiles.DrainEvents());
            outp.AddRange(Morale.DrainEvents());
            return outp;
        }

        public void EnqueueMove(int formationId, Vector3 target)
            => _pendingOrders.Add(new Order { Type = "move", Id = formationId, Target = target });

        public void EnqueueMoveFacing(int formationId, Vector3 target, float yaw)
            => _pendingOrders.Add(new Order { Type = "move", Id = formationId, Target = target, HasYaw = true, Yaw = yaw });

        public void EnqueueAttack(int formationId, int targetId, Vector3 target, float yaw)
            => _pendingOrders.Add(new Order { Type = "attack", Id = formationId, TargetId = targetId, Target = target, HasYaw = true, Yaw = yaw });

        // Siege assault: the formation walks to the gate and its soldiers drain gate integrity
        // while they are inside AssaultReach. Applied on the next tick like all battle orders.
        public void EnqueueAttackGate(int formationId, int gateId)
            => _pendingOrders.Add(new Order { Type = "attack_gate", Id = formationId, GateId = gateId });

        // Wall / Tower garrison orders for ranged formations.
        public void EnqueueMountWall(int formationId, int structureId)
            => _pendingOrders.Add(new Order { Type = "mount_wall", Id = formationId, GateId = structureId });

        public void EnqueueDismountWall(int formationId, Vector3 target)
            => _pendingOrders.Add(new Order { Type = "dismount_wall", Id = formationId, Target = target });

        public void EnqueueEquipRam(int formationId, int ramId)
            => _pendingOrders.Add(new Order { Type = "equip_ram", Id = formationId, GateId = ramId });

        public void EnqueueDropRam(int formationId)
            => _pendingOrders.Add(new Order { Type = "drop_ram", Id = formationId });

        public void EnqueueHalt(int formationId)
            => _pendingOrders.Add(new Order { Type = "halt", Id = formationId });

        public void EnqueueRotate(int formationId, float deltaYaw)
            => _pendingOrders.Add(new Order { Type = "rotate", Id = formationId, Delta = deltaYaw });

        public void EnqueueReform(int formationId)
            => _pendingOrders.Add(new Order { Type = "reform", Id = formationId });

        public void EnqueueSetLayout(int formationId, int layout)
            => _pendingOrders.Add(new Order { Type = "layout", Id = formationId, Layout = layout });

        public void EnqueueSetWidth(int formationId, int files)
            => _pendingOrders.Add(new Order { Type = "width", Id = formationId, Files = files });

        public void EnqueueRally(int formationId, Vector3 point)
            => _pendingOrders.Add(new Order { Type = "rally", Id = formationId, Point = point });

        private void ApplyOrders()
        {
            foreach (var o in _pendingOrders)
            {
                int fid = o.Id;
                if (fid < 0 || fid >= FormationSystem.Formations.Count) continue;
                if (o.Type != "rally" && Morale != null && Morale.IsRouting(fid)) continue;
                FormationData f = FormationSystem.Formations[fid];
                switch (o.Type)
                {
                    case "move":
                        if (f.RamId >= 0 || f.PendingRamId >= 0) Siege?.DetachCrew(fid);
                        if (f.GarrisonStructureId >= 0 && Siege != null)
                            Siege.DismountFormation(fid, new Vector2(o.Target.x, o.Target.z));
                        f.PendingGarrisonId = -1;
                        f.AttackTargetId = -1;
                        f.SiegeGateId = -1;
                        f.OrderTarget = ResolveMoveTarget(f, o.Target);
                        f.HasOrder = true;
                        f.PathIndex = 0;
                        f.Path = NavQuery != null ? NavQuery.GetPath(f.Anchor, f.OrderTarget) : new Vector3[0];
                        f.FaceTravel = !o.HasYaw;
                        if (o.HasYaw) f.Yaw = o.Yaw;
                        SetFormationState(fid, (int)SoldierState.Moving);
                        break;
                    case "attack":
                        if (f.RamId >= 0 || f.PendingRamId >= 0) Siege?.DetachCrew(fid);
                        if (f.GarrisonStructureId >= 0 && Siege != null)
                            Siege.DismountFormation(fid, new Vector2(o.Target.x, o.Target.z));
                        f.PendingGarrisonId = -1;
                        f.AttackTargetId = o.TargetId;
                        f.SiegeGateId = -1;
                        f.OrderTarget = ResolveMoveTarget(f, o.Target);
                        f.HasOrder = true;
                        f.PathIndex = 0;
                        f.Path = NavQuery != null ? NavQuery.GetPath(f.Anchor, f.OrderTarget) : new Vector3[0];
                        if (o.HasYaw) f.Yaw = o.Yaw;
                        SetFormationState(fid, (int)SoldierState.Moving);
                        break;
                    case "equip_ram":
                    {
                        if (Siege == null || o.GateId < 0 || o.GateId >= Siege.Rams.Count) break;
                        var ram = Siege.Rams[o.GateId];
                        if (!ram.Active || ram.Team != f.Team || !Siege.CanCrewRam(fid)) break;
                        if (ram.IsCrewed && ram.CrewFormationId != fid) break;
                        if (f.RamId >= 0 && f.RamId != o.GateId) Siege.DetachCrew(fid);
                        Vector3 ramPos = ram.Position;
                        Vector2 r2 = new Vector2(ramPos.x, ramPos.z);
                        Vector3 liveCenter = FormationCenter(fid);
                        float dAnchor = Vector2.Distance(new Vector2(f.Anchor.x, f.Anchor.z), r2);
                        float dCenter = Vector2.Distance(new Vector2(liveCenter.x, liveCenter.z), r2);
                        if (Mathf.Min(dAnchor, dCenter) <= SiegeSystem.RamPickupReach)
                        {
                            Siege.AttachCrew(fid, o.GateId);
                        }
                        else
                        {
                            f.PendingRamId = o.GateId;
                            f.AttackTargetId = -1;
                            f.SiegeGateId = -1;
                            f.OrderTarget = ResolveMoveTarget(f, ramPos);
                            f.HasOrder = true;
                            f.PathIndex = 0;
                            f.Path = NavQuery != null ? NavQuery.GetPath(f.Anchor, f.OrderTarget) : new Vector3[0];
                            f.FaceTravel = true;
                            SetFormationState(fid, (int)SoldierState.Moving);
                        }
                        break;
                    }
                    case "drop_ram":
                        if (f.RamId >= 0 || f.PendingRamId >= 0) Siege?.DetachCrew(fid);
                        f.HasOrder = false;
                        f.Path = new Vector3[0];
                        f.PathIndex = 0;
                        SetFormationState(fid, (int)SoldierState.Forming);
                        break;
                    case "mount_wall":
                    {
                        var structures = Services != null ? Services.Structures : null;
                        if (structures == null || Siege == null || !structures.IsMountable(o.GateId)) break;
                        int owner = structures.GarrisonOwner[o.GateId];
                        if (owner >= 0 && owner != fid) break;
                        if (f.GarrisonStructureId >= 0 && f.GarrisonStructureId != o.GateId)
                            Siege.DismountFormation(fid, structures.Positions[o.GateId]);
                        Vector2 board = structures.SafeDismountPoint(o.GateId, new Vector2(f.Anchor.x, f.Anchor.z));
                        Vector3 boardWorld = new Vector3(board.x, Services.Terrain.SampleHeight(board), board.y);
                        f.PendingGarrisonId = o.GateId;
                        f.AttackTargetId = -1;
                        f.SiegeGateId = -1;
                        f.OrderTarget = boardWorld;
                        f.HasOrder = true;
                        f.PathIndex = 0;
                        f.Path = NavQuery != null ? NavQuery.GetPath(f.Anchor, boardWorld) : new Vector3[0];
                        f.FaceTravel = true;
                        SetFormationState(fid, (int)SoldierState.Moving);
                        break;
                    }
                    case "dismount_wall":
                    {
                        if (Siege != null && f.GarrisonStructureId >= 0)
                            Siege.DismountFormation(fid, new Vector2(o.Target.x, o.Target.z));
                        f.PendingGarrisonId = -1;
                        f.HasOrder = false;
                        f.Path = new Vector3[0];
                        f.PathIndex = 0;
                        SetFormationState(fid, (int)SoldierState.Forming);
                        break;
                    }
                    case "attack_gate":
                    {
                        var structures = Services != null ? Services.Structures : null;
                        if (structures == null || !structures.IsGate(o.GateId) || structures.IsBreached(o.GateId))
                            break;
                        // If this unit is already pushing (or marching to pick up) a battering ram,
                        // steer THAT ram cleanly to the chosen gate without cancelling pickup or
                        // creating a Steering vs PlaceCrewOnRam tug-of-war.
                        if (Siege != null && (f.RamId >= 0 || f.PendingRamId >= 0))
                        {
                            int rid = f.RamId >= 0 ? f.RamId : f.PendingRamId;
                            Siege.OrderSpecificRamToGate(rid, o.GateId);
                            break;
                        }
                        Vector3 approach = Siege != null
                            ? Siege.GateApproachPoint(o.GateId, f.Anchor)
                            : new Vector3(structures.GatePosition(o.GateId).x, 0f, structures.GatePosition(o.GateId).y);
                        f.AttackTargetId = -1;
                        f.SiegeGateId = o.GateId;
                        f.OrderTarget = approach;
                        f.HasOrder = true;
                        f.PathIndex = 0;
                        f.Path = NavQuery != null ? NavQuery.GetPath(f.Anchor, approach) : new Vector3[0];
                        Vector2 gate = structures.GatePosition(o.GateId);
                        Vector3 dir = new Vector3(gate.x - f.Anchor.x, 0f, gate.y - f.Anchor.z);
                        if (dir.sqrMagnitude > 0.01f) f.Yaw = Mathf.Atan2(dir.x, dir.z);
                        SetFormationState(fid, (int)SoldierState.Moving);
                        break;
                    }
                    case "rotate":
                        f.Yaw += o.Delta;
                        break;
                    case "reform":
                        f.AttackTargetId = -1;
                        f.SiegeGateId = -1;
                        f.HasOrder = false;
                        SetFormationState(fid, (int)SoldierState.Forming);
                        break;
                    case "halt":
                        if (f.RamId >= 0 || f.PendingRamId >= 0) Siege?.DetachCrew(fid);
                        f.AttackTargetId = -1;
                        f.SiegeGateId = -1;
                        f.HasOrder = false;
                        f.Path = new Vector3[0];
                        f.PathIndex = 0;
                        SetFormationState(fid, (int)SoldierState.Forming);
                        break;
                    case "layout":
                        f.Layout = (Layout)o.Layout;
                        f.RebuildOffsets();
                        if (f.AttackTargetId < 0 && !f.HasOrder) SetFormationState(fid, (int)SoldierState.Forming);
                        break;
                    case "width":
                        f.Files = Mathf.Clamp(o.Files, 1, Mathf.Max(1, f.MemberCount));
                        f.BaseFiles = f.Files;
                        f.RebuildOffsets();
                        if (f.AttackTargetId < 0 && !f.HasOrder) SetFormationState(fid, (int)SoldierState.Forming);
                        break;
                    case "rally":
                        Morale.SetRally(fid, o.Point);
                        break;
                }
            }
            _pendingOrders.Clear();
        }

        // Missile formations holding a ranged target keep their anchor glued to the living centroid
        // so cohesion stays meaningful while archers stand and shoot.
        private void SyncHoldingMissileAnchors(float dt)
        {
            if (Projectiles == null || dt <= 0f) return;
            for (int fid = 0; fid < FormationSystem.Formations.Count; fid++)
            {
                if (fid >= FormationDefs.Count || FormationDefs[fid] == null) continue;
                if (FormationDefs[fid].WeaponType != WeaponType.Missile) continue;
                FormationData f = FormationSystem.Formations[fid];
                bool holding = false;
                for (int s = 0; s < f.MemberCount; s++)
                {
                    int i = f.MemberStart + s;
                    if (i >= 0 && i < Soldiers.Count && Soldiers.States[i] != (int)SoldierState.Dead
                        && Projectiles.HasTarget(i))
                    {
                        holding = true; break;
                    }
                }
                f.HoldFormation = holding;
                if (holding) FormationSystem.SyncAnchorToLive(fid, dt);
            }
        }

        // v1.9: skirmishers do not stand around with empty quivers. The moment their last
        // missile is gone they fall back once, away from the nearest living enemy, to passable
        // ground. One shot per formation keeps the behaviour readable and never fights an
        // explicit later order; no RNG and no new system tick order changes are involved.
        private void TickSkirmisherWithdrawal()
        {
            if (Projectiles == null || Morale == null) return;
            for (int fid = 0; fid < FormationSystem.Formations.Count; fid++)
            {
                if (fid >= SkirmishWithdrawn.Length || SkirmishWithdrawn[fid]) continue;
                if (fid >= FormationDefs.Count || FormationDefs[fid] == null) continue;
                UnitDefinition def = FormationDefs[fid];
                if (!def.SkirmishWithdraw || def.WeaponType != WeaponType.Missile) continue;
                if (Morale.IsRouting(fid)) continue;
                FormationData f = FormationSystem.Formations[fid];
                bool alive = false, hasAmmo = false;
                for (int s = 0; s < f.MemberCount; s++)
                {
                    int i = f.MemberStart + s;
                    if (i < 0 || i >= Soldiers.Count || Soldiers.States[i] == (int)SoldierState.Dead) continue;
                    alive = true;
                    if (Projectiles.AmmoOf(i) > 0) { hasAmmo = true; break; }
                }
                if (!alive || hasAmmo) continue;

                Vector3 center = FormationCenter(fid);
                Vector3 away = Vector3.zero;
                float nearest = float.MaxValue;
                for (int other = 0; other < FormationSystem.Formations.Count; other++)
                {
                    if (other == fid) continue;
                    FormationData foe = FormationSystem.Formations[other];
                    if (foe.Team == f.Team || foe.Team < 0) continue;
                    if (AliveCount(other) <= 0) continue;
                    Vector3 d = FormationCenter(other) - center;
                    d.y = 0f;
                    float d2 = d.sqrMagnitude;
                    if (d2 >= nearest) continue;
                    nearest = d2;
                    away = -d;
                }
                if (nearest == float.MaxValue || away.sqrMagnitude < 0.01f)
                {
                    float sign = f.Team == 1 ? 1f : -1f;
                    away = new Vector3(sign, 0f, 0f);
                }
                away.Normalize();
                Vector3 fallback = center + away * 18f;
                Vector3 target = ResolveMoveTarget(f, fallback);
                if ((target - center).sqrMagnitude < 1f) continue;
                SkirmishWithdrawn[fid] = true;
                EnqueueMove(fid, target);
            }
        }

        // Every living, non-routing member of a formation takes the ordered state. Previously
        // only soldiers already fighting were converted, so a fresh formation ordered to move
        // stayed in Forming (recovering fatigue while marching, never playing the march pose)
        // and a halted formation kept marching in the Moving state.
        private void SetFormationState(int fid, int state)
        {
            if (fid < 0 || fid >= FormationSystem.Formations.Count) return;
            if (Combat != null) Combat.ClearEngagement(fid);
            FormationData f = FormationSystem.Formations[fid];
            for (int s = 0; s < f.MemberCount; s++)
            {
                int i = f.MemberStart + s;
                if (i < 0 || i >= Soldiers.Count) continue;
                int st = Soldiers.States[i];
                if (st == (int)SoldierState.Dead || st == (int)SoldierState.Routing) continue;
                Soldiers.States[i] = state;
                if (Combat != null && i < Combat.targets.Length) Combat.targets[i] = -1;
            }
        }

        // Snap a raw move target to passable, in-bounds ground (inset by the formation's radius).
        private Vector3 ResolveMoveTarget(FormationData f, Vector3 raw)
        {
            float radius = 0f;
            if (f.Offsets != null)
                foreach (var off in f.Offsets)
                    radius = Mathf.Max(radius, off.magnitude);
            Vector2 xz = Services.Terrain.ClampToBounds(new Vector2(raw.x, raw.z), radius);
            if (NavQuery != null)
            {
                Vector3 cp = NavQuery.ClosestPoint(new Vector3(xz.x, 0f, xz.y));
                xz = new Vector2(cp.x, cp.z);
            }
            else
            {
                xz = Services.Terrain.NearestPassable(xz);
            }
            xz = Services.Terrain.ClampToBounds(xz, radius);
            return new Vector3(xz.x, 0f, xz.y);
        }

        public Color FormationColorFor(int soldierId)
        {
            if (soldierId < 0 || soldierId >= Soldiers.Count) return Color.white;
            int fid = Soldiers.FormationIds[soldierId];
            if (fid < 0 || fid >= FormationSystem.Formations.Count) return Color.white;
            return FormationSystem.Formations[fid].Color;
        }
    }
}