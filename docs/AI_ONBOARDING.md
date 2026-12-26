# AI onboarding: AncientWarfareUnity

Source audit: **2026-11-13**, with the implementation-status table extended for the December 2026 siege, multiplayer and model work, and again for the 2.4 Rome II camera/controls/notification pass. This guide describes the working source tree, not a release-completeness claim. Recheck source and test output when starting a task. Last full verification: **281/281 EditMode + 117/117 PlayMode tests passed** on 2026-12-12, and the Windows player builds clean from the current tree.

## Start here

This is the active Unity battle-only RTS, inspired by Rome: Total War and Rome II. The goal is richer battles without sacrificing the 20 Hz simulation or the 436+ soldier performance target. This Unity repository is the sole implementation target (the former Godot reference project was removed on 2026-11-13).

1. Read [the root entry guide](../AGENTS.md).
2. Read this guide for ownership, runtime flow and status.
3. Read only the relevant [API contract](INTERFACE_CONTRACT.md) sections and [conventions](CONVENTIONS.md), then actual source and tests.
4. Use [the worker starter](WORKER_STARTER.md) for a scoped assignment. [The design spec](DESIGN_SPEC.md) owns vision, port references and the roadmap, not the list of completed features.
5. Use [the file guide](FILE_GUIDE.md) to find out what any file or folder does - it is generated from the sources by `tools/docs/build_file_guide.py`. [Unit kits](UNIT_KITS.md) records what each unit model wears.

## Find the owner

Paths below are relative to the Unity root. An assembly arrow means "references", not runtime data direction.

| Question | Source to read |
|---|---|
| Unit statistics, factions, army compositions | `Assets/Data/UnitDefinition.cs`, `FactionDefinition.cs`, `ArmyPresets.cs`, `BalanceOverrides.cs`, `ArmyCompositionStore.cs`, `Localization.cs` (EN/RU/AZ) |
| Siege (gate integrity, battering rams, wall garrisons, tower volleys) | `Assets/Sim/SiegeSystem.cs`, `Assets/Presentation/SiegeRamView.cs` |
| LAN multiplayer (TCP lockstep session, lobby, net orders) | `Assets/Sim/Net/LanMultiplayerSession.cs`; UI `Assets/UI/MultiplayerLobbyView.cs`; wiring in `BattleBootstrap` (`Multiplayer`, `IsMultiplayer`, `StartMultiplayerBattle`) |
| Map definitions and their runtime construction | `Assets/Data/BattlefieldDefinition.cs`, `BattlefieldCatalog.cs`; `Assets/Sim/Terrain/BattlefieldBuilder.cs` |
| Authoritative state, setup, orders and tick sequence | `Assets/Sim/BattleSimulation.cs`, `Services/SimServices.cs` |
| Stable soldier storage, spatial queries and randomness | `Assets/Sim/Soldiers/SoldierStore.cs`, `Spatial/SpatialHashGrid.cs`, `Rng/SimRandom.cs` |
| Formation geometry, movement and navigation | `Assets/Sim/Formations/FormationLayout.cs`, `FormationData.cs`, `FormationSystem.cs`; `Assets/Sim/Steering.cs`, `Navigation/NavQuery.cs` |
| Melee, charge, missiles and morale | `Assets/Sim/Combat/DamageResolver.cs`, `CombatSystem.cs`, `ProjectileSystem.cs`, `MoraleSystem.cs` |
| Terrain surfaces, structures and weather queries | `Assets/Sim/Terrain/BattleTerrain.cs`, `TerrainEffects.cs`, `StructureStore.cs`, `WeatherSystem.cs`, `WeatherState.cs` |
| Phase/winner/result summary | `Assets/Sim/BattleFlow.cs` |
| Enemy decisions | `Assets/Sim/AI/CommanderAI.cs` |
| Boot/session/player permissions and the render clock | `Assets/Presentation/BattleBootstrap.cs`, `SimulationTicker.cs` |
| Rome II camera feel: zoom tilt curve, pan inertia, focus glide, tactical view, height/pitch keys | `Assets/Presentation/RtsCamera.cs` |
| Battle event notifications (breaches, routs, general deaths, army breaks) and the intelligent-zoom target | `Assets/Presentation/BattleEventFeed.cs`; HUD strip `Assets/UI/BattleEventNotifier.cs` |
| Camera, selection and player commands | `Assets/Presentation/RtsCamera.cs`, `SimpleBattleInput.cs` |
| Soldier/projectile/corpse drawing and markers | `Assets/Presentation/SoldierRenderer.cs`, `ProjectileView.cs`, `CorpseView.cs`, `SelectionRingView.cs`, `OrderMarkerView.cs`, `TerrainView.cs` |
| Menu, custom setup, formation commands, HUD/cards/results and UI attachment | `Assets/UI/MainMenuView.cs`, `CustomBattleSetupView.cs`, `PauseMenuView.cs`, `SettingsView.cs`, `FormationCommandView.cs`, `BattleHudView.cs`, `UnitCardsView.cs`, `MinimapView.cs`, `ResultScreenView.cs` |
| Tactical destination geometry and ghost rendering | `Assets/Sim/FormationOrderPlanner.cs`, `Assets/Presentation/FormationPreviewView.cs` |
| Scene creation, Windows build and instancing guard | `Assets/Editor/SceneSetup.cs`; scene `Assets/Scenes/Battle.unity` |

Assembly graph: Data → none; Sim → Data; Presentation → Sim/Data; UI → Presentation/Sim/Data; Input → Presentation/Sim/Data. `Assets/Input` currently contains its asmdef, not a separate implemented input controller. Actual input is `SimpleBattleInput` in Presentation. Math types from Unity are usable in Sim; scene objects are not.

## Runtime: commands in, simulation state out

1. `BattleBootstrap.Awake` creates the ticker, terrain/views and camera, builds a simulation, enters frozen deployment, disables the camera for the startup menu, then raises `Created`.
2. `BattleHudView.Register` subscribes before scene load. Its attachment creates the HUD, cards, results, menu, custom setup and formation command views and installs `BlocksWorldInput`. UI does not require a Presentation → UI reference.
3. The Custom Battle menu entry opens setup while retaining the frozen session. Start submits validated catalog selections through `StartCustomBattle`; Back cancels without changing the session. `StartNewBattle` hides the menu and creates fresh deployment; it does **not** begin combat. `BeginBattle` advances the flow from deployment to battle.
4. `SimulationTicker` accumulates frame time scaled by `GameSpeed`; each step is `GameClock.FIXED_DT` (0.05 seconds), with at most eight steps per frame. The bootstrap callback runs only outside the menu and during battle: **each CPU commander → simulation → flow/result check**. The ticker advances the clock after that callback.
5. Inside `BattleSimulation.Tick`, the exact order is:

```text
Soldiers.SnapshotPrevious
FormationSystem.SnapshotPrevious
ApplyOrders
SyncHoldingMissileAnchors
FormationSystem.Tick
Spatial.Rebuild
Steering.Tick
Combat.Tick
Siege.Tick (when present)
Projectiles.Tick
TickSkirmisherWithdrawal
Morale.Tick
Fatigue.Tick (when present)
Weather.Tick (when present)
```

Steering has its own separation grid; morale rebuilds its pressure grid after movement. Reordering these phases changes behavior. Charge effects produced by combat are consumed by steering on the following tick. `Siege.Tick` runs after combat and before projectiles; it owns gate integrity, battering-ram movement/swings, wall-garrison mounting, and tower volleys, and emits `BreachEvents` for presentation to drop gate meshes. `TickSkirmisherWithdrawal` peels missile-armed formations off lost melee before morale runs.

6. Presentation reads arrays and interpolates previous/current state using `Ticker.InterpolationAlpha`; soldiers, arrows and corpses are instanced, not individual scene objects. Marker views read live formation bounds/order targets.
7. Player input calls bootstrap methods, which reject unauthorized/invalid orders. Battle moves are queued; deployment moves immediately reposition soldiers within the player's deployment rectangle because no ticks run there.
8. `ReturnToMenu` freezes the clock and disables the camera. `ResumeBattle` preserves the same simulation and previous speed, including zero speed. An ended battle is not resumable; Play creates a fresh deployment. `BattleFlow` freezes the clock at a result.

Combat and projectiles own separate `SimRandom` streams (currently seeds 1234 and 6606). Commander AI accepts a seed parameter but currently uses deterministic index-based ties, not that seed. Do not invent a global seed-setting API.

## Implemented versus incomplete

| Area | Current source | Limit / future work |
|---|---|---|
| Battle flow | Deployment, elimination or rout, timed survivor share, Hold Ground, City Siege capture gated on a gate breach, restart, result summary; LAN multiplayer lockstep battles (host/join lobby, synced setup, deterministic order turns) | No campaign, economy, diplomacy or persistence; multiplayer is LAN/VPN direct-TCP only (no matchmaking, no internet relay) |
| Content | Eight factions (Rome, Carthage, Gauls, Greeks, Epirus, Seleucid, Parthia, Ptolemaic Egypt); 18 map definitions including Ruined Crossroads, Wooded Valley, Desert Outpost, Cannae, Zama, Gaugamela (walled campsite objective), Mountain Pass (defile), City Interior (street fight), four walled city battlefields (Hillfort, Walled City, Great City, Border Fort); setup selects controllers, factions, preset or custom rosters, map, weather, mode, time limit and difficulty | Newest source (siege, multiplayer, models, 2.4 camera pass) is test-verified (281/281 EditMode, 117/117 PlayMode, 2026-12-12) but two-player native playthrough is still unconfirmed |
| Combat | Melee engagement, hit/block/armor/flank math, charge damage/rearm/knockback/morale shocks, pooled missiles/ammo, routing/rally/general effects; fatigue scales melee damage and structure cover scales missile damage | Baked-model factions cycle idle/walk/attack poses (procedural fallback units use the march-bob/attack-lunge); horse leg animation is still placeholder; charge code is not a complete cavalry tactics system |
| Formations | Seven layouts (Line, Column, Square, Wedge, Loose, Phalanx, Testudo); box/Shift selection; Ctrl+1–9 save, 1–9 recall, Shift+1–9 additive recall; layout/files panel; RTW-style right-drag frontage/facing with per-formation ghost validity; rigid group destinations with terrain/deployment validation; blocked-anchor rejection; double-click selects all of type; Tab cycle focuses camera; rebindable hotkeys via Settings → Controls | New controls have managed source checks, not native mouse/keyboard verification; full formation tactics remain future work |
| CPU AI | Target distribution, ranged spacing, cavalry approaches, general escorts, rally points, objective assignment, one breaching formation in City Siege, and battering-ram crewing (`AssignGateAssault`) | Terrain is handled by existing navigation. No long-horizon campaign strategy; no ladders or artillery |
| Environment | Heightfield/passability, procedural world-scale surface detail with slope-aware rock, drifting cloud shadows and grass blade/lush variation, combined static scenery (stone, timber, foliage, rock, canvas, banner) for trees/rocks/ruins/walls/fences/towers/bridges/barricades/camps/palisades/houses/tents/gates plus seeded grass/ground-cover, surface/bridge/ford masks and weather effects; `BattlefieldCatalog.Enrich` adds a seeded camp, palisades, houses and tents to every map outside the deployment zones and meeting ground; structure cover reduces missile damage; city maps have destructible gates whose breaches clear the blocked mask and rebuild scenery; `SiegeSystem` adds battering rams (max 2, `BattleRules.MaxSiegeRams`), gate-integrity assault, tower volleys against attackers, defender gate-stiffening, and wall garrisons that fight from height | No ladders, artillery, or wall-section destruction |
| Weather/fatigue | Weather presets/drift queries; visibility scales combat/projectile engagement radii (`CombatSystem.VisibilityMult`, `ProjectileSystem.VisibilityMult`), missiles drift in wind, mud/fatigue modifiers apply; `FatigueSystem` ticks each soldier (drain fighting/moving/routing/charging, idle recovery, terrain/weather modifiers) and scales melee damage (`CombatSystem` → `FatigueSystem.MeleeDamageMult`) | Authored daylight changes battle lighting and sky tint |
| UI | Camp menu, custom setup, settings, owned pause modal, contextual Resume, direct formation/army/group tabs, Halt and explicit Restart/Main Menu/Quit; shared card/dock/minimap geometry | IMGUI rather than uGUI; latest native UI and lifecycle checks must be confirmed against the new build, not inferred from test passes |
| Rendering/performance | Procedural infantry/cavalry/archer meshes and atlas cloth, isolated per-class instancing buffers with battlefield-sized bounds (frustum-cull-safe), blobs/corpses/arrows, opaque slope-aware textured terrain and static scenery; ground-safe camera | A CPU benchmark or headless test cannot establish GPU FPS or native visual correctness |

Closest tests: `Assets/Tests/EditMode/FoundationTests.cs` (storage/grid/layout/math), `CombatTests.cs` (combat/charge), `DataTests.cs` (catalogs), `OrchestratorTests.cs` (orders/flow/environment/navigation), `CommanderAITests.cs`, `WeatherIntegrationTests.cs`, `FormationOrderPlannerTests.cs`, `CitySiegeTests.cs` (gates/rams/garrisons), `LanMultiplayerTests.cs` (lockstep session, net orders, loopback pipe); `Assets/Tests/PlayMode/PlayModeSmoke.cs`, `MainMenuTests.cs`, `TacticalControlsTests.cs`, `SelectionGestureTests.cs` and `CameraRome2Tests.cs` (2.4 camera feel, event feed, Rome II keybinds). Read assertions, not just names. Last full runs on the current tree (2026-12-12): **281/281 EditMode passed** and **117/117 PlayMode passed** (fresh `Logs/rome2-editmode.xml` / `Logs/rome2-playmode.xml`), and the Windows player built clean (see `CHANGELOG.md` 2.4). Two-player native playthrough over real sockets is still unconfirmed — the session tests run over an in-process loopback pipe.

## Verification (Windows / Git Bash)

Prerequisites: installed Unity **6000.6.8f1** with Windows build support, as recorded in `ProjectSettings/ProjectVersion.txt`; Test Framework **1.4.5** is in `Packages/manifest.json`. The renderer is Built-in, not URP (`ProjectSettings/GraphicsSettings.asset`); input uses the legacy Input Manager (`activeInputHandler: 0` in `ProjectSettings/ProjectSettings.asset`). Close any editor instance holding this project before a separate batch run; do not forcibly kill it.

Run these from the Unity project root. They use the existing `Logs` directory and this workstation's verified editor path. On another machine, use its installed editor location. Run tests sequentially, not against the same project concurrently.

**EditMode suite**
```bash
"C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform EditMode \
  -projectPath "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity" \
  -testResults "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-editmode.xml" \
  -logFile "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-editmode.log"
```

**PlayMode suite**
```bash
"C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform PlayMode \
  -projectPath "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity" \
  -testResults "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-playmode.xml" \
  -logFile "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-playmode.log"
```

**Focused example: commander AI**
```bash
"C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform EditMode \
  -testFilter AncientWarfare.Tests.CommanderAITests \
  -projectPath "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity" \
  -testResults "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-commander.xml" \
  -logFile "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-commander.log"
```

**Map previews** (renders one PNG per battlefield into `Logs/MapPreviews`)
```bash
"C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform PlayMode \
  -testFilter AncientWarfare.Tests.MapPreviewTests \
  -projectPath "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity" \
  -testResults "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-playmode-maps.xml" \
  -logFile "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-playmode-maps.log"
```
`MapPreviewTests` builds each battle in its own throwaway scene, renders a fixed overview camera into a 1280×720 target and asserts no blank foreground, no error-shaded pixels and at least one camp, palisade, house and tent per map. It deliberately does **not** isolate by layer mask: instanced ground cover and foliage submit on their own cached layer, so a mask drops them from the picture. Copy the PNGs out of the generated `Logs` directory before delivering them.

Never add `-quit` to `-runTests`; the asynchronous runner exits itself. Record the editor's exit code immediately, then inspect the **newly written** XML root (`result`, `total`, `passed`, `failed`) and full failure messages plus the matching log. Missing/stale XML is not a pass: inspect compilation/import/runner errors before retrying. `tools/run_tests.sh` is an older EditMode-only convenience wrapper; it prints Unity's exit but does not propagate it reliably or prove the XML is fresh.

**Windows release build** (writes/overwrites generated `Build` output)
```bash
"C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -quit \
  -projectPath "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity" \
  -executeMethod SceneSetup.BuildWindows \
  -logFile "C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity/Logs/ai-build.log"
```

The owner is `Assets/Editor/SceneSetup.cs`; output is `Build/AncientWarfare.exe`. Unlike test runs, this synchronous execute-method command uses `-quit`. The build includes `Assets/Scenes/Battle.unity`. `SceneSetup.CreateBattleScene` exists but recreates/saves the scene and edits build settings; do not run it just to open or test the game.

**Native launch**
```bash
powershell.exe -NoProfile -File tools/live_smoke.ps1 -Action Launch
```

Manual golden path: menu → Controls → Back → Play → frozen deployment → select/move own unit → Begin → combat → pause/speed → Main Menu → Resume → result → Fight Again/Main Menu → Quit. Check an already-paused/deployment resume, no enemy orders, UI click-through, no hidden-menu combat, visible soldiers/arrows/corpses, and FPS during combat at the same soldier count.

For symptoms, capture the active build, exact action, time/phase/speed and matching logs/results. `tools/live_smoke.ps1` writes its player log to `../live_player.log`; its Capture/Click/Key actions enforce foreground focus. Stop on a guard failure; screen-copy capture can include occluding windows. Do not bypass the guard or send keys to another application.

Instancing owner: `Assets/Presentation/SoldierRenderer.cs`, `Assets/Presentation/InstancedSoldier.shader`, `ProjectSettings/GraphicsSettings.asset` and `InstancedShaderBuildGuard` in `Assets/Editor/SceneSetup.cs`. Keep `enableInstancing = true`, `m_InstancingStripping: 2` and **all three** custom always-included shaders (`InstancedSoldier`, `SoldierBlobShadow`, `TerrainVertexColor`). A player build can strip an instancing variant even when editor/headless tests pass.

`SoldierRenderer` batches fallback infantry, archers and cavalry by class; `UnitModelRenderer` (formerly `RomanUnitRenderer`) serves every unit that has a baked model — now **all eight factions** via its 70-entry `ModelNames` map (verified in source 2026-12-11). The Roman source rigs live under `../roman-units`; the other generated rigs (Carthage, Gauls, Greeks, Epirus, Seleucid, Parthia, Egypt and the Roman `equites`) are produced by `tools/art/generate_units.py` into `../unit-rigs`. Regenerate the generator output with `blender -b --python tools/art/generate_units.py -- ../unit-rigs [unit ...]`, then bake both roots with `--python tools/art/bake_roman_units.py -- <source_root> Assets/Resources/Units` (no unit list bakes every `<source_root>/<unit>/<unit>.glb`). Keep the asset metadata alongside each exported file. Both renderers use a ground-plane pivot and share the instanced blob-shadow pass.

`UnitModelRenderer.ModelNames` maps `"faction/unit name"` to the baked asset under `Resources/Units` (70 entries, 70 distinct `.bytes` assets, verified in source 2026-12-11); add an entry there when a unit gains a rig, otherwise that unit silently falls back to the procedural class mesh. The generated rigs share one skeleton (16 humanoid bones, plus 12 horse bones for mounted units) and one flat palette, and a material whose name contains `cloth` is team-tinted at runtime.

The bake writes an `AWM1` header (`<4s3B`: magic plus idle/walk/attack pose counts) followed by one mesh per pose; `UnitModelRenderer` requires every count to be at least 1 and cycles the idle poses as a slow breathing loop. It also accepts an `AWM2` header (`0x324D5741`), the textured variant whose material carries an atlas texture. The current bake stores 4 idle, 8 walk and 6 attack poses at 3,000 triangles per pose. **Gotcha:** the glTF importer leaves the last exported clip as the armature's active action, and an active action overrides the NLA stack, so selecting clips by muting NLA tracks alone samples every pose from `attack`. The bake clears `rig.animation_data.action` before sampling; keep that if the script is reworked, and verify a re-bake by comparing poses against the source clips rather than by eye. `InstancedSoldier` renders with `Cull Off` and flips the normal for back faces, so the thin shells in these rigs and any decimation artifacts stay solid instead of showing holes.
 
The gameplay bootstrap disables diagnostic event dictionaries for melee, projectiles and morale. Standalone simulations still emit them unless the caller opts out. Charge shocks and other game-state effects are independent of these lists.

The 1.1 score ships as two original stereo loops in `Resources/Menu/music_menu.wav` and `music_battle.wav`. `MusicPlayer` hosts the listener and crossfades between them. Regenerate the recordings with `python tools/audio/render_score.py`. The procedural score runs as a fallback if either asset is missing. Engine audio APIs stay on the main thread.

Deployment rectangles are **90 × 153 m per side on the standard maps**, authored at the 180 m field extent (`StandardHalfExtent` 27 × 46, zones `±62`) and scaled with the field by `ScaleAuthoredLayout` (`FieldHalfExtent / AuthoredHalfExtent`); city maps use deeper rectangles (`CityHalfExtent` 20 × 50 at `±66`, ~67 × 167 m after scaling) so armies muster outside the walls. Coast and River Crossing override the standard values (Coast: the sea limits the shore strip; River: offset diagonally clear of the water). `BattlefieldScaleTests` pins them as passable, structure-free, in-bounds and non-overlapping. The planner, ground outline and minimap read the same definition. Preset spawn layouts include each formation's rotated rank footprint. River Crossing exposes one bridge and one ford. The crossing test checks the passability grid at soldier clearance and verifies both shore-to-shore routes.

Siege and multiplayer wiring (verified in source 2026-12-11): `BattleSimulation` owns a `SiegeSystem` (`Siege.Setup(this)` at bootstrap; `Siege.Tick` between `Combat.Tick` and `Projectiles.Tick`). Attack orders carry `FormationData.SiegeGateId`, `RamId` / `PendingRamId` and `GarrisonStructureId` / `PendingGarrisonId`; `SiegeSystem` owns gate integrity, `SetupRams` (0..`BattleRules.MaxSiegeRams` = 2), crew attach/detach, wall garrisons (`TickWallGarrisons`, `DismountFormation`) and tower volleys, and emits `BreachEvents` for `SiegeRamView` / terrain scenery rebuilds. `CommanderAI.AssignGateAssault` crews rams and picks the assault gate. LAN multiplayer lives in `Assets/Sim/Net/LanMultiplayerSession.cs` (TCP port 7777, `TicksPerTurn = 2`, `InputDelayTurns = 2`): `StartHost` / `StartClient` / `SendLobbyState` / `SendClientChoice` / `HostStartBattle` / `SendDeployOrder` / `QueueBattleOrder` / `PrepareTick` / `ApplyNetOrder` / `Poll`. `BattleBootstrap` owns the session (`Multiplayer`, `IsMultiplayer`), gates orders through `IsMultiplayer`, forces `GameSpeed = 1`, and exposes `OnBattleStartReceived` → `StartMultiplayerBattle`. `BattleRules` validates `SiegeRams` 0..2 and `MaxFormationsPerSide = 14`.

Armies may field up to `BattleRules.MaxFormationsPerSide` (14) formations. Movement and AI owners for narrow ground: `FormationSystem.FitCorridorWidth` narrows a moving Line/Loose formation to the passable width around its anchor (`FormationData.BaseFiles` remembers the ordered width and is restored on open ground) and `SqueezeLateral` pulls a blocked slot in along the rank line; `Steering` damps the push along a soldier's travel line when a friendly ahead is already fighting and disables flank flow when both sides are walled; `MoraleSystem.RetreatPoint` snaps the retreat point to passable ground and aims along the first path leg from the live centroid; `CommanderAI.Reachable` confirms the straight-line attack target with a real path. Soldier facing is written to `PrevFacings` as well as `Facings` whenever placement happens outside a tick (`BattleSimulation.Setup` and `PlaceFormation`), because a frozen deployment clock never snapshots the new heading.

`EnemyHoverView` is attached to the battle root, but its sword renderer must stay on its own child object. Moving, billboarding or scaling a renderer on the root also transforms terrain, scenery, collider and camera while instanced soldiers remain in simulation world space. The hover-transform tests cover this ownership boundary; native verification must include selecting friendlies and hovering enemies while panning. Startup must remain at the menu: automated map/order probes belong in tests, not an unconditional bootstrap coroutine.

`FormationBannerView` draws floating banners over living formations in `OnGUI`; it snapshots sim state once per `Time.frameCount` — extend the snapshot, not per-pass queries. If pursuit splits survivors and leaves their centroid more than 2 metres from every living member, the private banner snapshot uses the nearest survivor as its visual center. Authoritative simulation bounds, selection and combat remain unchanged. Compact formations keep centered banners. Modal views register ownership with `BattleBootstrap.RegisterModal` / `UnregisterModal`; `UiModalOpen` is a read-only aggregate, not a per-frame writable flag. Escape is resolved once per frame through prioritized handlers: Settings/setup first, then pause, with an active tactical gesture cancelling before pause opens. Check the modal gate before camera input, hotkeys or world clicks, and disable underlying IMGUI interactions while a modal is open.

## Keep this kit useful

Update the relevant API contract when changing public interfaces; update this status table when wiring a previously unused hook or completing a feature. Record a source-audit date separately from any test-run date. Update commands from their repository owners, keep credentials/personal histories out, and give workers only the sections/files their task needs.
