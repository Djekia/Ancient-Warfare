PASTE INTO QWENWORK — select Qwen 4 Max Preview, enable computer control / agent mode.
(Hardest task: U6 — wire two documented gameplay gaps: fatigue + structure cover.)

===
You are a senior Unity simulation engineer on AncientWarfareUnity, a Rome:Total-War-style battle RTS.
Unity 6000.6.8f1, Built-in, C#. Root: C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity
Use computer control to work autonomously. The former Godot reference was deleted — Unity is the ONLY target.

FIRST read: AGENTS.md; docs/AI_ONBOARDING.md (Combat + Weather/fatigue + Environment rows; tick order); docs/INTERFACE_CONTRACT.md (combat/terrain/structure sections); docs/CONVENTIONS.md. Then read source:
- Assets/Sim/Combat/CombatSystem.cs, DamageResolver.cs, ProjectileSystem.cs, MoraleSystem.cs
- Assets/Sim/Soldiers/SoldierStore.cs (fatigue storage already exists)
- Assets/Sim/Terrain/StructureStore.cs (cover query exists but is NOT consumed), TerrainEffects.cs
- Assets/Sim/BattleSimulation.cs (Tick order), Services/SimServices.cs
- Assets/Tests/EditMode/CombatTests.cs

TASK — implement TWO bounded, RTW-authentic mechanics (both are documented gaps):
1. FATIGUE: soldiers already store fatigue. Add a fatigue update in the sim tick (drains while fighting/running/charging, recovers while idle/held; weather/terrain may modify drain). Apply a modest gameplay effect at high fatigue (e.g. reduced melee damage and/or move speed). Keep it a per-soldier SoA field update — NO new per-tick neighbour scans, allocation-free.
2. STRUCTURE COVER: StructureStore's cover query is unused. Consume it in damage resolution so a target behind/inside structure cover takes reduced missile (and optionally melee) damage. Use the existing query; do not invent a new spatial system.

ALLOWED EDITS (only these): Assets/Sim/Combat/CombatSystem.cs, DamageResolver.cs, ProjectileSystem.cs; Assets/Sim/Soldiers/SoldierStore.cs (fatigue field access only); Assets/Sim/Terrain/StructureStore.cs (only if a cover accessor is missing); a NEW Assets/Sim/Combat/FatigueSystem.cs (+.meta) and its wiring in Assets/Sim/BattleSimulation.cs (tick) + Services/SimServices.cs; Assets/Tests/EditMode/CombatTests.cs and a NEW Assets/Tests/EditMode/FatigueCoverTests.cs (+.meta). Do NOT edit BattleFlow.cs, any UI, terrain extent/catalog, SoldierRenderer, or anything else. If another file is necessary, explain why and STOP.

HARD RULES:
- ~97+ files of uncommitted work exist (incl. a just-finished 2x-map rework and UI redesign) — PRESERVE all of it; do not revert unrelated changes. Preserve .meta. Do NOT commit or push.
- Layering: Sim->Data only; Sim free of scene objects. Keep 20 Hz tick, SoA arrays, tombstone deaths, stable indices. Sim radians; ground XZ (Vector2.y=Z).
- PRESERVE each seeded SimRandom stream and existing tie-breaking and call order (pass SimRandom by ref). Do NOT add RNG calls that reorder combat/projectile streams. New fatigue/cover math must be deterministic and not perturb existing streams.
- Allocation-free hot loops; no per-soldier per-tick scans beyond existing patterns. Keep GPU instancing + 3 always-included shaders untouched.
- Do not edit Library/Build/Logs/generated. Avoid unrelated cleanup/abstractions/balance rewrites.

VERIFY (reuse the existing offline rig):
- Unity batchmode is LICENSE-BLOCKED. Do NOT retry Unity. Compile offline by re-running:
  powershell -NoProfile -ExecutionPolicy Bypass -File "$TEMP/qwenwork/u2-verify/compile.ps1"
  (It compiles all 7 assemblies with Unity's bundled dotnet Roslyn; the MonoBleedingEdge csc.exe is broken in this install.) Then run the NUnit offline runner:
  powershell -NoProfile -ExecutionPolicy Bypass -File "$TEMP/qwenwork/u2-verify/run-nunit.ps1"
  Report pass/fail counts. If your new files are not picked up by the rig's .rsp lists, add them to the appropriate .rsp (EditMode tests) and re-run.
- If the license works, run EditMode via Unity (never -quit with -runTests; verdict = fresh XML). Otherwise leave Unity test-runner/build/native explicitly UNVERIFIED.
- Do not claim tests/build/gameplay passed without actual evidence.

DELIVERABLE: Write REPORT-U6.md in the Unity root: FILES CHANGED / TEST RESULTS (compile + NUnit counts) / CONSTRAINTS HONORED (yes/no per rule) / CAVEATS (incl. balance choices + determinism). When done reply exactly: DONE-U6
Do not ask questions; make reasonable decisions and proceed.
===