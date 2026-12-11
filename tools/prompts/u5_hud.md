You are helping with AncientWarfareUnity, the active Unity battle RTS (Unity 6000.6.8f1, Built-in renderer, IMGUI/OnGUI, legacy Input Manager).
The sibling Godot project ../1716b6d5 is reference-only. Do not modify it.
Work in the main tree at C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity (there is uncommitted Slice 2/3 work — PRESERVE it; do not revert or commit anything).

Task: Improve the in-battle HUD UX (presentation only).
Reason: Owner wants (1) the BEGIN BATTLE button moved to the HIGH, MIDDLE of the screen (top-center) during deployment, (2) clicking BEGIN BATTLE to start the battle RUNNING (not paused), (3) a simpler/cleaner battle GUI, (4) the top-left info box more readable (bigger type and/or higher-contrast warm panel).
Mode: code implementation.

Read in order:
1. AGENTS.md
2. docs/AI_ONBOARDING.md (Runtime flow; Implemented-vs-incomplete UI row; Verification)
3. docs/INTERFACE_CONTRACT.md (UI attachment + bootstrap session/phase APIs)
4. docs/CONVENTIONS.md
5. Assets/UI/BattleHudView.cs (the HUD: top bar, left info block, dock, BEGIN BATTLE button ~lines 137/335/385)
6. Assets/Sim/BattleFlow.cs (BeginBattle / phase + clock handling)
7. Assets/Presentation/BattleBootstrap.cs (BeginBattle, ResumeBattle, GameSpeed, deployment clock)
8. Assets/UI/CustomBattleSetupView.cs (deployment/start flow context)
9. Assets/Tests/PlayMode/MainMenuTests.cs, TacticalControlsTests.cs; Assets/Tests/EditMode/OrchestratorTests.cs (flow assertions)

Allowed edits: Assets/UI/BattleHudView.cs; Assets/Sim/BattleFlow.cs ONLY if a minimal change is required so BeginBattle starts the clock running; a NEW EditMode or PlayMode test file under Assets/Tests/. Do not edit anything else. If another file is necessary, explain why and stop.
Preserve unrelated work and all .meta files. No installs/config changes/generated-file edits. Do not commit or push.

Current observed behavior: BEGIN BATTLE lives in the bottom dock; owner reports the battle begins paused after clicking it; top-left info box is small/low-contrast.
Required behavior:
- During deployment, a clear BEGIN BATTLE button is anchored top-center (high, middle), not overlapping the top bar info or other UI; the deployment instruction text stays readable.
- Clicking BEGIN BATTLE advances deployment→battle AND the simulation clock runs at the user's normal game speed (not paused/zero). Pause button + Space still work afterward. Deployment itself stays frozen.
- Battle GUI is simpler/cleaner (reduce clutter) but keeps every function and existing test contract.
- Top-left info box is more readable (larger type / higher-contrast warm panel); keep ALL existing info fields and toggles.

Acceptance checks:
- Begin button rect is top-center during deployment; no overlap with info block or dock.
- After BeginBattle, clock speed > 0 and ticks advance (assert via flow/bootstrap API in a test).
- Existing EditMode flow assertions and PlayMode menu/tactical tests still pass unchanged.
- Info box retains all fields; readability improved via style only.

Keep the existing layering (UI→Presentation/Sim/Data; never Presentation→UI), 20 Hz tick, SoA/stable indices, radians, seeded-stream ordering, instancing, modal gates (RegisterModal/UiModalOpen) and phase/player-permission gates. IMGUI OnGUI; use set-anchors-equivalent explicit Rects; avoid per-frame allocs. Inspect real declarations before calling methods; do not invent APIs. Avoid unrelated cleanup/abstractions/balance changes.

Test execution: authorized IF the Unity license activates.
IMPORTANT BLOCKER: Unity batchmode currently fails with "No valid Unity Editor license found" (headless entitlement). First try the EditMode command below; if it fails on licensing, DO NOT keep retrying — instead verify compilation OFFLINE using Unity's bundled compiler against the generated csproj (e.g. "C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Data/MonoBleedingEdge/lib/mono/msbuild/Current/bin/Roslyn/csc.exe" or msbuild on AncientWarfare.UI.csproj with UnityEngine references from Editor/Data/Managed), and report compile evidence. Leave Unity test/build/native runs explicitly UNVERIFIED pending license activation.
Exact Unity verification commands (run from Unity root; never add -quit to -runTests; check fresh XML root result/total/passed/failed, not shell exit):
"C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform EditMode -projectPath "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity" -testResults "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity/Logs/u5-editmode.xml" -logFile "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity/Logs/u5-editmode.log"
(Same with -testPlatform PlayMode / u5-playmode.xml.)
Live verification required: native player deployment→Begin→running combat (pending license/build). If unable, name the missing prerequisite and leave unverified.
Do not claim tests/build/gameplay passed without actual evidence.

Return a short report: Files changed; root cause/design + any deliberate deviation; commands actually run + exit codes + fresh XML results (or offline compile evidence); live checks observed; remaining risks/blockers and checks not run. Save it as REPORT-U5.md in the Unity root.