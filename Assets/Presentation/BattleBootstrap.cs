using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;
using AncientWarfare.Sim.Net;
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
        public int WeatherOverride = -1;
        public bool EnableDebugInput = true;

        public BattleSimulation Sim { get; private set; }
        public BattleFlow Flow { get; private set; }
        public GameClock Clock { get; private set; }
        public SimulationTicker Ticker { get; private set; }
        public SoldierRenderer Soldiers { get; private set; }
        public TerrainView Terrain { get; private set; }
        public RtsCamera Camera { get; private set; }
        public BattlefieldDefinition MapDef { get; private set; }
        public FormationPreviewView Preview { get; private set; }

        public BattleRules Rules { get; private set; } = BattleRules.Standard;
        public int PlayerTeam => Rules.PlayerTeam;
        public bool IsPlayerTeam(int team) => PlayerTeam >= 0 && team == PlayerTeam;
        public bool IsOpponentTeam(int team) => PlayerTeam >= 0 && team == 1 - PlayerTeam;
        public string FactionForTeam(int team) => team == 1 ? FactionB : FactionA;
        public Vector2 PlayerDeploymentCenter => PlayerTeam == 1 ? MapDef.DeploymentZoneB : MapDef.DeploymentZoneA;

        private List<FactionDefinition.CompositionEntry> _rosterA, _rosterB;
        public IReadOnlyList<FactionDefinition.CompositionEntry> CustomRoster(int team) => team == 0 ? _rosterA : _rosterB;

        public int SelectedFormation = -1;
        public bool MenuVisible { get; private set; } = true;
        public bool CanResumeBattle => _hasSession && Flow != null && !Flow.IsEnd();
        private bool _hasSession;
        private float _menuPreviousSpeed;

        // Tactical selection/control-group state. _selected is reused across calls; the first
        // element is the primary id kept in SelectedFormation for existing single-formation callers.
        private readonly List<int> _selected = new List<int>();
        private readonly List<int>[] _controlGroups = new List<int>[9];

        // Queued geometry must not mutate authoritative state before the fixed tick.
        private readonly Dictionary<int, FormationData> _plannedShapes = new Dictionary<int, FormationData>();

        public IReadOnlyList<int> SelectedFormations => _selected;
        public bool FormationGestureActive { get; set; }

        // Live right-drag gesture endpoints, driven by SimpleBattleInput and read by the preview view.
        internal Vector3 GestureStart, GestureEnd;
        internal bool GestureActive, GestureDragActive;

        public bool StartConfiguredBattle(string factionA, string presetA, string factionB, string presetB, string map, int weather)
        {
            return StartCustomBattle(factionA, presetA, factionB, presetB, map, weather, BattleRules.Standard, null, null);
        }

        public bool StartCustomBattle(string factionA, string presetA, string factionB, string presetB,
            string map, int weather, BattleRules rules,
            IReadOnlyList<FactionDefinition.CompositionEntry> rosterA,
            IReadOnlyList<FactionDefinition.CompositionEntry> rosterB)
        {
            if (!MenuVisible || !rules.IsValid) return false;
            var a = ArmyPresets.GetFaction(factionA);
            var b = ArmyPresets.GetFaction(factionB);
            if (a == null || b == null || BattlefieldCatalog.Get(map) == null) return false;
            if ((!string.IsNullOrEmpty(presetA) && a.FindPreset(presetA) == null)
                || (!string.IsNullOrEmpty(presetB) && b.FindPreset(presetB) == null)) return false;
            if (weather != -1 && !System.Enum.IsDefined(typeof(WeatherState.Preset), weather)) return false;
            if (!ValidRoster(a, rosterA) || !ValidRoster(b, rosterB)) return false;
            _rosterA = rosterA == null ? null : new List<FactionDefinition.CompositionEntry>(rosterA);
            _rosterB = rosterB == null ? null : new List<FactionDefinition.CompositionEntry>(rosterB);
            Rules = rules;
            FactionA = factionA;
            PresetA = presetA ?? "";
            FactionB = factionB;
            PresetB = presetB ?? "";
            Map = map;
            WeatherOverride = weather;
            StartNewBattle();
            return true;
        }

        private static bool ValidRoster(FactionDefinition faction, IReadOnlyList<FactionDefinition.CompositionEntry> roster)
        {
            if (roster == null) return true;
            int count = 0;
            foreach (var entry in roster)
            {
                if (entry.Count <= 0 || entry.Count > BattleRules.MaxFormationsPerSide
                    || faction.FindUnit(entry.UnitName) == null) return false;
                count += entry.Count;
                if (count > BattleRules.MaxFormationsPerSide) return false;
            }
            return count > 0;
        }

        public void StartNewBattle()
        {
            MenuVisible = false;
            _hasSession = true;
            BuildBattle();
            Camera.gameObject.SetActive(true);
        }

        public void ReturnToMenu()
        {
            if (MenuVisible) return;
            _menuPreviousSpeed = Clock.GameSpeed;
            Clock.GameSpeed = 0f;
            MenuVisible = true;
            if (IsMultiplayer) Multiplayer.Disconnect();
            Camera.gameObject.SetActive(false);
            // Leaving the battle drops any modal registered during it, so the menu is not
            // gated by stale panel state.
            ClearModals();
            OnBattleChanged?.Invoke();
        }

        public void ResumeBattle()
        {
            if (!MenuVisible || !CanResumeBattle) return;
            MenuVisible = false;
            Clock.GameSpeed = _menuPreviousSpeed;
            Camera.gameObject.SetActive(true);
            OnBattleChanged?.Invoke();
        }

        public static event System.Action<BattleBootstrap> Created;
        public System.Func<Vector2, bool> BlocksWorldInput;

        // ---- Modal ownership + the single Escape boundary ----
        // Modal panels register themselves (SettingsView, CustomBattleSetupView, PauseMenuView)
        // instead of racing on one shared boolean: the gate stays true while ANY owner is
        // registered, so closing Settings cannot release the PauseMenu gate underneath it.
        private readonly ModalEscapeRouter _modalRouter = new ModalEscapeRouter();

        // Escape handlers are invoked in descending priority by HandleEscapeOnce, and the
        // winning handler marks the frame consumed. The order is therefore independent of
        // MonoBehaviour Update ordering and a press can never be handled twice in one frame.
        // Gesture outranks every modal so an active drag is cancelled before Pause/Settings act.
        public const int EscapePriorityGesture = 60;
        public const int EscapePriorityPause = 30;
        public const int EscapePrioritySettings = 40;
        public const int EscapePrioritySetup = 50;

        public bool UiModalOpen => _modalRouter.UiModalOpen;

        public int ModalDepth => _modalRouter.ModalDepth;
        public object TopModal => _modalRouter.TopModal;

        public void RegisterModal(object owner) => _modalRouter.RegisterModal(owner);

        public void UnregisterModal(object owner) => _modalRouter.UnregisterModal(owner);

        public bool IsModalOwner(object owner) => _modalRouter.IsModalOwner(owner);
        public bool IsTopModal(object owner) => _modalRouter.IsTopModal(owner);

        public void ClearModals() => _modalRouter.ClearModals();

        public void RegisterEscapeHandler(object owner, int priority, System.Func<bool> handler, bool handleInMenu = false)
            => _modalRouter.RegisterEscapeHandler(owner, priority, handler, handleInMenu);

        public void UnregisterEscapeHandler(object owner) => _modalRouter.UnregisterEscapeHandler(owner);

        public bool EscapeConsumedThisFrame => _modalRouter.EscapeConsumedThisFrame;

        // For menu-phase OnGUI handlers that intentionally own Escape (main menu/setup) so a
        // later view in the same frame cannot act on the same press.
        public void MarkEscapeConsumedThisFrame() => _modalRouter.MarkEscapeConsumedThisFrame();

        // The one Escape decision point. Every input/UI layer calls HandleEscapeOnce from its
        // Update; the first caller resolves the press for the whole frame. Menu-phase views
        // (MainMenuView / CustomBattleSetupView) keep their own intentional OnGUI behaviour.
        public bool HandleEscapeOnce()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return false;
            return TryResolveEscape();
        }

        // Test/input seam for callers that already sampled the key; still once per frame.
        public bool TryResolveEscape() => _modalRouter.TryResolveEscape(MenuVisible, Flow != null);

        private CommanderAI _commanderA, _commanderB;
        private BattlefieldSceneryView _scenery;
        private int _lastBreachCount;
        private Light _sun;
        private DeploymentBoundaryView _deploymentBoundary;

        public LanMultiplayerSession Multiplayer { get; private set; } = new LanMultiplayerSession();
        public bool IsMultiplayer => Multiplayer != null && Multiplayer.IsInBattle;
        private int _mpSimTick;

        public event System.Action OnBattleChanged;
        public event System.Action OnSelectionChanged;

        // Safety net: if the open scene has no BattleBootstrap, create one so the battle is
        // playable in any scene (including a bare empty scene).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (Object.FindAnyObjectByType<BattleBootstrap>() == null)
                new GameObject("Battle").AddComponent<BattleBootstrap>();
        }

        private void Awake()
        {
            InitControlGroups();
            Multiplayer.OnBattleStartReceived += StartMultiplayerBattle;
            Ticker = gameObject.AddComponent<SimulationTicker>();
            Ticker.CanTick = () =>
            {
                if (MenuVisible || Flow == null) return true;
                // In multiplayer the lockstep gate runs from the first tick of the battle:
                // turn 0 must only ever be applied once both sides sent it. Deployment is
                // frozen by the stopped clock, never by skipping the gate here.
                if (!IsMultiplayer) return true;
                return Multiplayer.PrepareTick(Sim, _mpSimTick);
            };
            Ticker.OnTick = dt =>
            {
                if (MenuVisible || Flow == null || !Flow.IsBattle()) return;
                if (IsMultiplayer) _mpSimTick++;
                _commanderA?.Tick(dt);
                _commanderB?.Tick(dt);
                Sim.Tick(dt);
                Flow.Tick(dt);
                _plannedShapes.Clear();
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
            var sfxGo = new GameObject("BattleSfx");
            sfxGo.transform.SetParent(transform, false);
            sfxGo.AddComponent<BattleSfxPlayer>();
            var ramGo = new GameObject("SiegeRams");
            ramGo.transform.SetParent(transform, false);
            ramGo.AddComponent<SiegeRamView>();

            var shockGo = new GameObject("AreaShock");
            shockGo.transform.SetParent(transform, false);
            shockGo.AddComponent<AreaShockView>();

            var previewGo = new GameObject("FormationPreview");
            previewGo.transform.SetParent(transform, false);
            Preview = previewGo.AddComponent<FormationPreviewView>();

            var camGo = new GameObject("Battle Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(transform, false);
            camGo.AddComponent<Camera>();
            Camera = camGo.AddComponent<RtsCamera>();
            // No AudioListener here: MusicPlayer (DontDestroyOnLoad) hosts the single active
            // listener so menu music is audible before a battle camera exists.

            EnsureLight();
            BuildBattle();

            if (EnableDebugInput) gameObject.AddComponent<SimpleBattleInput>();
            if (IsMultiplayer) Multiplayer.Disconnect();
            Camera.gameObject.SetActive(false);
            Created?.Invoke(this);
            // Views created by the Created callback must see the initial battle/selection state.
            OnBattleChanged?.Invoke();
            OnSelectionChanged?.Invoke();
        }

        private void EnsureLight()
        {
            var existing = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            foreach (var l in existing)
                if (l.type == LightType.Directional) { _sun = l; return; }
            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(transform, false);
            var sun = _sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.08f;
            // Soft shadows with tight bias so soldiers, walls and trees stay crisply
            // grounded on the terrain without shadow detachment. Cascade count,
            // distance and resolution come from the user's shadow-quality setting
            // (DisplaySettingsApplier) — never overridden here.
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.86f;
            sun.shadowBias = 0.018f;
            sun.shadowNormalBias = 0.22f;
            sun.shadowNearPlane = 0.4f;
            DisplaySettingsApplier.ApplyShadowQuality();
            lightGo.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.56f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.48f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.25f, 0.21f);
        }

        private void ApplyDaylight(WeatherState weather)
        {
            var sky = Color.Lerp(weather.SkyColor, weather.FogColor, 0.28f);
            // One continuous sun arc driven by the battle clock: golden-hour low sun at dawn/dusk,
            // bright Mediterranean sun at noon, cool readable moonlight at night.
            float sunUp = Mathf.Clamp01(Mathf.Sin((weather.TimeOfDay - 6f) / 12f * Mathf.PI));
            bool isNight = sunUp <= 0.04f;
            float golden = isNight ? 0f : Mathf.Clamp01(1f - Mathf.Abs(sunUp - 0.35f) * 2.2f);
            float pitch = isNight ? 28f : Mathf.Lerp(16f, 64f, sunUp);
            var noonSun = new Color(1.00f, 0.96f, 0.88f);
            var goldenSun = new Color(1.00f, 0.72f, 0.42f);
            var moonLight = new Color(0.58f, 0.68f, 0.88f);
            var sunColor = isNight ? moonLight : Color.Lerp(noonSun, goldenSun, golden);
            float brightness = isNight ? 0.52f : Mathf.Lerp(0.84f, 1.14f, sunUp);
            sky = isNight
                ? Color.Lerp(new Color(0.08f, 0.11f, 0.20f), sky, 0.35f)
                : Color.Lerp(sky, new Color(0.86f, 0.60f, 0.40f), golden * 0.38f);
            if (_sun != null)
            {
                _sun.transform.rotation = Quaternion.Euler(pitch, weather.LightYawDeg, 0f);
                _sun.color = Color.Lerp(sunColor, sky, Mathf.Clamp01(weather.FogDensity * 1.3f));
                _sun.intensity = brightness * Mathf.Lerp(0.78f, 1f, weather.LightEnergy);
                _sun.shadowStrength = Mathf.Lerp(0.86f, 0.34f, Mathf.Clamp01(weather.FogDensity * 1.4f));
            }
            // Rome II trilight ambient: cool sky bounce, warm horizon, grounded earthy underside.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.18f, 0.23f, 0.34f), new Color(0.52f, 0.58f, 0.68f), sunUp);
            RenderSettings.ambientEquatorColor = isNight
                ? new Color(0.18f, 0.20f, 0.28f)
                : Color.Lerp(new Color(0.56f, 0.50f, 0.42f), new Color(0.68f, 0.48f, 0.34f), golden);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.12f, 0.12f, 0.15f), new Color(0.30f, 0.26f, 0.21f), sunUp);
            Camera.GetComponent<Camera>().backgroundColor = sky;
        }

        public void BuildBattle()
        {
            MapDef = BattlefieldCatalog.Get(Map) ?? BattlefieldCatalog.Get("grassland");
            // Hold Ground always plays around a central 4-entrance fort — never a city map.
            if (Rules.Mode == BattleMode.HoldGround)
            {
                if (MapDef.HasObjective) MapDef = BattlefieldCatalog.Get("grassland");
                BattlefieldCatalog.ApplyHoldGroundFort(MapDef);
            }

            Sim = new BattleSimulation();
            Sim.SetupBattlefield(MapDef);
            if (WeatherOverride >= 0) Sim.Services.Weather.Setup((WeatherState.Preset)WeatherOverride);

            Vector2 zoneA = MapDef.DeploymentZoneA;
            Vector2 zoneB = MapDef.DeploymentZoneB;
            Vector2 halfA = MapDef.DeploymentHalfExtent;
            Vector2 halfB = MapDef.DeploymentHalfExtent;
            int siegeAttacker = Rules.SiegeAttackerTeam == 1 ? 1 : 0;
            bool isCitySiege = Rules.Mode == BattleMode.CitySiege && MapDef.HasObjective;
            if (isCitySiege)
            {
                // City Siege: defenders deploy INSIDE the city walls; attackers deploy OUTSIDE.
                Vector2 insideCenter = MapDef.ObjectivePosition;
                Vector2 insideHalf = new Vector2(18f, 18f);
                if (siegeAttacker == 0)
                {
                    zoneB = insideCenter;
                    halfB = insideHalf;
                    MapDef.DeploymentZoneB = insideCenter;
                }
                else
                {
                    zoneA = insideCenter;
                    halfA = insideHalf;
                    MapDef.DeploymentZoneA = insideCenter;
                }
            }
            Vector2 faceA = (zoneB - zoneA);
            if (faceA.sqrMagnitude < 0.0001f) faceA = new Vector2(1f, 0f);
            faceA.Normalize();
            Vector2 faceB = -faceA;

            string presetA = ResolvePreset(FactionA, PresetA);
            string presetB = ResolvePreset(FactionB, PresetB);
            var specs = new List<FormationSpec>();
            specs.AddRange(_rosterA == null
                ? BattleFlow.PresetSpecs(FactionA, presetA, 0, zoneA, faceA, halfA)
                : BattleFlow.CompositionSpecs(ArmyPresets.GetFaction(FactionA), _rosterA, 0, zoneA, faceA, halfA));
            specs.AddRange(_rosterB == null
                ? BattleFlow.PresetSpecs(FactionB, presetB, 1, zoneB, faceB, halfB)
                : BattleFlow.CompositionSpecs(ArmyPresets.GetFaction(FactionB), _rosterB, 1, zoneB, faceB, halfB));
            if (isCitySiege && Sim.Services != null && Sim.Services.Terrain != null)
            {
                // Snap inside-city defender anchors to passable streets/courtyard cells.
                for (int i = 0; i < specs.Count; i++)
                {
                    if (specs[i].Team == siegeAttacker) continue;
                    var sp = specs[i];
                    sp.Anchor = Sim.Services.Terrain.NearestPassable(sp.Anchor, 28f, 1.5f);
                    specs[i] = sp;
                }
            }
            EnsureDistinctTeamColors(specs);

            if (specs.Count == 0)
                Sim.SetupDefault();
            else
                Sim.Setup(new UnitDefinition(), specs.ToArray());

            Sim.EnableNavigation();
            if (isCitySiege && Sim.Siege != null)
            {
                Vector2 attackerZone = siegeAttacker == 0 ? zoneA : zoneB;
                int ramCount = Mathf.Clamp(Rules.SiegeRams, 0, BattleRules.MaxSiegeRams);
                Sim.Siege.SetupRams(siegeAttacker, ramCount, attackerZone);
            }
            Sim.Combat.EmitEvents = false;
            Sim.Projectiles.EmitEvents = false;
            Sim.Morale.EmitEvents = false;

            Clock = Sim.Services.Clock;
            Clock.GameSpeed = 1f;
            Ticker.Clock = Clock;

            Flow = new BattleFlow();
            bool mapFlag = (Rules.Mode == BattleMode.CitySiege || Rules.Mode == BattleMode.HoldGround) && MapDef.HasObjective;
            Flow.Setup(Sim, Clock, Rules,
                mapFlag ? MapDef.ObjectivePosition : Vector2.zero, mapFlag);
            Flow.Start();
            if (IsMultiplayer)
            {
                _commanderA = null;
                _commanderB = null;
            }
            else
            {
                _commanderA = IsPlayerTeam(0) ? null : CreateCommander(0, zoneA);
                _commanderB = IsPlayerTeam(1) ? null : CreateCommander(1, zoneB);
            }

            var weather = Sim.Services.Weather.State;
            // Start the clock at the map's own light: Dawn (7.5h) = warm sunrise, Noon (12.5h) =
            // bright Mediterranean sun, Dusk (16.7h) = golden-hour sunset (never 18h = pitch black!),
            // Night (23h) = moonlit assault.
            Sim.Services.Weather.SetTimeOfDay(MapDef.Daylight switch
            {
                BattlefieldDefinition.DaylightPreset.Dawn => 7.5f,
                BattlefieldDefinition.DaylightPreset.Dusk => 16.7f,
                BattlefieldDefinition.DaylightPreset.Night => 23f,
                _ => 12.5f,
            });
            Terrain.Build(Sim.Services.Terrain, Sim.Services.Effects, MapDef, weather);
            ApplyDaylight(weather);
            if (_scenery == null)
            {
                var sceneryGo = new GameObject("BattlefieldScenery");
                sceneryGo.transform.SetParent(transform, false);
                _scenery = sceneryGo.AddComponent<BattlefieldSceneryView>();
            }
            _lastBreachCount = Sim.Siege != null ? Sim.Siege.BreachEvents.Count : 0;
            _scenery.Rebuild(MapDef, Sim.Services.Terrain, Sim.Services.Effects, weather);
            if (_deploymentBoundary == null) _deploymentBoundary = gameObject.AddComponent<DeploymentBoundaryView>();
            _deploymentBoundary.Rebuild(this);
            Camera.HalfExtent = Sim.Services.Terrain.HalfExtent;
            Camera.FrameZone(PlayerDeploymentCenter, MapDef.DeploymentHalfExtent);

            // Apply persisted settings (camera speeds, volume, edge scroll).
            GameSettings.Apply(this);
            if (IsMultiplayer) Clock.GameSpeed = 1f;
            else if (GameSettings.StartPaused) Clock.GameSpeed = 0f;

            // Ensure the enemy and own-formation hover feedback views exist.
            if (GetComponent<EnemyHoverView>() == null) gameObject.AddComponent<EnemyHoverView>();
            if (GetComponent<FriendlyHoverView>() == null) gameObject.AddComponent<FriendlyHoverView>();

            // RTW-style floating banners over living formations (draw-only IMGUI, never
            // consumes clicks; toggle via FormationBannerView.ShowBanners until wired into
            // GameSettings by its owning slice).
            if (GetComponent<FormationBannerView>() == null) gameObject.AddComponent<FormationBannerView>();
            if (GetComponent<FormationFlagView>() == null) gameObject.AddComponent<FormationFlagView>();

            // Rome II-style battle notifications (gate breaches, routs, general deaths, army
            // breaks) feed the HUD notifier strip and the intelligent-zoom camera jump.
            if (GetComponent<BattleEventFeed>() == null) gameObject.AddComponent<BattleEventFeed>();

            SelectedFormation = -1;
            _selected.Clear();
            InitControlGroups();
            _plannedShapes.Clear();
            GestureActive = false;
            GestureDragActive = false;
            FormationGestureActive = false;
            // A rebuilt/new battle must not inherit a modal gate from the previous one.
            ClearModals();
            OnBattleChanged?.Invoke();
            OnSelectionChanged?.Invoke();
        }

        private CommanderAI CreateCommander(int team, Vector2 rear)
        {
            var commander = new CommanderAI();
            commander.Setup(Sim, team, 8008UL);
            commander.Configure(Flow, rear);
            return commander;
        }

        private static string ResolvePreset(string factionId, string requested)
        {
            if (!string.IsNullOrEmpty(requested)) return requested;
            FactionDefinition f = ArmyPresets.GetFaction(factionId);
            if (f != null && f.Presets.Count > 0) return f.Presets[0].PresetName;
            return "";
        }

        // The two armies must always be tellable apart at a glance. Different factions already
        // carry distinct colours, but a mirror match (Rome vs Rome) or two similar palettes would
        // otherwise render both sides identically. When the team colours are too close, rotate
        // team 1 to the complementary hue so the sides stay readable in every matchup.
        private static void EnsureDistinctTeamColors(List<FormationSpec> specs)
        {
            Color c0 = Color.white, c1 = Color.white;
            bool has0 = false, has1 = false;
            for (int i = 0; i < specs.Count; i++)
            {
                if (specs[i].Team == 0 && !has0) { c0 = specs[i].Color; has0 = true; }
                else if (specs[i].Team == 1 && !has1) { c1 = specs[i].Color; has1 = true; }
            }
            if (!has0 || !has1) return;
            float dr = c0.r - c1.r, dg = c0.g - c1.g, db = c0.b - c1.b;
            if (Mathf.Sqrt(dr * dr + dg * dg + db * db) >= 0.35f) return;
            Color.RGBToHSV(c0, out float h, out float s, out float v);
            Color alt = Color.HSVToRGB(Mathf.Repeat(h + 0.5f, 1f), Mathf.Max(0.55f, s), Mathf.Max(0.6f, v));
            for (int i = 0; i < specs.Count; i++)
                if (specs[i].Team == 1) specs[i].Color = alt;
        }

        private void Update()
        {
            if (Multiplayer == null || !Multiplayer.IsActive) return;
            Multiplayer.Poll(Time.unscaledDeltaTime);
            if (Sim != null && Multiplayer.IsInBattle)
            {
                while (Multiplayer.TryDequeueDeployOrder(out NetOrder ord))
                    LanMultiplayerSession.ApplyNetOrder(Sim, ord);
                if (Multiplayer.ConsumeRemoteBeginBattle() && Flow != null && Flow.IsDeploy())
                    BeginBattleLocal();
            }
        }

        private void OnDestroy()
        {
            if (Multiplayer != null)
            {
                Multiplayer.OnBattleStartReceived -= StartMultiplayerBattle;
                Multiplayer.Dispose();
            }
        }

        public void StartMultiplayerBattle(MpMatchConfig cfg)
        {
            if (cfg == null) return;
            FactionA = cfg.FactionA;
            PresetA = cfg.PresetA;
            FactionB = cfg.FactionB;
            PresetB = cfg.PresetB;
            Map = cfg.MapId;
            WeatherOverride = cfg.Weather;
            _rosterA = null;
            _rosterB = null;
            Rules = new BattleRules
            {
                Mode = (BattleMode)cfg.Mode,
                Difficulty = BattleDifficulty.Standard,
                PlayerTeam = Multiplayer.LocalTeam,
                TimeLimitSeconds = cfg.TimeLimitSeconds,
                SiegeAttackerTeam = cfg.SiegeAttackerTeam,
                SiegeRams = cfg.SiegeRams,
            };
            _mpSimTick = 0;
            MenuVisible = false;
            if (Camera != null) Camera.gameObject.SetActive(true);
            BuildBattle();
        }

        private void SubmitOrder(NetOrder o, bool deployImmediate = false)
        {
            if (o == null || Sim == null) return;
            if (!IsMultiplayer)
            {
                LanMultiplayerSession.ApplyNetOrder(Sim, o);
                return;
            }
            if (deployImmediate || (Flow != null && Flow.IsDeploy()))
            {
                LanMultiplayerSession.ApplyNetOrder(Sim, o);
                Multiplayer.SendDeployOrder(o);
            }
            else
            {
                Multiplayer.QueueBattleOrder(o);
            }
        }

        private void LateUpdate()
        {
            if (Sim != null) PruneDeadSelection();
            if (Sim != null && Sim.Siege != null && _scenery != null
                && Sim.Siege.BreachEvents.Count != _lastBreachCount)
            {
                _lastBreachCount = Sim.Siege.BreachEvents.Count;
                var breached = new HashSet<int>(Sim.Siege.BreachEvents);
                _scenery.RebuildGatesOnly(MapDef, Sim.Services.Terrain, breached);
            }
            if (!MenuVisible && Soldiers != null && Sim != null && Ticker != null)
                Soldiers.RenderSim(Sim, Ticker.InterpolationAlpha);
        }

        // ---- Public control API (used by input + UI) ----

        public void BeginBattle()
        {
            if (MenuVisible || Flow == null) return;
            if (IsMultiplayer && Flow.IsDeploy())
                Multiplayer.SendBeginBattle();
            BeginBattleLocal();
        }

        private void BeginBattleLocal()
        {
            if (Flow == null) return;
            Flow.BeginBattle();
            if (Clock != null)
            {
                if (IsMultiplayer)
                {
                    Clock.GameSpeed = 1f;
                }
                else
                {
                    GameSettings.EnsureLoaded();
                    Clock.GameSpeed = GameSettings.StartPaused ? 0f : GameSettings.ClampSpeed(GameSettings.GameSpeed);
                }
            }
            OnBattleChanged?.Invoke();
        }

        public void TogglePause()
        {
            if (MenuVisible || Flow == null || !Flow.IsBattle() || IsMultiplayer) return;
            Clock.TogglePause();
            OnBattleChanged?.Invoke();
        }

        public void SpeedUp() { if (MenuVisible || Flow == null || !Flow.IsBattle() || IsMultiplayer) return; Clock.CycleSpeedUp(); OnBattleChanged?.Invoke(); }
        public void SpeedDown() { if (MenuVisible || Flow == null || !Flow.IsBattle() || IsMultiplayer) return; Clock.CycleSpeedDown(); OnBattleChanged?.Invoke(); }

        public void Restart()
        {
            if (MenuVisible) return;
            BuildBattle();
        }

        public void SelectFormation(int fid)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            _selected.Clear();
            if (IsValidOwnLive(fid)) _selected.Add(fid);
            SyncPrimary();
            OnSelectionChanged?.Invoke();
        }

        public bool IsSelected(int fid) => _selected.Contains(fid);

        public void SelectFormations(IEnumerable<int> ids, bool additive)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            PruneDeadSelection();
            if (!additive) _selected.Clear();
            foreach (int fid in ids)
            {
                if (IsValidOwnLive(fid) && !_selected.Contains(fid)) _selected.Add(fid);
            }
            _selected.Sort();
            SyncPrimary();
            OnSelectionChanged?.Invoke();
        }

        public void AssignControlGroup(int number)
        {
            if (number < 1 || number > 9) return;
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            PruneDeadSelection();
            var group = _controlGroups[number - 1];
            group.Clear();
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (!group.Contains(fid)) group.Add(fid);
            }
            group.Sort();
            SyncPrimary();
        }

        public void RecallControlGroup(int number, bool additive)
        {
            if (number < 1 || number > 9) return;
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            var group = _controlGroups[number - 1];
            if (group.Count == 0) return;
            PruneDeadSelection();
            if (!additive) _selected.Clear();
            foreach (int fid in group)
            {
                if (IsValidOwnLive(fid) && !_selected.Contains(fid)) _selected.Add(fid);
            }
            _selected.Sort();
            SyncPrimary();
            OnSelectionChanged?.Invoke();
        }

        public bool CommitFormationOrder(Vector3 start, Vector3 end, bool drag)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return false;
            PruneDeadSelection();
            if (_selected.Count == 0) return false;

            Vector2 zone = PlayerDeploymentCenter;
            Vector2 half = MapDef.DeploymentHalfExtent;
            bool deployment = Flow.IsDeploy();

            var shapes = deployment ? null : PlannedShapesAccessor();
            var placements = new List<FormationPlacement>();
            if (!FormationOrderPlanner.Build(Sim, _selected, start, end, drag, deployment, zone, half, placements, shapes,
                PlayerTeam))
            {
                // Deployment never silently no-ops. The rigid group fit can be impossible near the
                // zone edge while single spots are fine, so fall back to per-formation clamped
                // placement (legacy OrderMoveTo behavior). A drag still applies its facing.
                if (!deployment) return false;
                float? dragYaw = null;
                if (drag)
                {
                    Vector3 d = end - start;
                    d.y = 0f;
                    if (d.sqrMagnitude > 1e-6f)
                    {
                        Vector3 right = d.normalized;
                        Vector3 fwd = new Vector3(-right.z, 0f, right.x);
                        dragYaw = Mathf.Atan2(fwd.x, fwd.z);
                    }
                }
                return DeployClampedPerFormation(end, zone, half, dragYaw);
            }

            foreach (var p in placements)
                if (!CanOrder(p.FormationId, "move")) return false;

            if (deployment)
            {
                // Immediate placement while the deployment clock is frozen (clock stays 0).
                foreach (var p in placements)
                {
                    FormationData f = Sim.FormationSystem.Formations[p.FormationId];
                    f.Yaw = p.Yaw;
                    f.PrevYaw = p.Yaw;
                    if (p.UseLineLayout) f.Layout = Layout.Line;
                    f.Files = p.Files;
                    f.BaseFiles = p.Files;
                    f.RebuildOffsets();
                    SubmitOrder(new NetOrder
                    {
                        Type = "place", FormationId = p.FormationId,
                        X = p.Anchor.x, Y = p.Anchor.y, Z = p.Anchor.z,
                        HasYaw = true, Yaw = p.Yaw
                    }, true);
                }
            }
            else
            {
                // Battle orders enqueue, applied together on the next tick. Drag also re-plans
                // layout/width/facing; plain moves preserve the original relative centers.
                foreach (var p in placements)
                {
                    if (drag && p.UseLineLayout)
                    {
                        SubmitOrder(new NetOrder { Type = "layout", FormationId = p.FormationId, Layout = (int)Layout.Line });
                        SubmitOrder(new NetOrder { Type = "width", FormationId = p.FormationId, Files = p.Files });
                        SubmitOrder(new NetOrder { Type = "move", FormationId = p.FormationId, X = p.Anchor.x, Y = p.Anchor.y, Z = p.Anchor.z, HasYaw = true, Yaw = p.Yaw });
                        RecordAcceptedDragShape(p);
                    }
                    else if (_plannedShapes.ContainsKey(p.FormationId))
                    {
                        // Normal move after a pending layout/drag keeps the queued facing and offsets.
                        SubmitOrder(new NetOrder { Type = "move", FormationId = p.FormationId, X = p.Anchor.x, Y = p.Anchor.y, Z = p.Anchor.z, HasYaw = true, Yaw = p.Yaw });
                    }
                    else
                    {
                        SubmitOrder(new NetOrder { Type = "move", FormationId = p.FormationId, X = p.Anchor.x, Y = p.Anchor.y, Z = p.Anchor.z });
                    }
                }
            }
            return true;
        }

        // Deployment-only fallback: clamp the click into the deployment zone and place each
        // selected formation individually, preserving its offset from the group centre so a
        // failed rigid fit never stacks every formation on one anchor. Returns true when at
        // least one formation moved. A dragged facing is applied to every placed formation.
        private bool DeployClampedPerFormation(Vector3 end, Vector2 zone, Vector2 half, float? yaw = null)
        {
            var forms = Sim.FormationSystem.Formations;
            var terrain = Sim.Services != null ? Sim.Services.Terrain : null;
            if (forms == null || terrain == null) return false;
            float tx = Mathf.Clamp(end.x, zone.x - half.x, zone.x + half.x);
            float tz = Mathf.Clamp(end.z, zone.y - half.y, zone.y + half.y);
            var target = new Vector2(tx, tz);
            if (!terrain.IsPassable(target)) return false;

            Vector3 mean = Vector3.zero;
            int count = 0;
            for (int k = 0; k < _selected.Count; k++)
            {
                int fid = _selected[k];
                if (fid < 0 || fid >= forms.Count || forms[fid] == null) continue;
                if (!IsPlayerTeam(forms[fid].Team) || Sim.AliveCount(fid) <= 0) continue;
                mean += forms[fid].Anchor;
                count++;
            }
            if (count == 0) return false;
            mean /= count;

            bool any = false;
            for (int k = 0; k < _selected.Count; k++)
            {
                int fid = _selected[k];
                if (fid < 0 || fid >= forms.Count || forms[fid] == null) continue;
                FormationData f = forms[fid];
                if (!IsPlayerTeam(f.Team) || Sim.AliveCount(fid) <= 0) continue;
                if (!CanOrder(fid, "move")) continue;

                var anchor = new Vector2(
                    Mathf.Clamp(target.x + f.Anchor.x - mean.x, zone.x - half.x, zone.x + half.x),
                    Mathf.Clamp(target.y + f.Anchor.z - mean.z, zone.y - half.y, zone.y + half.y));
                if (!terrain.IsPassable(anchor, BattleTerrain.AgentClearance))
                {
                    anchor = terrain.NearestPassable(anchor, 12f, BattleTerrain.AgentClearance);
                    anchor = new Vector2(
                        Mathf.Clamp(anchor.x, zone.x - half.x, zone.x + half.x),
                        Mathf.Clamp(anchor.y, zone.y - half.y, zone.y + half.y));
                    if (!terrain.IsPassable(anchor, BattleTerrain.AgentClearance)) continue;
                }
                if (yaw.HasValue)
                {
                    f.Yaw = yaw.Value;
                    f.PrevYaw = yaw.Value;
                }
                f.RebuildOffsets(); // keep current layout/files/yaw
                Vector3 wp = new Vector3(anchor.x, terrain.SampleHeight(anchor), anchor.y);
                SubmitOrder(new NetOrder
                {
                    Type = "place", FormationId = fid,
                    X = wp.x, Y = wp.y, Z = wp.z,
                    HasYaw = yaw.HasValue, Yaw = yaw ?? f.Yaw
                }, true);
                any = true;
            }
            return any;
        }

        /// <summary>
        /// Deployment anchor validation shared by army-formation and rigid-rotate: clamp into
        /// the player's zone, pull to the nearest passable cell if needed, re-clamp, and reject
        /// anchors that are still blocked. The normal deploy path already did this; these two
        /// paths could otherwise drop formations in water or outside the zone.
        /// </summary>
        private bool TryDeploymentAnchor(Vector3 desired, out Vector3 anchor)
        {
            anchor = Vector3.zero;
            var terrain = Sim != null && Sim.Services != null ? Sim.Services.Terrain : null;
            if (terrain == null || MapDef == null) return false;
            Vector2 zone = PlayerDeploymentCenter;
            Vector2 half = MapDef.DeploymentHalfExtent;
            float x = Mathf.Clamp(desired.x, zone.x - half.x, zone.x + half.x);
            float z = Mathf.Clamp(desired.z, zone.y - half.y, zone.y + half.y);
            var xz = new Vector2(x, z);
            if (!terrain.IsPassable(xz, BattleTerrain.AgentClearance))
                xz = terrain.NearestPassable(xz, 14f, BattleTerrain.AgentClearance);
            x = Mathf.Clamp(xz.x, zone.x - half.x, zone.x + half.x);
            z = Mathf.Clamp(xz.y, zone.y - half.y, zone.y + half.y);
            xz = new Vector2(x, z);
            if (!terrain.IsPassable(xz, BattleTerrain.AgentClearance)) return false;
            anchor = new Vector3(x, terrain.SampleHeight(xz), z);
            return true;
        }

        public void SetSelectionLayout(Layout layout, int files)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            if (!System.Enum.IsDefined(typeof(Layout), layout)) return;
            PruneDeadSelection();
            if (_selected.Count == 0) return;
            if (!Flow.IsDeploy())
            {
                foreach (int fid in _selected)
                {
                    if (!CanOrder(fid, "layout")) continue;
                    int clampedFiles = Mathf.Clamp(files, 1, Sim.FormationSystem.Formations[fid].MemberCount);
                    SubmitOrder(new NetOrder { Type = "layout", FormationId = fid, Layout = (int)layout });
                    SubmitOrder(new NetOrder { Type = "width", FormationId = fid, Files = clampedFiles });
                    var shape = EnsurePlannedShape(fid);
                    shape.Layout = layout;
                    shape.Files = Mathf.Clamp(files, 1, shape.MemberCount);
                    shape.RebuildOffsets();
                }
                return;
            }

            var previousLayouts = new Layout[_selected.Count];
            var previousFiles = new int[_selected.Count];
            var previousBaseFiles = new int[_selected.Count];
            var previousOffsets = new Vector2[_selected.Count][];
            Vector3 center = Vector3.zero;
            for (int i = 0; i < _selected.Count; i++)
            {
                var f = Sim.FormationSystem.Formations[_selected[i]];
                previousLayouts[i] = f.Layout;
                previousFiles[i] = f.Files;
                previousBaseFiles[i] = f.BaseFiles;
                previousOffsets[i] = f.Offsets;
                center += f.Anchor;
                f.Layout = layout;
                f.Files = Mathf.Clamp(files, 1, f.MemberCount);
                f.BaseFiles = f.Files;
                f.RebuildOffsets();
            }
            center /= _selected.Count;
            var plans = new List<FormationPlacement>();
            if (!FormationOrderPlanner.Build(Sim, _selected, center, center, false, true,
                PlayerDeploymentCenter, MapDef.DeploymentHalfExtent, plans, null, PlayerTeam))
            {
                for (int i = 0; i < _selected.Count; i++)
                {
                    var f = Sim.FormationSystem.Formations[_selected[i]];
                    f.Layout = previousLayouts[i];
                    f.Files = previousFiles[i];
                    f.BaseFiles = previousBaseFiles[i];
                    f.Offsets = previousOffsets[i];
                }
                return;
            }
            foreach (var p in plans) Sim.PlaceFormation(p.FormationId, p.Anchor);
        }

        private void InitControlGroups()
        {
            for (int i = 0; i < _controlGroups.Length; i++)
                if (_controlGroups[i] == null) _controlGroups[i] = new List<int>();
                else _controlGroups[i].Clear();
        }

        private bool IsValidOwnLive(int fid)
            => Sim != null && fid >= 0 && fid < Sim.FormationSystem.Formations.Count
               && IsPlayerTeam(Sim.FormationSystem.Formations[fid].Team) && Sim.AliveCount(fid) > 0;

        private void SyncPrimary() => SelectedFormation = _selected.Count > 0 ? _selected[0] : -1;

        private void PruneDeadSelection()
        {
            if (Sim == null) return;
            for (int i = _selected.Count - 1; i >= 0; i--)
                if (!IsValidOwnLive(_selected[i])) _selected.RemoveAt(i);
            for (int g = 0; g < _controlGroups.Length; g++)
            {
                var lst = _controlGroups[g];
                if (lst == null) continue;
                for (int i = lst.Count - 1; i >= 0; i--)
                    if (!IsValidOwnLive(lst[i])) lst.RemoveAt(i);
            }
            SyncPrimary();
        }

        public FormationData PlannedFormation(int fid)
        {
            if (Sim == null || fid < 0 || fid >= Sim.FormationSystem.Formations.Count) return null;
            var actual = Sim.FormationSystem.Formations[fid];
            if (!_plannedShapes.TryGetValue(fid, out var shape)) return actual;
            shape.Anchor = actual.Anchor;
            return shape;
        }

        internal IReadOnlyDictionary<int, FormationData> PlannedShapesAccessor()
        {
            RefreshPlannedShapeAnchors();
            return _plannedShapes;
        }

        private void RefreshPlannedShapeAnchors()
        {
            if (Sim == null || Sim.FormationSystem == null) return;
            var formations = Sim.FormationSystem.Formations;
            foreach (var kvp in _plannedShapes)
            {
                int fid = kvp.Key;
                if (fid >= 0 && fid < formations.Count)
                    kvp.Value.Anchor = formations[fid].Anchor;
            }
        }

        private FormationData EnsurePlannedShape(int fid)
        {
            if (_plannedShapes.TryGetValue(fid, out var shape)) return shape;
            var actual = Sim.FormationSystem.Formations[fid];
            shape = new FormationData
            {
                Id = actual.Id,
                Team = actual.Team,
                MemberStart = actual.MemberStart,
                MemberCount = actual.MemberCount,
                Spacing = actual.Spacing,
                Layout = actual.Layout,
                Files = actual.Files,
                Yaw = actual.Yaw,
                Offsets = actual.Offsets,
                Anchor = actual.Anchor,
            };
            _plannedShapes[fid] = shape;
            return shape;
        }

        // Record an accepted drag's pending Line geometry so subsequent plain moves preserve its yaw/offsets.
        private void RecordAcceptedDragShape(FormationPlacement p)
        {
            var shape = EnsurePlannedShape(p.FormationId);
            shape.Layout = Layout.Line;
            shape.Files = p.Files;
            shape.Yaw = p.Yaw;
            shape.RebuildOffsets();
        }

        public bool RaycastGround(Vector2 screenPos, out Vector3 world)
        {
            world = Vector3.zero;
            if (MenuVisible) return false;
            var cam = Camera != null ? Camera.GetComponent<Camera>() : UnityEngine.Camera.main;
            if (cam == null || Terrain == null || Terrain.Collider == null) return false;
            Ray ray = cam.ScreenPointToRay(screenPos);
            // Query the terrain collider directly: a global physics ray can stop on a foreign
            // collider in a host scene and turn a ground click into an elevated/wrong point.
            if (Terrain.Collider.Raycast(ray, out RaycastHit hit, 500f))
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
            int best = -1;
            float bestD = float.MaxValue;
            bool bestOwn = false;
            for (int fid = 0; fid < Sim.FormationSystem.Formations.Count; fid++)
            {
                LiveBounds b = Sim.FormationLiveBounds(fid);
                if (b.Alive == 0) continue;
                float d = Vector2.Distance(new Vector2(world.x, world.z), new Vector2(b.Center.x, b.Center.z));
                float reach = Mathf.Max(2.5f, b.Radius + 1.5f);
                if (d > reach) continue;
                bool own = IsPlayerTeam(Sim.FormationSystem.Formations[fid].Team);
                if (d < bestD || (Mathf.Approximately(d, bestD) && own && !bestOwn))
                {
                    bestD = d;
                    best = fid;
                    bestOwn = own;
                }
            }
            return best;
        }

        // Structure-index seam for siege assaults. Generous 8m reach ensures clicking anywhere
        // on tall arched gatehouses/doors from angled RTS cameras reliably targets the gate.
        public int GateAtWorld(Vector3 world)
        {
            if (Sim == null || Sim.Services == null || Sim.Services.Structures == null) return -1;
            return Sim.Services.Structures.GateIndexAt(new Vector2(world.x, world.z), 8.0f);
        }

        public bool CanOrder(int fid, string type)
        {
            if (MenuVisible || Sim == null || Flow == null || fid < 0 || fid >= Sim.FormationSystem.Formations.Count)
                return false;
            if (!IsPlayerTeam(Sim.FormationSystem.Formations[fid].Team) || Sim.AliveCount(fid) <= 0)
                return false;
            if (!Flow.CanAcceptOrder(fid, type)) return false;
            if (Flow.IsBattle() && Sim.Morale != null && Sim.Morale.IsRouting(fid))
                return type == "rally";
            return true;
        }

        public void OrderMoveTo(Vector3 world)
        {
            if (MenuVisible || Flow == null || Sim == null) return;
            if (Flow.IsDeploy())
            {
                Vector2 zone = PlayerDeploymentCenter;
                Vector2 half = MapDef.DeploymentHalfExtent;
                world.x = Mathf.Clamp(world.x, zone.x - half.x, zone.x + half.x);
                world.z = Mathf.Clamp(world.z, zone.y - half.y, zone.y + half.y);
            }
            CommitFormationOrder(world, world, false);
        }

        /// <summary>
        /// Ground right-click. A routing formation cannot be marched, so the same click rallies
        /// it to the point instead; every other selected formation moves there normally.
        /// </summary>
        public void OrderGroundPoint(Vector3 world)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            PruneDeadSelection();
            var movers = new List<int>();
            foreach (int fid in _selected)
            {
                if (!IsValidOwnLive(fid)) continue;
                if (Sim.Morale != null && Sim.Morale.IsRouting(fid))
                    SubmitOrder(new NetOrder { Type = "rally", FormationId = fid, X = world.x, Y = world.y, Z = world.z });
                else movers.Add(fid);
            }
            if (movers.Count == 0) return;
            if (movers.Count == _selected.Count)
            {
                OrderMoveTo(world);
                return;
            }
            var previous = new List<int>(_selected);
            _selected.Clear();
            _selected.AddRange(movers);
            OrderMoveTo(world);
            _selected.Clear();
            _selected.AddRange(previous);
            SyncPrimary();
        }

        /// <summary>
        /// Classify a plain ground right-click. A routing selection always receives a rally point,
        /// even when the cursor is over an enemy; otherwise an enemy click is an attack order.
        /// </summary>
        public void OrderGroundOrAttack(Vector3 world)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            PruneDeadSelection();

            // 1) Right-clicking an intact city gate steers crewed rams (even during deployment to
            //    pre-aim) and during battle orders selected assault units / auto-grabs a free ram.
            int gate = GateAtWorld(world);
            if (gate >= 0)
            {
                if (Flow.IsBattle()) { OrderAttackGate(gate); return; }
                if (Flow.IsDeploy() && HasSelectedRamCrew() && Sim.Siege != null)
                {
                    var dForms = Sim.FormationSystem.Formations;
                    foreach (int fid in _selected)
                    {
                        if (fid >= 0 && fid < dForms.Count && dForms[fid].RamId >= 0)
                            Sim.Siege.OrderSpecificRamToGate(dForms[fid].RamId, gate);
                    }
                    return;
                }
            }

            // 2) Right-clicking an uncrewed friendly battering ram with infantry selected equips it
            //    (ignoring rams left abandoned right outside a breached gate so clicking through a
            //    breach never hijacks a move order into the city).
            if (HasSelectedInfantryFormation())
            {
                int ramId = RamAtWorld(world, onlyUncrewed: true);
                if (ramId >= 0)
                {
                    var ram = Sim.Siege.Rams[ramId];
                    bool abandonedAtBreach = Sim.Siege.IsNearBreachedGate(new Vector2(ram.Position.x, ram.Position.z), 8.5f);
                    if (!abandonedAtBreach || Vector2.Distance(new Vector2(world.x, world.z), new Vector2(ram.Position.x, ram.Position.z)) <= 2.4f)
                    {
                        OrderEquipRam(ramId);
                        return;
                    }
                }
            }

            // 3) Right-clicking a wall or watchtower with ranged units selected mounts them on top.
            if (HasSelectedMissileFormation())
            {
                int mountable = MountableAtWorld(world);
                if (mountable >= 0) { OrderMountWall(mountable); return; }
            }

            int target = FormationAtWorld(world);
            var forms = Sim.FormationSystem.Formations;
            if (target >= 0 && target < forms.Count && IsOpponentTeam(forms[target].Team)
                && Sim.AliveCount(target) > 0)
            {
                bool anyCanAttack = false;
                for (int i = 0; i < _selected.Count; i++)
                {
                    if (CanOrder(_selected[i], "attack")) { anyCanAttack = true; break; }
                }
                if (anyCanAttack) OrderAttackFormation(target);
                return;
            }

            OrderGroundPoint(world);
        }

        public void OrderAttackFormation(int targetFid)
        {
            if (MenuVisible || Flow == null || !Flow.IsBattle() || Sim == null) return;
            if (targetFid < 0 || targetFid >= Sim.FormationSystem.Formations.Count) return;
            FormationData t = Sim.FormationSystem.Formations[targetFid];
            if (!IsOpponentTeam(t.Team) || Sim.AliveCount(targetFid) <= 0) return;
            PruneDeadSelection();
            Vector3 center = Sim.FormationCenter(targetFid);
            foreach (int fid in _selected)
            {
                if (!CanOrder(fid, "attack")) continue;
                Vector3 dir = center - Sim.FormationCenter(fid);
                float yaw = Mathf.Atan2(dir.x, dir.z);
                SubmitOrder(new NetOrder
                {
                    Type = "attack", FormationId = fid, TargetId = targetFid,
                    X = center.x, Y = center.y, Z = center.z, HasYaw = true, Yaw = yaw
                });
                // Record the pending attack facing so a subsequent plain-move preview keeps it.
                EnsurePlannedShape(fid).Yaw = yaw;
            }
        }

        // Siege assault order. Selected ram crews steer their rams straight at the chosen gate;
        // if an uncrewed friendly ram is nearby, the closest selected infantry automatically grabs
        // it to batter the gate while remaining melee units assault/escort.
        public void OrderAttackGate(int gateId)
        {
            if (MenuVisible || Flow == null || !Flow.IsBattle() || Sim == null) return;
            if (Sim.Services == null || Sim.Services.Structures == null) return;
            if (!Sim.Services.Structures.IsGate(gateId) || Sim.Services.Structures.IsBreached(gateId)) return;
            PruneDeadSelection();

            var forms = Sim.FormationSystem.Formations;
            bool anyCrewedSelected = false;
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (fid >= 0 && fid < forms.Count && (forms[fid].RamId >= 0 || forms[fid].PendingRamId >= 0))
                {
                    anyCrewedSelected = true;
                    break;
                }
            }

            // If no selected unit is crewing a ram yet, check for a nearby uncrewed friendly ram
            // so right-clicking a city door effortlessly picks up the ram and breaks the gate!
            int autoRamCrewFid = -1;
            int autoRamId = -1;
            if (!anyCrewedSelected && Sim.Siege != null && PlayerTeam >= 0)
            {
                float bestD = float.MaxValue;
                foreach (int fid in _selected)
                {
                    if (!CanOrder(fid, "attack_gate") || !Sim.Siege.CanCrewRam(fid)) continue;
                    Vector3 c = Sim.FormationCenter(fid);
                    int rid = Sim.Siege.NearestFreeRam(new Vector2(c.x, c.z), PlayerTeam, 55f);
                    if (rid < 0) continue;
                    float d = Vector2.Distance(new Vector2(c.x, c.z),
                        new Vector2(Sim.Siege.Rams[rid].Position.x, Sim.Siege.Rams[rid].Position.z));
                    if (d < bestD) { bestD = d; autoRamCrewFid = fid; autoRamId = rid; }
                }
            }

            if (autoRamCrewFid >= 0 && autoRamId >= 0)
            {
                Sim.Siege.OrderSpecificRamToGate(autoRamId, gateId);
                SubmitOrder(new NetOrder { Type = "equip_ram", FormationId = autoRamCrewFid, GateId = autoRamId });
            }

            foreach (int fid in _selected)
            {
                if (fid == autoRamCrewFid) continue;
                if (!CanOrder(fid, "attack_gate")) continue;
                if (fid >= Sim.FormationDefs.Count || Sim.FormationDefs[fid] == null) continue;
                bool isRamUnit = fid >= 0 && fid < forms.Count && (forms[fid].RamId >= 0 || forms[fid].PendingRamId >= 0);
                UnitDefinition def = Sim.FormationDefs[fid];
                // Any unit crewing (or marching to) a ram can target a gate; otherwise melee units assault doors.
                if (!isRamUnit && (def.IsGeneral || def.WeaponType == WeaponType.Missile)) continue;
                SubmitOrder(new NetOrder { Type = "attack_gate", FormationId = fid, GateId = gateId });
            }
        }

        public bool HasSelectedMissileFormation()
        {
            if (Sim == null || Sim.FormationDefs == null) return false;
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (fid >= 0 && fid < Sim.FormationDefs.Count && Sim.FormationDefs[fid] != null
                    && Sim.FormationDefs[fid].WeaponType == WeaponType.Missile && Sim.AliveCount(fid) > 0)
                    return true;
            }
            return false;
        }

        public bool HasSelectedMountedFormation()
        {
            if (Sim == null || Sim.FormationSystem == null) return false;
            var forms = Sim.FormationSystem.Formations;
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (fid >= 0 && fid < forms.Count && (forms[fid].GarrisonStructureId >= 0 || forms[fid].PendingGarrisonId >= 0))
                    return true;
            }
            return false;
        }

        public int MountableAtWorld(Vector3 world)
        {
            if (Sim == null || Sim.Services == null || Sim.Services.Structures == null) return -1;
            return Sim.Services.Structures.MountableIndexAt(new Vector2(world.x, world.z), 5.0f);
        }

        public void OrderMountWall(int structureId)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null || Sim.Siege == null) return;
            var structures = Sim.Services?.Structures;
            if (structures == null || !structures.IsMountable(structureId)) return;
            PruneDeadSelection();
            foreach (int fid in _selected)
            {
                if (fid < 0 || fid >= Sim.FormationDefs.Count || Sim.FormationDefs[fid] == null) continue;
                if (Sim.FormationDefs[fid].WeaponType != WeaponType.Missile) continue;
                if (Sim.FormationSystem.Formations[fid].Team != PlayerTeam) continue;
                if (Flow.IsDeploy())
                    SubmitOrder(new NetOrder { Type = "mount_wall_now", FormationId = fid, GateId = structureId }, true);
                else
                    SubmitOrder(new NetOrder { Type = "mount_wall", FormationId = fid, GateId = structureId });
                break; // 1 ranged unit per wall segment / watchtower
            }
        }

        public void OrderMountNearestWall()
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null || Sim.Services?.Structures == null) return;
            PruneDeadSelection();
            var structures = Sim.Services.Structures;
            foreach (int fid in _selected)
            {
                if (fid < 0 || fid >= Sim.FormationDefs.Count || Sim.FormationDefs[fid] == null) continue;
                if (Sim.FormationDefs[fid].WeaponType != WeaponType.Missile) continue;
                if (Sim.FormationSystem.Formations[fid].Team != PlayerTeam) continue;
                Vector3 c = Sim.FormationCenter(fid);
                int sid = structures.MountableIndexAt(new Vector2(c.x, c.z), 90f, fid);
                if (sid < 0) continue;
                if (Flow.IsDeploy())
                    SubmitOrder(new NetOrder { Type = "mount_wall_now", FormationId = fid, GateId = sid }, true);
                else
                    SubmitOrder(new NetOrder { Type = "mount_wall", FormationId = fid, GateId = sid });
            }
        }

        public void OrderDismountWall()
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null || Sim.Siege == null) return;
            PruneDeadSelection();
            Vector2 inside = MapDef != null && MapDef.HasObjective ? MapDef.ObjectivePosition : Vector2.zero;
            foreach (int fid in _selected)
            {
                if (fid < 0 || fid >= Sim.FormationSystem.Formations.Count) continue;
                if (Sim.FormationSystem.Formations[fid].Team != PlayerTeam) continue;
                if (Flow.IsDeploy())
                    SubmitOrder(new NetOrder { Type = "dismount_wall_now", FormationId = fid, X = inside.x, Z = inside.y }, true);
                else
                    SubmitOrder(new NetOrder { Type = "dismount_wall", FormationId = fid, X = inside.x, Z = inside.y });
            }
        }

        public int RamAtWorld(Vector3 world, bool onlyUncrewed = false)
        {
            if (Sim == null || Sim.Siege == null) return -1;
            return Sim.Siege.RamAtWorld(new Vector2(world.x, world.z), PlayerTeam, 5.5f, onlyUncrewed);
        }

        public bool HasSelectedInfantryFormation()
        {
            if (Sim == null || Sim.Siege == null) return false;
            for (int i = 0; i < _selected.Count; i++)
                if (Sim.Siege.CanCrewRam(_selected[i])) return true;
            return false;
        }

        public bool HasSelectedRamCrew()
        {
            if (Sim == null || Sim.FormationSystem == null) return false;
            var forms = Sim.FormationSystem.Formations;
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (fid >= 0 && fid < forms.Count && (forms[fid].RamId >= 0 || forms[fid].PendingRamId >= 0))
                    return true;
            }
            return false;
        }

        public bool HasAvailableFriendlyRam()
        {
            if (Sim == null || Sim.Siege == null) return false;
            for (int i = 0; i < Sim.Siege.Rams.Count; i++)
            {
                var r = Sim.Siege.Rams[i];
                if (r.Active && r.Team == PlayerTeam && !r.IsCrewed) return true;
            }
            return false;
        }

        public void OrderEquipRam(int ramId)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null || Sim.Siege == null) return;
            if (ramId < 0 || ramId >= Sim.Siege.Rams.Count) return;
            var ram = Sim.Siege.Rams[ramId];
            if (!ram.Active || ram.Team != PlayerTeam || ram.IsCrewed) return;
            PruneDeadSelection();

            // Pick the closest eligible selected infantry formation to crew the ram.
            int crewFid = -1;
            float bestD = float.MaxValue;
            Vector2 rp = new Vector2(ram.Position.x, ram.Position.z);
            foreach (int fid in _selected)
            {
                if (!Sim.Siege.CanCrewRam(fid)) continue;
                var form = Sim.FormationSystem.Formations[fid];
                if (form.Team != PlayerTeam || form.RamId >= 0 || form.PendingRamId >= 0) continue;
                Vector3 c = Sim.FormationCenter(fid);
                float d = Vector2.SqrMagnitude(new Vector2(c.x, c.z) - rp);
                if (d < bestD) { bestD = d; crewFid = fid; }
            }
            if (crewFid < 0) return;

            if (Flow.IsDeploy())
                SubmitOrder(new NetOrder { Type = "equip_ram_now", FormationId = crewFid, GateId = ramId }, true);
            else
            {
                SubmitOrder(new NetOrder { Type = "equip_ram", FormationId = crewFid, GateId = ramId });
                // Any other selected units escort near the ram instead of standing idle.
                int escortIdx = 0;
                foreach (int fid in _selected)
                {
                    if (fid == crewFid || !CanOrder(fid, "move")) continue;
                    float side = (escortIdx % 2 == 0 ? 1f : -1f) * (5.5f + (escortIdx / 2) * 3.5f);
                    Vector3 escortPos = ram.Position + new Vector3(Mathf.Cos(ram.Yaw) * side, 0f, -Mathf.Sin(ram.Yaw) * side);
                    SubmitOrder(new NetOrder { Type = "move", FormationId = fid, X = escortPos.x, Y = escortPos.y, Z = escortPos.z });
                    escortIdx++;
                }
            }
        }

        public void OrderEquipNearestRam()
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null || Sim.Siege == null) return;
            PruneDeadSelection();
            foreach (int fid in _selected)
            {
                if (!Sim.Siege.CanCrewRam(fid)) continue;
                var form = Sim.FormationSystem.Formations[fid];
                if (form.Team != PlayerTeam || form.RamId >= 0 || form.PendingRamId >= 0) continue;
                Vector3 c = Sim.FormationCenter(fid);
                int rid = Sim.Siege.NearestFreeRam(new Vector2(c.x, c.z), PlayerTeam);
                if (rid < 0) continue;
                if (Flow.IsDeploy())
                    SubmitOrder(new NetOrder { Type = "equip_ram_now", FormationId = fid, GateId = rid }, true);
                else
                    SubmitOrder(new NetOrder { Type = "equip_ram", FormationId = fid, GateId = rid });
                break;
            }
        }

        public void OrderDropRam()
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null || Sim.Siege == null) return;
            PruneDeadSelection();
            foreach (int fid in _selected)
            {
                if (fid < 0 || fid >= Sim.FormationSystem.Formations.Count) continue;
                if (Sim.FormationSystem.Formations[fid].Team != PlayerTeam) continue;
                if (Flow.IsDeploy())
                    SubmitOrder(new NetOrder { Type = "drop_ram_now", FormationId = fid }, true);
                else
                    SubmitOrder(new NetOrder { Type = "drop_ram", FormationId = fid });
            }
        }

        public void RemoveFromControlGroup(int number)
        {
            if (number < 1 || number > 9) return;
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            PruneDeadSelection();
            var group = _controlGroups[number - 1];
            for (int i = 0; i < _selected.Count; i++) group.Remove(_selected[i]);
        }

        public void AddToControlGroup(int number)
        {
            if (number < 1 || number > 9) return;
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return;
            PruneDeadSelection();
            var group = _controlGroups[number - 1];
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (!group.Contains(fid)) group.Add(fid);
            }
            group.Sort();
        }

        public void OrderHalt()
        {
            if (MenuVisible || Flow == null || Sim == null) return;
            PruneDeadSelection();
            foreach (int fid in _selected)
                if (CanOrder(fid, "halt")) SubmitOrder(new NetOrder { Type = "halt", FormationId = fid });
        }

        public bool FocusControlGroup(int number)
        {
            if (number < 1 || number > 9) return false;
            RecallControlGroup(number, false);
            if (_selected.Count == 0 || Sim == null) return false;
            Vector3 center = Vector3.zero;
            int n = 0;
            for (int i = 0; i < _selected.Count; i++)
            {
                LiveBounds b = Sim.FormationLiveBounds(_selected[i]);
                if (b.Alive <= 0) continue;
                center += b.Center;
                n++;
            }
            if (n == 0) return false;
            center /= n;
            if (Camera != null) Camera.FocusOn(center);
            return true;
        }

        public IReadOnlyList<int> ControlGroup(int number)
            => (number >= 1 && number <= 9 && _controlGroups[number - 1] != null)
                ? _controlGroups[number - 1] : null;

        public int ControlGroupCount => 9;

        /// <summary>Arrange the current multi-formation selection into an army-level shape.</summary>
        public bool ApplyArmyFormation(ArmyFormation kind)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return false;
            PruneDeadSelection();
            if (_selected.Count < 2) return false;

            var placements = new List<ArmyPlacement>();
            if (!ArmyFormationPlanner.Build(Sim, _selected, kind, placements, ArmyFormationPlanner.DefaultGap,
                null, null, PlayerTeam)) return false;
            for (int i = 0; i < placements.Count; i++)
                if (!CanOrder(placements[i].FormationId, "move")) return false;

            bool deployment = Flow.IsDeploy();
            for (int i = 0; i < placements.Count; i++)
            {
                ArmyPlacement p = placements[i];
                Vector3 anchor = p.Anchor;
                if (deployment)
                {
                    if (!TryDeploymentAnchor(anchor, out Vector3 placed)) continue;
                    FormationData f = Sim.FormationSystem.Formations[p.FormationId];
                    f.Yaw = p.Yaw;
                    f.PrevYaw = p.Yaw;
                    Sim.PlaceFormation(p.FormationId, placed);
                }
                else
                {
                    Sim.EnqueueMoveFacing(p.FormationId, anchor, p.Yaw);
                    EnsurePlannedShape(p.FormationId).Yaw = p.Yaw;
                }
            }
            return true;
        }

        /// <summary>
        /// Rotate the selected formations. rigid=false turns each unit in place; rigid=true
        /// orbits every anchor around the group centre (Ctrl+R).
        /// </summary>
        public bool RotateSelection(float deltaYaw, bool rigid)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return false;
            PruneDeadSelection();
            if (_selected.Count == 0) return false;

            if (rigid && _selected.Count > 1)
            {
                var placements = new List<ArmyPlacement>();
                if (!ArmyFormationPlanner.RotateGroup(Sim, _selected, deltaYaw, placements, null, PlayerTeam)) return false;
                for (int i = 0; i < placements.Count; i++)
                    if (!CanOrder(placements[i].FormationId, "move")) return false;

                bool deployment = Flow.IsDeploy();
                for (int i = 0; i < placements.Count; i++)
                {
                    ArmyPlacement p = placements[i];
                    if (deployment)
                    {
                        if (!TryDeploymentAnchor(p.Anchor, out Vector3 placed)) continue;
                        FormationData f = Sim.FormationSystem.Formations[p.FormationId];
                        f.Yaw = p.Yaw;
                        f.PrevYaw = p.Yaw;
                        Sim.PlaceFormation(p.FormationId, placed);
                    }
                    else
                    {
                        Sim.EnqueueMoveFacing(p.FormationId, p.Anchor, p.Yaw);
                        EnsurePlannedShape(p.FormationId).Yaw = p.Yaw;
                    }
                }
                return true;
            }

            bool any = false;
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (!CanOrder(fid, "rotate")) continue;
                any = true;
                if (Flow.IsDeploy())
                {
                    FormationData f = Sim.FormationSystem.Formations[fid];
                    f.Yaw += deltaYaw;
                    f.PrevYaw = f.Yaw;
                    // Rotation in place keeps the anchor, but still validate it before
                    // re-submitting it to PlaceFormation.
                    Sim.PlaceFormation(fid, TryDeploymentAnchor(f.Anchor, out Vector3 placed)
                        ? placed : f.Anchor);
                }
                else
                {
                    Sim.EnqueueRotate(fid, deltaYaw);
                    EnsurePlannedShape(fid).Yaw += deltaYaw;
                }
            }
            return any;
        }

        // Rome II selection stepping: select the next/previous living friendly formation
        // without moving the camera (Tab keeps its focus jump).
        public bool HudHidden { get; set; }

        public bool SelectNextFriendly(int direction)
        {
            if (MenuVisible || Flow == null || Flow.IsEnd() || Sim == null) return false;
            PruneDeadSelection();
            var forms = Sim.FormationSystem.Formations;
            int n = forms.Count;
            if (n == 0) return false;
            int dir = direction < 0 ? -1 : 1;
            int start = _selected.Count > 0 ? _selected[_selected.Count - 1] : (dir < 0 ? 0 : -1);
            for (int step = 1; step <= n; step++)
            {
                int fid = ((start + dir * step) % n + n) % n;
                if (IsPlayerTeam(forms[fid].Team) && Sim.AliveCount(fid) > 0)
                {
                    SelectFormations(new[] { fid }, false);
                    return true;
                }
            }
            return false;
        }

        // Rome II camera jumps: Home pans to the general (falling back to the selection),
        // End pans to the selection centroid, N jumps to the latest battle event.
        public bool FocusGeneral()
        {
            if (Camera == null || Sim == null || Sim.Morale == null) return false;
            int gfid = Sim.Morale.GeneralFormation(PlayerTeam);
            if (gfid >= 0 && Sim.AliveCount(gfid) > 0)
            {
                Camera.FocusOn(Sim.FormationCenter(gfid));
                return true;
            }
            return FocusSelection();
        }

        public bool FocusSelection()
        {
            if (Camera == null || Sim == null) return false;
            PruneDeadSelection();
            if (_selected.Count == 0) return false;
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < _selected.Count; i++)
            {
                int fid = _selected[i];
                if (Sim.AliveCount(fid) > 0)
                {
                    sum += Sim.FormationCenter(fid);
                    count++;
                }
            }
            if (count == 0) return false;
            Camera.FocusOn(sum / count);
            return true;
        }

        public bool FocusLatestEvent()
        {
            if (Camera == null) return false;
            BattleEventFeed feed = GetComponent<BattleEventFeed>();
            if (feed == null) return false;
            Vector3? pos = feed.LatestPosition;
            if (pos == null) return false;
            Camera.FocusOn(pos.Value);
            return true;
        }

        /// <summary>Forgiving enemy pick: live bounds + pad, used by hover and right-click.</summary>
        public int EnemyAtWorld(Vector3 world, float pad = 3.5f)
        {
            if (Sim == null || Sim.FormationSystem == null) return -1;
            int best = -1;
            float bestD = float.MaxValue;
            var forms = Sim.FormationSystem.Formations;
            for (int fid = 0; fid < forms.Count; fid++)
            {
                if (forms[fid] == null || !IsOpponentTeam(forms[fid].Team)) continue;
                LiveBounds b = Sim.FormationLiveBounds(fid);
                if (b.Alive == 0) continue;
                float d = Vector2.Distance(new Vector2(world.x, world.z), new Vector2(b.Center.x, b.Center.z));
                float reach = Mathf.Max(3f, b.Radius + pad);
                if (d <= reach && d < bestD) { bestD = d; best = fid; }
            }
            return best;
        }
    }
}