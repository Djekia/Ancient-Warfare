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
    // combat -> projectiles -> morale -> weather. Ported from battle_simulation.gd.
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
        public UnitDefinition UnitDef;
        public List<UnitDefinition> FormationDefs = new List<UnitDefinition>();
        public NavQuery NavQuery = null;
        public float RenderAlpha = 0f;

        private readonly List<Order> _pendingOrders = new List<Order>();

        private class Order
        {
            public string Type;
            public int Id;
            public Vector3 Target;
            public bool HasYaw;
            public float Yaw;
            public int TargetId = -1;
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
                var f = new FormationData
                {
                    Id = FormationSystem.Formations.Count,
                    Anchor = spec.Anchor,
                    Yaw = spec.Yaw,
                    Team = spec.Team,
                    Files = specDef.Files,
                    Spacing = specDef.Spacing,
                    Speed = specDef.Speed,
                    Color = spec.Color,
                    Offsets = FormationLayout.Line(specDef.UnitSize, specDef.Files, specDef.Spacing),
                    MemberStart = Soldiers.Count,
                    MemberCount = specDef.UnitSize,
                };
                FormationSystem.Formations.Add(f);
                FormationDefs.Add(specDef);
                for (int s = 0; s < specDef.UnitSize; s++)
                {
                    Vector3 ws = f.WorldSlot(s);
                    ws.y = Services.Terrain.SampleHeight(new Vector2(ws.x, ws.z));
                    Soldiers.Spawn(f.Id, s, ws, specDef.Health, specDef.Morale);
                }
            }

            UnitDefinition[] defs = FormationDefs.ToArray();
            FormationSystem.Setup(Soldiers, Services.Terrain);
            FormationSystem.ServicesEffects = Services.Effects;
            Steering.Setup(Soldiers, FormationSystem, Spatial, Services.Terrain);
            Steering.ServicesEffects = Services.Effects;
            Combat = new CombatSystem();
            Combat.Setup(Soldiers, FormationSystem, Spatial, defs, Services.Terrain);
            Combat.servicesEffects = Services.Effects;
            Steering.Combat = Combat;
            Morale = new MoraleSystem();
            Morale.Setup(Soldiers, FormationSystem, Spatial, defs, Combat);
            Morale.servicesEffects = Services.Effects;
            Morale.servicesWeather = Services.Weather;
            Steering.Morale = Morale;
            Projectiles = new ProjectileSystem();
            Projectiles.Setup(Soldiers, FormationSystem, Spatial, defs, Combat, Morale, Services.Terrain);
            Projectiles.servicesEffects = Services.Effects;
            Projectiles.servicesWeather = Services.Weather;
            Steering.Projectiles = Projectiles;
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

            if (Steering != null) { Steering.Terrain = bundle.Terrain; Steering.ServicesEffects = bundle.Effects; }
            if (Combat != null) { Combat.terrain = bundle.Terrain; Combat.servicesEffects = bundle.Effects; }
            if (Morale != null) { Morale.servicesEffects = bundle.Effects; Morale.servicesWeather = bundle.Weather; }
            if (Projectiles != null)
            {
                Projectiles.servicesEffects = bundle.Effects;
                Projectiles.servicesWeather = bundle.Weather;
                Projectiles.terrain = bundle.Terrain;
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
            }
        }

        public void SetupBattlefieldPreset(string mapName)
            => SetupBattlefield(BattlefieldBuilder.MakePreset(mapName));

        public void PlaceFormation(int fid, Vector3 target)
        {
            FormationData f = FormationSystem.Formations[fid];
            Vector2 anchor = Services.Terrain.NearestPassable(new Vector2(target.x, target.z));
            f.Anchor = new Vector3(anchor.x, Services.Terrain.SampleHeight(anchor), anchor.y);
            f.PrevAnchor = f.Anchor;
            f.Velocity = Vector3.zero;
            f.OrderTarget = f.Anchor;
            f.HasOrder = false;
            f.AttackTargetId = -1;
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
            Projectiles.Tick(dt);
            Morale.Tick(dt);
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
                FormationData f = FormationSystem.Formations[fid];
                switch (o.Type)
                {
                    case "move":
                        f.AttackTargetId = -1;
                        f.OrderTarget = ResolveMoveTarget(f, o.Target);
                        f.HasOrder = true;
                        f.PathIndex = 0;
                        f.Path = NavQuery != null ? NavQuery.GetPath(f.Anchor, f.OrderTarget) : new Vector3[0];
                        if (o.HasYaw) f.Yaw = o.Yaw;
                        DisengageFormation(fid, (int)SoldierState.Moving);
                        break;
                    case "attack":
                        f.AttackTargetId = o.TargetId;
                        f.OrderTarget = ResolveMoveTarget(f, o.Target);
                        f.HasOrder = true;
                        f.PathIndex = 0;
                        f.Path = NavQuery != null ? NavQuery.GetPath(f.Anchor, f.OrderTarget) : new Vector3[0];
                        if (o.HasYaw) f.Yaw = o.Yaw;
                        break;
                    case "rotate":
                        f.Yaw += o.Delta;
                        break;
                    case "reform":
                        f.AttackTargetId = -1;
                        f.HasOrder = false;
                        DisengageFormation(fid, (int)SoldierState.Forming);
                        break;
                    case "halt":
                        f.AttackTargetId = -1;
                        f.HasOrder = false;
                        f.Path = new Vector3[0];
                        f.PathIndex = 0;
                        DisengageFormation(fid, (int)SoldierState.Forming);
                        break;
                    case "layout":
                        f.Layout = (Layout)o.Layout;
                        f.RebuildOffsets();
                        if (f.AttackTargetId < 0 && !f.HasOrder) DisengageFormation(fid, (int)SoldierState.Forming);
                        break;
                    case "width":
                        f.Files = Mathf.Clamp(o.Files, 1, Mathf.Max(1, f.MemberCount));
                        f.RebuildOffsets();
                        if (f.AttackTargetId < 0 && !f.HasOrder) DisengageFormation(fid, (int)SoldierState.Forming);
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

        private void DisengageFormation(int fid, int nextState)
        {
            if (fid < 0 || fid >= FormationSystem.Formations.Count || Combat == null) return;
            Combat.ClearEngagement(fid);
            FormationData f = FormationSystem.Formations[fid];
            for (int s = 0; s < f.MemberCount; s++)
            {
                int i = f.MemberStart + s;
                if (i < 0 || i >= Soldiers.Count) continue;
                if (Soldiers.States[i] == (int)SoldierState.Fighting)
                {
                    Soldiers.States[i] = nextState;
                    if (i < Combat.targets.Length) Combat.targets[i] = -1;
                }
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