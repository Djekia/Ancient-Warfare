# Interface contract: current shared APIs

Source audit: **2026-11-13**. These are selected current declarations, not a request to reimplement existing classes. Read the owning source before changing callers. Namespace is `AncientWarfare.Sim` unless noted; math types come from UnityEngine. `Vector2.y` is world Z; simulation yaw/facings and terrain slopes are radians. Camera Euler angles are degrees. See [AI onboarding](AI_ONBOARDING.md) for ownership, runtime flow, limitations and verification.

## UnitDefinition  (Data layer, `AncientWarfare.Data`, plain class)
Enums: `WeaponType { Sword, Spear, Axe, Missile, Lance }`,
`ShieldType { None, Light, Heavy }`, `UnitClass { Infantry, Cavalry, Archer }`.
Public fields (defaults): `string UnitName="Soldier"; int UnitSize=20; float Health=100,
Attack=10, Defense=8, Armor=5, Morale=60, Speed=3, Fatigue=100, ChargeStrength=5,
WeaponRange=1.2f, Mass=1, Discipline=1; int Experience=0, MissileAmmo=0;
float ProjectileSpeed=18, FireCooldown=1.5f; bool IsGeneral=false;
WeaponType WeaponType=Sword; ShieldType Shield=Light; UnitClass UnitClass=Infantry;
int Files=10; float Spacing=1.2f;`

## FormationData  (Sim, `Assets/Sim/Formations/FormationData.cs`)
`enum Layout { Line, Column, Square, Wedge, Loose }`
Fields: `int Id; Vector3 Anchor, PrevAnchor, Velocity; float Yaw, PrevYaw;
Layout Layout; int Files=10; float Spacing=1.2f; Vector2[] Offsets;
int MemberStart, MemberCount; Vector3 OrderTarget; bool HasOrder, FaceTravel; int AttackTargetId=-1;
Vector3[] Path; int PathIndex; float Speed=3, NavRetryTimer; bool HoldFormation;
float Cohesion=1; Color Color=Color.white; int Team=-1;`
Methods: `void RebuildOffsets(); Vector3 RenderAnchor(float alpha);
float RenderYaw(float alpha); float RenderHeading(float alpha);
Vector3 Right(); Vector3 Forward(); Vector3 WorldSlot(int localSlot);`
`Right()=(cos yaw,0,-sin yaw)`, `Forward()=(sin yaw,0,cos yaw)`.

## FormationSystem  (Sim, `Assets/Sim/Formations/FormationSystem.cs`)
Fields: `List<FormationData> Formations; Vector3[] WorldSlots; SoldierStore Soldiers;
BattleTerrain Terrain; TerrainEffects ServicesEffects; NavQuery NavQuery;`
Const: `CohesionTolerance=2f, ArriveDist=0.25f`.
Methods: `void Setup(SoldierStore store, BattleTerrain ground); void SnapshotPrevious();
bool IsFriendly(int aFid, int bFid); void SyncAnchorToLive(int fid, float dt);
void Tick(float dt);`
`IsFriendly`: same id ⇒ true; both Team>=0 ⇒ Team equal; else non-white Color approx equal.

## BattleTerrain  (Sim, `Assets/Sim/Terrain/BattleTerrain.cs`)
Const `AgentClearance=1.2f`. Fields: `float HalfExtent=150; int GridSize=301;` (v1.6: world spans [-150,+150], 1 m cells; was 90/181, then 60/121)
float MaxPassableSlope=40f*Mathf.Deg2Rad; float[] Heights; byte[] Blocked;` (row-major gz*GridSize+gx). `SampleSlope` returns radians.
Methods: `float CellSize(); Vector2 GridToWorldXZ(int gx,int gz);
Vector2 WorldToGrid(Vector2 world); void SetFlat(); void SetHeight(int gx,int gz,float h);
void GenerateHills(int seed,float amplitude=2); float SampleHeight(Vector2 world);
Vector3 SampleNormal(Vector2 world); float SampleSlope(Vector2 world);
bool BlockedAt(Vector2 world); bool IsPassable(Vector2 world,float clearance=0);
void BlockRect(Vector2 min,Vector2 max); void BlockCircle(Vector2 center,float radius);
void ClearBlocked(); Vector2 ClampToBounds(Vector2 world,float margin=0);
Vector2 NearestPassable(Vector2 world,float maxRadius=12,float clearance=0);`

## TerrainEffects  (Sim, `Assets/Sim/Terrain/TerrainEffects.cs`)
`GridSize=301, HalfExtent=150` mirror `BattleTerrain`; `SpeedMultiplier(Vector2 worldXZ)` is the surface speed hook (nullable reference).

## NavQuery  (Sim, `Assets/Sim/Navigation/NavQuery.cs`)
`NavQuery(BattleTerrain ground=null); void SetTerrain(BattleTerrain ground);
Vector3 ClosestPoint(Vector3 world); Vector3[] GetPath(Vector3 from, Vector3 to);`
Navigation checks the exact world-space segment first. Blocked routes use deterministic eight-neighbor BFS without diagonal corner cutting, then merge clear legs. Without terrain the result is `{ from, to }`; an unreachable destination returns an empty array.

## DamageResolver  (Sim, `Assets/Sim/Combat/DamageResolver.cs`, static)
`int ArcIndex(Vector3 dPos,float dFacing,Vector3 aPos);` (0 front/1 side/2 rear)
`string ArcFor(...); float BlockChance(UnitDefinition d,int arc);
float DamageFor(UnitDefinition a,UnitDefinition d,int arc);
float HitChance(UnitDefinition a,UnitDefinition d,float cohesion);`
Constants: FrontCos=0.5, RearCos=-0.5, HitMin=0.15, HitMax=0.95, ArmorK=20.
(Use int arc internally; string ArcFor only for tests/debug.)

## BattleSimulation: authoritative setup and state

Owner: `Assets/Sim/BattleSimulation.cs`.

```csharp
void Setup(UnitDefinition def, FormationSpec[] specs, BattleTerrain terrain = null)
void SetupDefault()
void SetupBattlefield(BattlefieldDefinition def)
void SetupBattlefieldPreset(string mapName)
void EnableNavigation()
void PlaceFormation(int fid, Vector3 target)
void Tick(float dt)
int AliveCount(int formationId)
Vector3 FormationCenter(int fid)
float FormationLiveRadius(int fid, Vector3 center)
LiveBounds FormationLiveBounds(int fid)
Color FormationColorFor(int soldierId)
List<Dictionary<string, object>> DrainEvents()
```

Public state: `Services`, `Soldiers`, `FormationSystem`, `Steering`, `Spatial`, `Combat`, `Projectiles`, `Morale`, `UnitDef`, `FormationDefs` (`List<UnitDefinition>`), `NavQuery`.

`FormationSpec` is a class in the same file: `Vector3 Anchor; float Yaw=0; int Team=-1; Color Color=Color.white; UnitDefinition Def=null; string UnitName="";`. A spec's non-null Def overrides the fallback def passed to Setup. `LiveBounds` has `Vector3 Center; float Radius; int Alive;`; centers are ground-plane values with Y=0.

There is **no** `Setup(specs)` overload, `BattleSimulation.Flow` or `IsBattle` property. The host owns flow. Set up the battlefield before Setup when spawning onto its terrain, then enable navigation if needed. PlaceFormation updates live/previous soldier positions immediately and rebuilds the spatial grid; it does not enforce player/phase/deployment-zone permissions itself.

## BattleSimulation: queued commands

Same owner. All return void and apply in the next Tick, not during Enqueue.

```csharp
void EnqueueMove(int formationId, Vector3 target)
void EnqueueMoveFacing(int formationId, Vector3 target, float yaw)
void EnqueueAttack(int formationId, int targetId, Vector3 target, float yaw)
void EnqueueAttackGate(int formationId, int gateStructureIndex)
void EnqueueHalt(int formationId)
void EnqueueRotate(int formationId, float deltaYaw)
void EnqueueReform(int formationId)
void EnqueueSetLayout(int formationId, int layout)
void EnqueueSetWidth(int formationId, int files)
void EnqueueRally(int formationId, Vector3 point)
```

Layout is `(int)Layout` at this boundary; IDs are formation IDs, not soldier IDs. Player input uses bootstrap permission checks; internal enqueue methods are not that boundary. Runtime ordering is `ai.Tick(dt)` before `sim.Tick(dt)`; use that order in integration tests when the decision must apply in the same step. Some existing determinism tests use the reverse order consistently, delaying application until the following step.

## BattleBootstrap: session and player boundary

Owner: `Assets/Presentation/BattleBootstrap.cs`; namespace `AncientWarfare.Presentation`.

Read-only properties: Sim, Flow, Clock, Ticker, Soldiers (a SoldierRenderer, not a store), Terrain (a TerrainView), Camera (an RtsCamera, not a Camera component), MapDef, MenuVisible, CanResumeBattle. Configuration: `FactionA="rome"`, `PresetA=""`, `FactionB="carthage"`, `PresetB=""`, `Map="grassland"`, `EnableDebugInput=true`. Selection field: `SelectedFormation=-1`.

```csharp
bool StartConfiguredBattle(string factionA, string presetA, string factionB, string presetB, string map, int weather)
bool StartCustomBattle(string factionA, string presetA, string factionB, string presetB, string map, int weather, BattleRules rules, IReadOnlyList<FactionDefinition.CompositionEntry> rosterA, IReadOnlyList<FactionDefinition.CompositionEntry> rosterB)
int PlayerTeam { get; }
Vector2 PlayerDeploymentCenter { get; }
void StartNewBattle()
void ReturnToMenu()
void ResumeBattle()
void BuildBattle()
void BeginBattle()
void TogglePause()
void SpeedUp()
void SpeedDown()
void Restart()
void SelectFormation(int fid)
void SelectFormations(IEnumerable<int> ids, bool additive)
bool IsSelected(int fid)
void AssignControlGroup(int number)
void RecallControlGroup(int number, bool additive)
bool CommitFormationOrder(Vector3 start, Vector3 end, bool drag)
void SetSelectionLayout(Layout layout, int files)
FormationData PlannedFormation(int fid)
bool RaycastGround(Vector2 screenPos, out Vector3 world)
int FormationAtWorld(Vector3 world)
bool CanOrder(int fid, string type)
void OrderMoveTo(Vector3 world)
void OrderAttackFormation(int targetFid)
void OrderHalt()
```

StartCustomBattle validates catalog IDs, presets, weather, rules and custom rosters before changing the session. It requires MenuVisible and starts frozen deployment. Weather -1 uses the map default. Null rosters use presets, and custom rosters allow 1–12 formations per side. PlayerTeam is 0 for Army A, 1 for Army B, and -1 for a CPU-versus-CPU battle. StartConfiguredBattle uses the standard Army A human rules and presets. StartNewBattle creates deployment; only BeginBattle starts combat. BuildBattle is construction, not a substitute for session transitions. CanOrder requires a living player-team formation and phase acceptance. Deployment OrderMoveTo uses the player-controlled army's zone and calls immediate placement; combat moves enqueue. Menu/phase/speed gates belong to host methods.

Access simulation via `_boot.Sim.FormationSystem`, `_boot.Sim.FormationDefs`, `_boot.Sim.Soldiers`, not invented top-level bootstrap fields. Transition/speed methods return void.

Modal ownership: read-only `bool UiModalOpen`, `int ModalDepth`, `object TopModal`; `RegisterModal(object owner)`, `UnregisterModal(object owner)`, `IsModalOwner(object owner)`, `IsTopModal(object owner)`, `ClearModals()`. Do not assign a global modal boolean. `RegisterEscapeHandler(object owner, int priority, Func<bool> handler, bool handleInMenu=false)` and `UnregisterEscapeHandler(object owner)` manage prioritized consumers; `HandleEscapeOnce()` samples the physical key, while `TryResolveEscape()` resolves a sampled press once per frame. `EscapeConsumedThisFrame` / `MarkEscapeConsumedThisFrame()` coordinate menu IMGUI handling. Setup/settings own Escape first; an active gesture cancels before the pause menu opens. New battle and return-to-menu clear modal owners; nested settings closing leaves pause ownership intact.

Events: static `Action<BattleBootstrap> Created`; instance `Action OnBattleChanged`, `OnSelectionChanged`. `Func<Vector2, bool> BlocksWorldInput` receives screen coordinates. UI subscribes before scene load (`Assets/UI/BattleHudView.cs`), binds with `GetComponentInParent<BattleBootstrap>()`, and converts screen Y to GUI Y in its blocker.

## Camera lifecycle

Owner: `Assets/Presentation/RtsCamera.cs`; namespace `AncientWarfare.Presentation`.

`void ResetView()` restores focus `(0,0,0)`, distance `40`, yaw `0` and pitch `55` degrees, clears camera drag/HUD-pointer state, and immediately applies the pose with fresh smoothing and terrain clearance. `BattleBootstrap.BuildBattle` calls it after constructing the new terrain. Restart and new-map deployment reset the view; `ResumeBattle` preserves the existing pose. `FocusOn(Vector3)` changes only the clamped XZ focus, retaining zoom and rotation. Q/E orbit remains available during gameplay.

## Tactical selection and ghost destinations

Bootstrap exposes `IReadOnlyList<int> SelectedFormations`, with SelectedFormation as its primary ID, and `bool FormationGestureActive` for camera locking. SelectFormations filters/deduplicates live team 0 IDs; additive adds rather than toggles. Shift-click toggling is performed by input/cards. Groups use numbers 1–9, prune dead members and reset on a new battle; menu resume preserves them. Selection/group/order mutations reject menu and end phases.

`Assets/Sim/FormationOrderPlanner.cs` owns `FormationPlacement { int FormationId; Vector3 Anchor; float Yaw; int Files; bool UseLineLayout; }` and:

```csharp
bool Build(BattleSimulation sim, IReadOnlyList<int> ids, Vector3 start, Vector3 end, bool drag, bool deployment, Vector2 zone, Vector2 half, List<FormationPlacement> output, IReadOnlyDictionary<int, FormationData> shapes = null)
Vector3 SlotPosition(FormationData form, FormationPlacement placement, int localSlot)
```

Both planner methods are static. Build clears/fills the supplied output without changing simulation; false keeps rejected plans available for red ghosts. Plain moves preserve relative anchor offsets; drag arranges a frontage and sets Line/files/facing. It rigidly shifts the footprint into allowed bounds, checks radial anchor margin and anchor/live-slot passability (live slots use BattleTerrain.AgentClearance). Optional shapes override pending geometry, never actual team/liveness filtering. CommitFormationOrder applies the same geometry immediately in deployment or queues it in battle. Invalid plans do not replace previous orders. Deployment layout changes validate their whole footprint before committing, reverting shapes on rejection.

PlannedFormation(fid) is a read-only consumer view of queued layout/files/facing, with the current anchor; it returns the actual formation when no override exists, or null for invalid IDs. Do not mutate the returned FormationData. The palette, preview planning/rendering and commit share this effective geometry so repeated changes while paused and a plain move following a queued drag remain consistent. Overrides survive menu resume and clear after the bootstrap's fixed-tick callback or a new battle. Calling Sim.Tick directly in a test does not run that host cleanup.

`Assets/UI/CustomBattleSetupView.cs` exposes IsOpen/Open/Close/Submit; MainMenu opens it instead of directly starting Play. `Assets/UI/FormationCommandView.cs` exposes BlocksPointer(screenPoint) for the HUD's input blocker. Ghost rendering is in `Assets/Presentation/FormationPreviewView.cs`. Licensed Unity/native verification is available. Native checks cover Escape nesting, selection retention, cards, group hotkeys, layout changes, pause/speed and lifecycle transitions; held-right-drag and modifier-mouse gestures still require manual player coverage.

## Flow, clock, AI and services

Owners: `Assets/Sim/BattleFlow.cs`, `Services/GameClock.cs`, `AI/CommanderAI.cs`, `Services/SimServices.cs`.

- BattleFlow: `Setup(BattleSimulation battle, GameClock gameClock)`, `Start()`, `BeginBattle()`, `Tick(float dt)`, `IsDeploy()`, `IsBattle()`, `IsEnd()`, `CanAcceptOrder(int formationId, string orderType)`, `ResultSummary()`.
- Phase constants: `DEPLOY=0`, `BATTLE=1`, `END=2`; result fields State, Winner, Draw, Ended and EndReason. Start freezes deployment. Tick checks elimination and rout before evaluating optional time limits and Hold Ground. Timed Battle compares the surviving unrouted share of each starting army. Hold Ground tracks cumulative sole occupation within eight metres of its marker.
- ResultSummary keys: `state`, `ended`, `winner`, `draw`, `a`, `b`; each side has `team`, `formations`, `total`, `alive`, `casualties`, `routed`, `routed_formations`. As of 2026-11-12 the battle UI aggregates its own result table (ResultScreenView); ResultSummary is currently consumed by tests only.
- `BattleFlow.PresetSpecs(string factionId, string presetName, int team, Vector2 zoneCenter, Vector2 faceDir, Vector2 halfExtent)` returns `List<FormationSpec>`; faceDir is ground-plane XY interpreted as XZ. The returned specs can override `Files` to fit the rotated rank footprint in a deployment cell. A zero file count uses the unit definition's default.
- GameClock: `FIXED_DT=1f/20f`, `SPEEDS={0.5f,1f,2f,4f}`, fields TickCount/GameSpeed; `IsPaused()`, `AdvanceTick()`, `TogglePause()`, `CycleSpeedUp()`, `CycleSpeedDown()`.
- CommanderAI: `Setup(BattleSimulation sim, int team, ulong seed)`, `Tick(float dt)`; fields Team, ThinkInterval=0.75f. Configure supplies difficulty, the side’s deployment centre for retreats, and the match objective. The host ticks one commander per CPU-controlled army. The seed parameter does not affect index-based decision ties.
- SimServices owns Clock/Terrain and nullable Effects/Structures/Weather; constructor creates a clock and flat terrain. `HasBattlefield()` requires all three optional services.

## Soldier storage and effect/query boundaries

Owner: `Assets/Sim/Soldiers/SoldierStore.cs`. Store fields: Count; Vector3 arrays Positions/PrevPositions/Velocities; float arrays Facings/Hp/Morale/Fatigue; int arrays FormationIds/SlotIndices/States. `SoldierState { Forming=0, Moving=1, Fighting=2, Routing=3, Dead=4 }`.

`int Spawn(int formationId, int slotIndex, Vector3 pos, float maxHp, float baseMorale)`; `void SnapshotPrevious()`; `void Kill(int i)`; `bool IsAlive(int i)`. Kill leaves Count/indices unchanged. IsAlive expects a valid index, not arbitrary user input. MemberStart + localSlot indexes a formation member. Spawn initially copies definition-scale morale (typically 0–100); `MoraleSystem.Setup` normalizes stored soldier morale to [0,1] once. Initialized battle morale is therefore not in the definition's scale. Fatigue starts at 100 but currently has no gameplay update loop.

Owners: `Assets/Sim/Terrain/TerrainEffects.cs`, `StructureStore.cs`, `WeatherSystem.cs`.

- Effects: `SpeedMultiplier(Vector2 worldXZ)`, `FatigueDrain(Vector2 world)`, `CoverFactor(Vector2 world)`, `HighGroundBonus(Vector2 aWorld,Vector2 dWorld)`, `HighGroundMorale(Vector2 world,float baseline=0f)`.
- Structures: `Bind(BattleTerrain t,TerrainEffects e)`, `Add(BattlefieldDefinition.Structure def)`, `CoverFactorAt(Vector2 world)`, `KindCount(int kind)`, `IsGate(index)`, `GateIndexAt(Vector2 world,float reach)`, `DamageGate(index,amount,team)`, `IsBreached(index)`, `AnyBreach`, `BreachedCount`. Static structures stamp masks; siege gates are the destructible exception: reaching zero integrity clears their blocked cells and records the breaching team.
- Weather: `Setup(WeatherState.Preset preset=WeatherState.Preset.Clear)`, `SetupFromState(WeatherState s)`, `EnableDrift(int[] sequence=null)`, `Tick(float dt)`, `Visibility()`, `MissileAccuracyMult()`, `FatigueDrainMult()`, `MoraleDrain()`.
- Nullable effects/weather are injected by Setup/SetupBattlefield. A query's existence does not prove gameplay uses it; see onboarding's limitations table.

Projectile pool arrays in `Assets/Sim/Combat/ProjectileSystem.cs` are lowercase (`positions`, `prevPositions`, `velocities`, `alive`) with CapacityP; soldier arrays are PascalCase. Renderer consumes state/interpolation, not one GameObject per pooled entity.

## Actual fixed-tick order

Bootstrap callback: enemy AI → simulation → flow/result check; ticker advances the clock afterward. Inside BattleSimulation: soldier snapshot → formation snapshot → ApplyOrders → SyncHoldingMissileAnchors → FormationSystem.Tick → shared Spatial.Rebuild → Steering.Tick → Combat.Tick → Projectiles.Tick → Morale.Tick → Fatigue.Tick → optional Weather.Tick. Steering rebuilds its separation grid; morale rebuilds its pressure grid after movement. 20 Hz fixed dt = 0.05. See [runtime flow](AI_ONBOARDING.md#runtime-commands-in-simulation-state-out).