PASTE INTO WORKBUDDY — select model HY4, enable agent / computer-control mode if available.
(Easier task: U4 — main menu + Custom Battle Rome redesign + tab click sound.)
If WorkBuddy cannot read/edit local files, instead attach the source files listed below and return full replacement file contents / a patch; the integrator will apply it.

===
You are a Unity UI engineer on AncientWarfareUnity, a Rome:Total-War-style battle RTS.
Unity 6000.6.8f1, Built-in renderer, IMGUI (OnGUI), C#. Project root:
C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity
The former Godot reference project was deleted — this Unity repo is the ONLY target.

FIRST read: AGENTS.md; docs/AI_ONBOARDING.md (UI row + runtime flow); docs/CONVENTIONS.md. Then read:
- Assets/UI/MainMenuView.cs
- Assets/UI/CustomBattleSetupView.cs
- Assets/UI/SettingsView.cs (persisted audio settings)
- Assets/Presentation/MusicPlayer.cs and ProceduralMusic.cs (existing audio; MusicPlayer owns the single AudioListener)
- Assets/Tests/PlayMode/MainMenuTests.cs
IMPORTANT: another worker previously made partial uncommitted edits to MainMenuView.cs / CustomBattleSetupView.cs. Run `git diff` on those files FIRST, preserve the good partial work, and complete the task. Do NOT touch Assets/UI/BattleHudView.cs (another worker owns it).

TASK:
1. Rome-themed realistic visual upgrade of the main menu + Custom Battle setup. Warm, painterly, tactile: aged marble/stone, bronze, oxblood, parchment, candlelight; Roman motifs (laurel, SPQR standard, column/pilaster framing, serif display wordmark, wax-seal/bronze plaque buttons with hover/pressed states); subtle living ambience. FORBIDDEN: blue neon, glassmorphism, purple gradients, flat generic dashboard look. IMGUI: cache GUIStyle/Texture2D — NO per-frame allocations.
2. A small soft UI click sound on menu tab/button presses (menu buttons, faction/preset/map pickers, settings open, Start Battle). Synthesize a tiny one-shot PCM clip at runtime (you may reuse the ProceduralMusic synthesis technique) or a small WAV; play through a pooled AudioSource that respects the persisted master/music volume and mute. Main-thread audio APIs only. Do NOT create another AudioListener (MusicPlayer owns it). Safe when audio disabled.

ALLOWED EDITS (only these): Assets/UI/MainMenuView.cs; Assets/UI/CustomBattleSetupView.cs; a NEW helper Assets/UI/UiClickSound.cs (+.meta); a NEW test under Assets/Tests/ (+.meta). Do not edit anything else (NOT BattleHudView.cs, MusicPlayer.cs, ProceduralMusic.cs, SettingsView.cs). If another file is necessary, explain why and STOP.

HARD RULES:
- ~97 files of uncommitted work exist — PRESERVE it; do not revert unrelated changes. Preserve all .meta files. Do NOT commit or push.
- Layering: UI->Presentation/Sim/Data; never Presentation->UI. Keep modal gates (BattleBootstrap.RegisterModal/UnregisterModal, UiModalOpen) and phase/player-permission gates. Keep all existing menu functions, layout logic, and the MainMenuTests contract unchanged.
- Do not edit Library/Build/Logs/generated files. Avoid unrelated cleanup/abstractions.

VERIFY:
- Unity batchmode is LICENSE-BLOCKED ("No valid Unity Editor license found"). Do NOT keep retrying Unity. Verify compilation OFFLINE with Unity's bundled compiler:
  "C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Data/MonoBleedingEdge/lib/mono/msbuild/Current/bin/Roslyn/csc.exe" (or msbuild on AncientWarfare.UI.csproj with UnityEngine refs from Editor/Data/Managed). Report compile evidence.
- If the license works, run PlayMode: "C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe" -batchmode -runTests -testPlatform PlayMode -projectPath "C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity" -testResults ".../Logs/u4-playmode.xml" -logFile ".../Logs/u4-playmode.log" (never -quit; verdict = fresh XML root). Otherwise leave Unity test/build/native runs explicitly UNVERIFIED.
- Do not claim tests/build/gameplay passed without actual evidence.

DELIVERABLE: Write a report to C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity/REPORT-U4.md with: FILES CHANGED / TEST RESULTS (compile evidence + any XML) / CONSTRAINTS HONORED (yes/no per rule) / CAVEATS. When fully done reply with exactly: DONE-U4
Do not ask questions; make reasonable decisions and proceed.
===