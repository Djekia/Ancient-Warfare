PASTE INTO WORKBUDDY — select HY4, enable agent / computer-control mode if available.
(Easier tasks: U3 unit-model detail + U5 battle-HUD finish. If WorkBuddy cannot edit local files, attach the listed source and return full replacement files / a patch.)

===
You are a Unity presentation/UI engineer on AncientWarfareUnity, a Rome:Total-War-style battle RTS.
Unity 6000.6.8f1, Built-in, IMGUI, C#. Root: C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity
The former Godot reference was deleted — Unity is the ONLY target.

FIRST read: AGENTS.md; docs/AI_ONBOARDING.md (Rendering + UI rows; soldier mesh notes); docs/CONVENTIONS.md. Then read:
- Assets/Presentation/SoldierMeshFactory.cs, SoldierRenderer.cs, InstancedSoldier.shader
- Assets/UI/BattleHudView.cs  (IMPORTANT: a previous worker left PARTIAL uncommitted edits here — run `git diff Assets/UI/BattleHudView.cs` FIRST, preserve the good parts, finish the task)
- Assets/Sim/BattleFlow.cs, Assets/Presentation/BattleBootstrap.cs (BeginBattle / ResumeBattle / GameSpeed / deployment clock)
- Assets/Tests/EditMode/FoundationTests.cs; Assets/Tests/PlayMode/MainMenuTests.cs, TacticalGuiLayoutTests.cs
The reference style base is the Qwen-made Roman legionnaire: Dev/Total war/art_source/hastati.glb (+ renders). Match its design language.

TASK U3 — more detailed soldier models:
- Enhance SoldierMeshFactory per-class procedural meshes: add small armor parts (helmet + crest, shoulder guards, greaves, lorica/pectoral plates) and visible weapons (gladius, pilum, scutum/round/oval shields, spears, bows). Distinct silhouettes per faction/class (Rome/Carthage/Gauls/Greeks x Infantry/Cavalry/Archer), cohesive low-poly style.
- KEEP GPU instancing (max ~3 soldier draws), the faction/class atlas, feet pivot at y=0 (HeightOffset 0; SoldierScale.y = world height), and the blob-shadow feed. Keep triangle counts modest. Do NOT break the instancing shader variants.

TASK U5 — battle HUD finish:
- BEGIN BATTLE button anchored HIGH, MIDDLE (top-center) during deployment, not overlapping the info block/dock; deployment instruction stays readable.
- Clicking BEGIN BATTLE starts the battle RUNNING (clock at normal game speed, not paused/zero). Deployment stays frozen; pause button + Space still work after. (Minimal BattleFlow.cs change only if required.)
- Simpler/cleaner battle GUI; top-left info box more readable (larger type / higher-contrast warm panel) keeping ALL fields + toggles. Warm Rome palette consistent with the menu; no blue/neon/glass/purple.

ALLOWED EDITS (only these): Assets/Presentation/SoldierMeshFactory.cs; Assets/Presentation/SoldierRenderer.cs (only if needed for new meshes); Assets/UI/BattleHudView.cs; Assets/Sim/BattleFlow.cs (MINIMAL unpaused-start change only); NEW tests under Assets/Tests/ (+.meta). Do NOT edit terrain/catalog, CombatSystem/DamageResolver/ProjectileSystem/MoraleSystem (another worker owns those), MainMenuView/CustomBattleSetupView/UiClickSound (already done), MusicPlayer, or anything else. If another file is necessary, explain why and STOP.

HARD RULES:
- ~97+ files of uncommitted work exist (2x-map rework + menu redesign just landed) — PRESERVE all of it; do not revert unrelated changes. Preserve .meta. Do NOT commit or push.
- Layering: Presentation->Sim/Data; UI->Presentation/Sim/Data; never Presentation->UI. Keep 20 Hz tick, SoA, tombstones, stable indices, radians sim/degrees camera/XZ ground, seeded streams. Keep modal gates (RegisterModal/UiModalOpen) + phase/player-permission gates.
- Keep GPU instancing + the 3 always-included shaders (InstancedSoldier, SoldierBlobShadow, TerrainVertexColor) + m_InstancingStripping:2. IMGUI: cache GUIStyle/Texture2D, no per-frame allocs. Do not edit Library/Build/Logs/generated.

VERIFY (reuse the existing offline rig):
- Unity batchmode is LICENSE-BLOCKED. Do NOT retry Unity. Compile offline:
  powershell -NoProfile -ExecutionPolicy Bypass -File "$TEMP/qwenwork/u2-verify/compile.ps1"
  then NUnit offline runner:
  powershell -NoProfile -ExecutionPolicy Bypass -File "$TEMP/qwenwork/u2-verify/run-nunit.ps1"
  Report pass/fail. Add any new test files to the rig's .rsp lists if not auto-included.
- If the license works, run EditMode/PlayMode via Unity (never -quit with -runTests; verdict = fresh XML). Otherwise leave Unity test-runner/build/native explicitly UNVERIFIED.
- Do not claim tests/build/gameplay passed without actual evidence.

DELIVERABLE: Write REPORT-U3U5.md in the Unity root: FILES CHANGED / TEST RESULTS (compile + NUnit counts) / CONSTRAINTS HONORED (yes/no per rule) / CAVEATS. When done reply exactly: DONE-U3U5
Do not ask questions; make reasonable decisions and proceed.
===