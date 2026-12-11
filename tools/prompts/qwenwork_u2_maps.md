PASTE INTO QWENWORK — select model Qwen 4 Max Preview, enable computer control / agent mode.
(Hardest task: U2 — all battlefields 2x bigger + detail rework.)

===
You are a senior Unity engineer on AncientWarfareUnity, a Rome:Total-War-style battle RTS.
Unity 6000.6.8f1, Built-in renderer, IMGUI, C#. Project root:
C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity
Use your computer control to do this fully and autonomously. The former Godot reference project was deleted — this Unity repo is the ONLY target.

FIRST read (in order): AGENTS.md; docs/AI_ONBOARDING.md; docs/CONVENTIONS.md; docs/INTERFACE_CONTRACT.md (terrain/catalog sections). Then read the actual source:
- Assets/Sim/Terrain/BattleTerrain.cs  (HalfExtent=30, GridSize=61 today)
- Assets/Data/BattlefieldCatalog.cs and Assets/Data/BattlefieldDefinition.cs
- Assets/Sim/Terrain/BattlefieldBuilder.cs, StructureStore.cs, TerrainEffects.cs
- Assets/Presentation/TerrainView.cs and Assets/Presentation/RtsCamera.cs
- Assets/Presentation/BattleBootstrap.cs (deployment zones / spawn anchors)
- Tests: Assets/Tests/EditMode/DataTests.cs, OrchestratorTests.cs, WeatherIntegrationTests.cs

TASK: Make EVERY battlefield 2x bigger and richer, with NO dimension/bug regressions.
1. BattleTerrain: HalfExtent 30 -> 60 (world spans [-60,+60] on X and Z), GridSize 61 -> 121 (keep ~1 m cells). Keep the public API and continuous sampling.
2. Scale all nine map designs in BattlefieldCatalog/BattlefieldBuilder coherently to the new extent (hills, surfaces, structures, scenery). Reposition/scale deployment zones so they stay fully passable and structure-free; spawn anchors come from the zones.
3. Camera (RtsCamera) pan/zoom clamps must follow the new extent. Grep the whole project for hardcoded 30 / 61 bounds and update every one that means terrain half-extent/grid.
4. Detail pass: richer heightfield variation per map; improve scenery (trees/grass/rocks/ruins/walls) density and placement (seeded, deterministic). Rework the River map: believable wider river, gentle banks, the FORD must stay passable; optional bridge. Give each map a distinct character.
5. Preserve navigation/steering invariants: clamp_to_bounds / nearest_passable / clearance still work at the new size; soldiers never leave the map or levitate. Do NOT rewrite steering/combat/morale.

ALLOWED EDITS (only these): Assets/Sim/Terrain/BattleTerrain.cs, BattlefieldBuilder.cs, StructureStore.cs, TerrainEffects.cs; Assets/Data/BattlefieldCatalog.cs, BattlefieldDefinition.cs; Assets/Presentation/TerrainView.cs, RtsCamera.cs; Assets/Presentation/BattleBootstrap.cs (ONLY terrain/camera/spawn wiring lines); the EditMode tests DataTests.cs, OrchestratorTests.cs, WeatherIntegrationTests.cs (update hardcoded 30/61 expectations HONESTLY for the new size — never weaken assertions); a NEW EditMode test Assets/Tests/EditMode/BattlefieldScaleTests.cs (+.meta). Do not edit anything else. If another file is necessary, explain why and STOP.

HARD RULES:
- There is ~97 files of uncommitted work in the tree — PRESERVE it; do not revert unrelated changes. Preserve all .meta files. Do NOT commit or push.
- Assembly layering: Data has no deps; Sim->Data; Presentation->Sim/Data; never Presentation->UI. Sim free of scene objects.
- Keep 20 Hz tick, soldier SoA arrays, tombstone deaths, stable indices. Sim yaw/slope in radians; camera Euler degrees; ground XZ (Vector2.y means Z). Preserve each seeded SimRandom stream and tie-breaking (pass SimRandom by ref).
- Keep GPU instancing + the 3 always-included shaders (InstancedSoldier, SoldierBlobShadow, TerrainVertexColor) + m_InstancingStripping:2. Do not edit Library/Build/Logs/generated files.
- Scenery must be cheap/static; no per-tick sim cost added.

VERIFY:
- Unity batchmode is LICENSE-BLOCKED ("No valid Unity Editor license found"). Do NOT keep retrying Unity. Verify compilation OFFLINE with Unity's bundled compiler:
  "C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Data/MonoBleedingEdge/lib/mono/msbuild/Current/bin/Roslyn/csc.exe" (or msbuild on the generated AncientWarfare.Sim.csproj / Data / Presentation with UnityEngine references from Editor/Data/Managed). Report compile evidence.
- If the license happens to work, run EditMode: "C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform EditMode -projectPath "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity" -testResults ".../Logs/u2-editmode.xml" -logFile ".../Logs/u2-editmode.log" (never add -quit; verdict = fresh XML root result/total/passed/failed). Otherwise leave Unity test/build/native runs explicitly UNVERIFIED.
- Do not claim tests/build/gameplay passed without actual evidence.

DELIVERABLE: Write a report to C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity/REPORT-U2.md with: FILES CHANGED / TEST RESULTS (compile evidence + any XML) / CONSTRAINTS HONORED (yes/no per rule) / CAVEATS. When fully done reply with exactly: DONE-U2
Do not ask questions; make reasonable decisions and proceed.
===