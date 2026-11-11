using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Game root: builds the battle (sim + flow + clock), wires the fixed-tick loop, terrain,
    // instanced soldiers and RTS camera, and exposes a stable API for input/UI layers.
    // Presentation reads the sim; only the ticker advances it. This is the integration seam
    // the Input and UI assemblies build against.
    public class BattleBootstrap : MonoBehaviour
    {
        [Header("Battle configuration")]
        public string FactionA = "rome";
        public string PresetA = "";
        public string FactionB = "carthage";
        public string PresetB = "";
        public string Map = "grassland";
        public bool EnableDebugInput = true;

        public BattleSimulation Sim { get; private set; }
        public BattleFlow Flow { get; private set; }
        public GameClock Clock { get; private set; }
        public SimulationTicker Ticker { get; private set; }
        public SoldierRenderer Soldiers { get; private set; }
        public TerrainView Terrain { get; private set; }
        public RtsCamera Camera { get; private set; }
        public BattlefieldDefinition MapDef { get; private set; }

        public int SelectedFormation = -1;

        public static event System.Action<BattleBootstrap> Created;
        public System.Func<Vector2, bool> BlocksWorldInput;
        private CommanderAI _enemyAI;

        public event System.Action OnBattleChanged;
        public event System.Action OnSelectionChanged;

        // Safety net: if the open scene has no BattleBootstrap, create one so the battle is
        // playable in any scene (including a bare empty scene).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (Object.FindObjectOfType<BattleBootstrap>() == null)
                new GameObject("Battle").AddComponent<BattleBootstrap>();
        }

        private void Awake()
        {
            Ticker = gameObject.AddComponent<SimulationTicker>();
            Ticker.OnTick = dt =>
            {
                if (Flow == null || !Flow.IsBattle()) return;
                _enemyAI.Tick(dt);
                Sim.Tick(dt);
                Flow.Tick(dt);
            };

            var terrainGo = new GameObject("Terrain");
            terrainGo.transform.SetParent(transform, false);
            Terrain = terrainGo.AddComponent<TerrainView>();

            var soldiersGo = new GameObject("Soldiers");
            soldiersGo.transform.SetParent(transform, false);
            Soldiers = soldiersGo.AddComponent<SoldierRenderer>();
            Soldiers.Initialize();

            // Secondary presentation views, each on its own child GO (one LineRenderer per GO).
            var projGo = new GameObject("Projectiles");
            projGo.transform.SetParent(transform, false);
            projGo.AddComponent<ProjectileView>();
            var corpseGo = new GameObject("Corpses");
            corpseGo.transform.SetParent(transform, false);
            corpseGo.AddComponent<CorpseView>();
            var ringGo = new GameObject("SelectionRing");
            ringGo.transform.SetParent(transform, false);
            ringGo.AddComponent<SelectionRingView>();
            var markerGo = new GameObject("OrderMarker");
            markerGo.transform.SetParent(transform, false);
            markerGo.AddComponent<OrderMarkerView>();

            var camGo = new GameObject("Battle Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(transform, false);
            camGo.AddComponent<Camera>();
            Camera = camGo.AddComponent<RtsCamera>();
            camGo.AddComponent<AudioListener>();

            EnsureLight();
            BuildBattle();

            if (EnableDebugInput) gameObject.AddComponent<SimpleBattleInput>();
            Created?.Invoke(this);
        }

        private void EnsureLight()
        {
            var existing = Object.FindObjectsOfType<Light>();
            foreach (var l in existing)
                if (l.type == LightType.Directional) return;
            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(transform, false);
            var sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.05f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.43f, 0.40f);
        }

        public void BuildBattle()
        {
            MapDef = BattlefieldCatalog.Get(Map) ?? BattlefieldCatalog.Get("grassland");

            Sim = new BattleSimulation();
            Sim.SetupBattlefield(MapDef);

            Vector2 zoneA = MapDef.DeploymentZoneA;
            Vector2 zoneB = MapDef.DeploymentZoneB;
            Vector2 half = MapDef.DeploymentHalfExtent;
            Vector2 faceA = (zoneB - zoneA);
            if (faceA.sqrMagnitude < 0.0001f) faceA = new Vector2(1f, 0f);
            faceA.Normalize();
            Vector2 faceB = -faceA;

            string presetA = ResolvePreset(FactionA, PresetA);
            string presetB = ResolvePreset(FactionB, PresetB);
            var specs = new List<FormationSpec>();
            specs.AddRange(BattleFlow.PresetSpecs(FactionA, presetA, 0, zoneA, faceA, half));
            specs.AddRange(BattleFlow.PresetSpecs(FactionB, presetB, 1, zoneB, faceB, half));

            if (specs.Count == 0)
                Sim.SetupDefault();
            else
                Sim.Setup(new UnitDefinition(), specs.ToArray());

            Sim.EnableNavigation();

            Clock = Sim.Services.Clock;
            Clock.GameSpeed = 1f;
            Ticker.Clock = Clock;

            Flow = new BattleFlow();
            Flow.Setup(Sim, Clock);
            Flow.Start();
            _enemyAI = new CommanderAI();
            _enemyAI.Setup(Sim, 1, 8008UL);

            Terrain.Build(Sim.Services.Terrain, Sim.Services.Effects);
            Camera.HalfExtent = Sim.Services.Terrain.HalfExtent;
            Camera.FocusOn(Vector3.zero);
            Camera.Distance = 40f;

            SelectedFormation = -1;
            OnBattleChanged?.Invoke();
            OnSelectionChanged?.Invoke();
        }

        private static string ResolvePreset(string factionId, string requested)
        {
            if (!string.IsNullOrEmpty(requested)) return requested;
            FactionDefinition f = ArmyPresets.GetFaction(factionId);
            if (f != null && f.Presets.Count > 0) return f.Presets[0].PresetName;
            return "";
        }

        private void LateUpdate()
        {
            if (Soldiers != null && Sim != null && Ticker != null)
                Soldiers.RenderSim(Sim, Ticker.InterpolationAlpha);
        }

        // ---- Public control API (used by input + UI) ----

        public void BeginBattle()
        {
            if (Flow == null) return;
            Flow.BeginBattle();
            OnBattleChanged?.Invoke();
        }

        public void TogglePause()
        {
            if (Flow == null || !Flow.IsBattle()) return;
            Clock.TogglePause();
            OnBattleChanged?.Invoke();
        }

        public void SpeedUp() { if (Flow == null || !Flow.IsBattle()) return; Clock.CycleSpeedUp(); OnBattleChanged?.Invoke(); }
        public void SpeedDown() { if (Flow == null || !Flow.IsBattle()) return; Clock.CycleSpeedDown(); OnBattleChanged?.Invoke(); }

        public void Restart()
        {
            BuildBattle();
        }

        public void SelectFormation(int fid)
        {
            SelectedFormation = fid;
            if (fid >= 0 && Sim != null) Camera.FocusOn(Sim.FormationCenter(fid));
            OnSelectionChanged?.Invoke();
        }

        public bool RaycastGround(Vector2 screenPos, out Vector3 world)
        {
            world = Vector3.zero;
            var cam = Camera != null ? Camera.GetComponent<Camera>() : UnityEngine.Camera.main;
            if (cam == null || Terrain == null || Terrain.Collider == null) return false;
            Ray ray = cam.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out RaycastHit hit, 500f))
            {
                world = hit.point;
                return true;
            }
            return false;
        }

        // Nearest formation whose live bounds contain the point (prefer own team on ties).
        public int FormationAtWorld(Vector3 world)
        {
            if (Sim == null) return -1;
            int best = -1; float bestD = float.MaxValue;
            for (int fid = 0; fid < Sim.FormationSystem.Formations.Count; fid++)
            {
                LiveBounds b = Sim.FormationLiveBounds(fid);
                if (b.Alive == 0) continue;
                float d = Vector3.Distance(new Vector3(world.x, 0f, world.z), b.Center);
                float reach = Mathf.Max(2.5f, b.Radius + 1.5f);
                if (d <= reach && d < bestD) { bestD = d; best = fid; }
            }
            return best;
        }

        public bool CanOrder(int fid, string type)
            => Sim != null && Flow != null && fid >= 0 && fid < Sim.FormationSystem.Formations.Count
               && Sim.FormationSystem.Formations[fid].Team == 0 && Sim.AliveCount(fid) > 0
               && Flow.CanAcceptOrder(fid, type);

        public void OrderMoveTo(Vector3 world)
        {
            int fid = SelectedFormation;
            if (fid < 0 || Sim == null || !CanOrder(fid, "move")) return;
            if (Flow.IsDeploy())
            {
                Vector2 zone = MapDef.DeploymentZoneA;
                Vector2 half = MapDef.DeploymentHalfExtent;
                world.x = Mathf.Clamp(world.x, zone.x - half.x, zone.x + half.x);
                world.z = Mathf.Clamp(world.z, zone.y - half.y, zone.y + half.y);
                Sim.PlaceFormation(fid, world);
                return;
            }
            Sim.EnqueueMove(fid, world);
        }

        public void OrderAttackFormation(int targetFid)
        {
            int fid = SelectedFormation;
            if (fid < 0 || targetFid < 0 || Sim == null || !CanOrder(fid, "attack")) return;
            Vector3 center = Sim.FormationCenter(targetFid);
            Vector3 dir = center - Sim.FormationCenter(fid);
            float yaw = Mathf.Atan2(dir.x, dir.z);
            Sim.EnqueueAttack(fid, targetFid, center, yaw);
        }

        public void OrderHalt()
        {
            int fid = SelectedFormation;
            if (fid < 0 || Sim == null || !CanOrder(fid, "halt")) return;
            Sim.EnqueueHalt(fid);
        }
    }
}