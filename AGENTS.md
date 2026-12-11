# AncientWarfareUnity: agent entry point

## Scope and read order
- Work in this Unity repository — it is the sole implementation target. The former sibling Godot reference project (`../1716b6d5`) was removed on 2026-11-13; do not look for or recreate it. Current Unity source and tests define current behavior; the design spec includes future work.
- Read [AI onboarding](docs/AI_ONBOARDING.md) first, then the relevant sections of [API contracts](docs/INTERFACE_CONTRACT.md) and [worker conventions](docs/CONVENTIONS.md). Read the actual source and nearest tests before editing.
- For delegation, fill [the worker starter](docs/WORKER_STARTER.md) with explicit read/edit paths and acceptance checks. Do not assume a chat app can read local files.

## Constraints that prevent integration failures
- Keep simulation code free of scene objects. Unity math types are allowed. Data has no project-assembly dependencies; Sim references Data; Presentation references Sim/Data; UI and Input reference Presentation/Sim/Data. Do not make Presentation reference UI.
- Preserve the 20 Hz tick, soldier SoA arrays, tombstone deaths and stable indices. Do not lower soldier counts or simulation frequency to mask performance problems.
- Simulation yaw/facings and terrain slope are radians; world ground coordinates are XZ (`Vector2.y` means Z). Camera Euler angles are degrees.
- Preserve each seeded RNG stream and existing tie-breaking. There is no single shared battle RNG today. Pass mutable `SimRandom` values by `ref` when a callee advances them.
- Gameplay commands go through `BattleBootstrap` for player permission/phase checks. Simulation enqueue methods apply on the next tick; deployment placement is immediate because the deployment clock is paused.
- `BattleBootstrap` owns menu/session state, `BattleFlow` owns battle phases. Subscribe to `BattleBootstrap.Created` from UI before scene load; do not invert assembly dependencies to attach UI.
- Retain instanced material support and shader variants: `enableInstancing`, the two always-included custom shaders and `m_InstancingStripping: 2`. The editor build guard rejects stripped soldier variants.

## Verification and delivery
- Use Unity version from `ProjectSettings/ProjectVersion.txt`. Windows/Git Bash test, focused-test and build commands are in [AI onboarding](docs/AI_ONBOARDING.md#verification-windows--git-bash).
- Do not combine `-quit` with `-runTests`. The existing `tools/run_tests.sh` is EditMode-only and its shell exit alone is not a test verdict; check fresh XML and logs.
- Rendering/menu/input changes require native-player checks as well as tests. CPU tick/draw-submission timings are not GPU FPS. Stop native automation when its foreground-window guard fails.
- Stay inside the assigned file list; preserve unrelated/uncommitted work and Unity `.meta` files. Do not edit generated `Library`, `Build`, `Logs`, IDE project files or user settings as a substitute for source changes.
- Keep provider credentials and personal chat history out of project docs and worker packets. Report changed files, evidence, deviations and remaining blockers. Do not commit or push unless explicitly requested by the user.
- Update the owning guide when changing an interface, command or implementation-status claim. Do not copy this brief into other agent-host rule files unless requested.


## Project memory and releases
- Keep technical release history in `CHANGELOG.md` under a numbered heading. Match the released Unity `bundleVersion`. Begin at 1.1, use patch numbers for corrective builds, and advance the minor version for a feature release.
- The Obsidian project is `E:/Obsidiann/Ancient Warfare`. Update the release index and the durable Project Memory note for decisions future changes need. Link the synced changelog from the release note. The existing project-only QwenWork notes and Dev Log setup are the starting history.
