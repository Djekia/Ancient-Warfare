You are helping with AncientWarfareUnity, the active Unity battle RTS (Unity 6000.6.8f1, Built-in renderer, IMGUI/OnGUI, legacy Input Manager).
The former Godot reference project was deleted; this Unity repo is the sole target. Work in the main tree at C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity. There is uncommitted Slice 2/3 work — PRESERVE it; do not revert or commit anything. Another worker is editing Assets/UI/BattleHudView.cs — DO NOT touch that file.

Task: Rome-themed realistic visual upgrade of the main menu + Custom Battle setup, plus a small UI click sound on tabs/buttons.
Reason: Owner wants the menus to look more realistic and Rome-themed (warm, painterly, tactile), and a subtle click when pressing menu tabs/buttons.
Mode: code implementation.

Read in order:
1. AGENTS.md
2. docs/AI_ONBOARDING.md (UI ownership row; Runtime flow; Verification)
3. docs/INTERFACE_CONTRACT.md (UI attachment + bootstrap session APIs)
4. docs/CONVENTIONS.md
5. Assets/UI/MainMenuView.cs
6. Assets/UI/CustomBattleSetupView.cs
7. Assets/UI/SettingsView.cs (audio settings + persisted store)
8. Assets/Presentation/MusicPlayer.cs and ProceduralMusic.cs (existing audio infra; AudioListener lives here)
9. Assets/Tests/PlayMode/MainMenuTests.cs

Allowed edits: Assets/UI/MainMenuView.cs; Assets/UI/CustomBattleSetupView.cs; a NEW UI click-sound helper (e.g. Assets/UI/UiClickSound.cs or Assets/Presentation/UiClickSound.cs) + its .meta; a NEW test under Assets/Tests/. Do not edit anything else (especially NOT BattleHudView.cs, MusicPlayer.cs, ProceduralMusic.cs). If another file is necessary, explain why and stop.
Preserve unrelated work and all .meta files. No installs/config/generated-file edits. Do not commit or push.

Design direction (owner taste — hard requirement): warm tactile Rome palette (aged marble/stone, bronze, oxblood, parchment, candlelight), painterly realism, subtle living ambience; Roman motifs (laurel, SPQR standard, column/pilaster framing, serif display, wax-seal/bronze plaque buttons with hover/pressed states). FORBIDDEN: blue neon, glassmorphism, purple gradients, flat generic dashboard look. IMGUI OnGUI — draw with GUI styles/textures; keep it allocation-light (cache GUIStyle/Texture2D, no per-frame new).
Click sound: a soft short tick on menu tab/button presses (menu buttons, faction/preset/map pickers, settings open, Start). Synthesize a small PCM clip at runtime (reuse the ProceduralMusic synthesis approach but a tiny one-shot) OR generate a WAV; play through a pooled AudioSource respecting the persisted music/master volume setting. Must be main-thread audio API only; safe when audio disabled. Do not hijack the single AudioListener (MusicPlayer owns it).

Required behavior: menus visibly more Roman/realistic/warm; layout logic + all existing functions + test contracts unchanged; a subtle click plays on tab/button presses and respects volume/mute.
Acceptance checks:
- MainMenuTests and existing PlayMode menu assertions still pass unchanged.
- No per-frame allocations in the new drawing/sound code (cached styles/textures/clips).
- Click respects persisted volume and mute; no extra AudioListener created.
- No blue/neon/glass/purple; warm palette only.

Keep layering (UI→Presentation/Sim/Data; never Presentation→UI), modal gates (RegisterModal/UiModalOpen), phase/player-permission gates, instancing. Inspect real declarations before calling; do not invent APIs. Avoid unrelated cleanup/abstractions/balance changes.

Test execution: authorized IF the Unity license activates.
BLOCKER: Unity batchmode currently fails "No valid Unity Editor license found" (headless entitlement). Try the EditMode/PlayMode command once; if it fails on licensing, DO NOT retry — verify compilation OFFLINE via Unity's bundled compiler ("C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Data/MonoBleedingEdge/lib/mono/msbuild/Current/bin/Roslyn/csc.exe" or msbuild on AncientWarfare.UI.csproj with UnityEngine refs from Editor/Data/Managed). Report compile evidence; leave Unity test/build/native runs explicitly UNVERIFIED pending license activation.
Unity commands (from Unity root; never -quit with -runTests; check fresh XML root result/total/passed/failed):
"C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform PlayMode -projectPath "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity" -testResults "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity/Logs/u4-playmode.xml" -logFile "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity/Logs/u4-playmode.log"
Live verification required: native menu navigation + audible click (pending license/build). If unable, name the prerequisite and leave unverified.
Do not claim tests/build/gameplay passed without actual evidence.

Return a short report: Files changed; design + any deviation; commands run + exit codes + fresh XML (or offline compile evidence); live checks observed; risks/blockers + checks not run. Save as REPORT-U4.md in the Unity root.