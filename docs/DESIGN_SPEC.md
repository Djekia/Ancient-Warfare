# Ancient Warfare — Unity Port: Design Spec & Build Plan

Created: **2026-11-11**. Authority for the Unity rebuild. Read with `PORTING_MAP.md`
and `ORCHESTRATION.md` after any context reset.

## 1. Vision

A standalone, battle-only Total War-style RTS (Rome: Total War + Rome II mechanics),
rebuilt in Unity from the proven Godot design. **Faithful port of the mechanics, rules,
roster, formulas and maps** — but free to improve implementation and expand scope.
Target: a *really huge* game — melee, ranged, cavalry, fatigue, morale/rout/rally,
commander AI, 6+ battlefields, structures/cities/siege props, weather/time-of-day,
deep formation control. The reason for the pivot: **60 FPS at 436+ soldiers**, which
the interpreted GDScript sim could not reach (it plateaued ~12–21 FPS). Compiled C#
with a data-oriented sim is the fix.

Design pillars (priority order, from the Godot GDD):
1. Satisfying real-time tactics.
2. Believable formations.
3. A commander AI that out-thinks rather than rushes.
4. Readable visuals.

## 2. Locked architecture (mirrors the Godot sim, in compiled C#)

- **Data-oriented sim, no MonoBehaviour per soldier.** Parallel arrays (SoA) in a pure
  C# `SoldierStore`. Hundreds–thousands of soldiers, zero per-unit GameObjects.
- **Fixed 20 Hz simulation tick**, decoupled from rendering. Render interpolates between
  `prev_positions` and `positions`. Pause + speed (0.5/1/2/4×) scale tick accumulation.
- **sim ⟂ presentation.** The sim layer is pure C# (no `UnityEngine` scene objects, no
  MonoBehaviour) so it runs headless in EditMode tests. Presentation reads sim state.
- **Tombstone deaths.** Dead soldiers keep their index (`State.DEAD`), never swap-removed
  mid-battle (stable indices for formation slots / targeting).
- **Seeded RNG determinism.** One `System.Random`-style seeded stream owned by the sim;
  fixed call order. Same seed + orders ⇒ same battle. Tests assert determinism.
- **Spatial hash grids** for neighbor queries (flat head/linked-list backing, like the
  optimized Godot grid). Dedicated fine grids per radius to avoid over-scan.
- **GPU instancing for rendering** (`Graphics.RenderMeshInstanced` / `DrawMeshInstanced`),
  faction tint via per-instance color. No per-soldier transform updates on the CPU side
  beyond writing instance matrices.

### Assembly layout
```
Assets/
  Sim/            AncientWarfare.Sim.asmdef      (pure C#, no UnityEngine scene deps)
    Soldiers/     SoldierStore.cs
    Spatial/      SpatialHashGrid.cs
    Formations/   FormationLayout.cs, FormationData.cs, FormationSystem.cs
    Combat/       DamageResolver.cs, CombatSystem.cs, MoraleSystem.cs, ProjectileSystem.cs
    Terrain/      BattleTerrain.cs, TerrainEffects.cs, StructureStore.cs, WeatherSystem.cs
    Steering.cs
    BattleSimulation.cs, BattleFlow.cs, BattleReport.cs
    AI/           CommanderAI.cs, FormationAI.cs
    Rng/          SimRandom.cs
  Data/           AncientWarfare.Data.asmdef     (refs Sim)
    UnitDefinition.cs, FactionDefinition.cs, ArmyPresets.cs,
    BattlefieldDefinition.cs, BattlefieldCatalog.cs
  Presentation/   AncientWarfare.Presentation.asmdef (refs Sim, Data; UnityEngine)
    SoldierRenderer.cs, BattleCamera.cs, TerrainView.cs, SelectionRingView.cs,
    OrderMarkerView.cs, ProjectileView.cs, CorpseView.cs, BattleView.cs
  Input/          SelectionController.cs, OrderController.cs
  UI/             MainMenuView.cs, BattleSetupView.cs, DeployBar.cs, UnitCardsView.cs,
                  SettingsBar.cs, ResultScreen.cs, HudView.cs
  Scenes/         Bootstrap.unity, Battle.unity
  Tests/
    EditMode/     AncientWarfare.Tests.EditMode.asmdef (refs Sim, Data; nunit)
    PlayMode/     AncientWarfare.Tests.PlayMode.asmdef
```

## 3. Invariants (do not break)

1. 20 Hz fixed tick; never "fix" perf by lowering tick rate or soldier counts.
2. SoA layout + tombstone deaths + stable soldier indices.
3. Seeded RNG, fixed call order; preserve tie-breaking (strict `<`, ascending index).
4. sim layer has no UnityEngine scene dependency → headless-testable.
5. Spatial grid built BEFORE steering moves positions (Godot ordering); morale grid
   rebuilds AFTER steering. Keep these phases distinct.
6. Formulas ported faithfully (see PORTING_MAP.md) unless an explicit, documented
   improvement is made. Balance is data, not code.
7. No git remote. Commit at every verified milestone. Never push.

## 4. Porting map (source of truth = Godot repo `../1716b6d5/ancient_warfare`)

| Unity module | Godot source | Notes |
|---|---|---|
| SoldierStore | scripts/simulation/soldiers/soldier_store.gd | SoA fields + State enum |
| SpatialHashGrid | scripts/simulation/spatial/spatial_hash_grid.gd | flat head/next grid |
| FormationLayout | scripts/simulation/formations/formation_layout.gd | line/column/square/wedge/loose |
| FormationSystem | scripts/simulation/formations/formation_system.gd | anchor/facing/slots/cohesion |
| Steering | scripts/simulation/steering.gd | feed-forward + slot correction + separation + terrain block |
| DamageResolver | scripts/simulation/combat/damage_resolver.gd | hit/block/armor/flank/axe math |
| CombatSystem | scripts/simulation/combat/combat_system.gd | acquire, melee cooldown, charge, knockback |
| MoraleSystem | scripts/simulation/combat/morale_system.gd | pressure, flank, rout, rally, general aura |
| ProjectileSystem | scripts/simulation/combat/projectile_system.gd | pooled ballistic/flat, ammo, falloff |
| BattleTerrain | scripts/simulation/terrain/battle_terrain.gd | heightmap, passability, surfaces |
| BattleSimulation | scripts/simulation/battle_simulation.gd | tick order + services |
| BattleFlow | scripts/simulation/battle_flow.gd | preset_specs, deployment, win/loss |
| UnitDefinition | scripts/data/unit_definition.gd | stat fields + enums |
| ArmyPresets | scripts/data/army_presets.gd | 4 factions × 5 units × 3 presets |
| Battlefields | resources/battlefields/*.tres | coast/desert/forest/grassland/mountain/river |
| GDD mechanics | docs/GAME_DESIGN_DOCUMENT.md | controls, combat, morale, AI, env |

## 5. Staged build plan

**Stage A — Vertical slice (prove 60 FPS at scale).**
Scaffold + asmdefs + EditMode tests; core sim (Store, Grid, Formations, Steering);
combat (Damage, Combat, Morale, Projectiles); data catalog (roster + 1 map);
BattleSimulation + BattleFlow + win/loss; instanced renderer + camera + terrain;
minimal RTS controls; one playable preset battle headless-tested AND windowed.
Gate: EditMode suite green; 436-soldier battle runs at 60 FPS windowed.

**Stage B — Full content & flow.** All 4 factions + presets; 6 maps; deployment phase;
custom battle setup (faction/preset/map/weather); unit cards, settings bar, result
screen; weather + time-of-day; fatigue depth.

**Stage C — Commander AI + expansion.** M08 three-layer commander AI; structures/cities/
siege props (walls/towers/gates/ladders/rams as scenario objects); artillery; more
formation behaviors; Rome II-style mechanics.

**Stage D — Polish.** Graphics/audio upgrade, balancing pass, accessibility.

## 6. Orchestration (4-hour autonomous window, owner absent)

- **Orchestrator (me, Qoder flagship):** architecture, core combat/AI design, tight worker
  specs, verification of every claim on disk, integration, headless tests, commits.
- **Workhorses (OpenCode headless CLI, verified working):**
  `C:/Users/user/AppData/Roaming/ai.opencode.desktop/cli/2.2.7-x64/opencode-cli.exe`
  `run --model <provider/model> --auto --format json "<task>"` in the project cwd.
  - `inception/mercury-3` — unlimited, fast (primary workhorse).
  - `apinex/free-deepseek-v4.1-flash`, `harbor/deepseek-v4.1-flash` — strong, limited.
  - `apinex/free-qwen-3.8-max` — Qwen-family (Qwen desktop app has no headless interface;
    route Qwen work here instead).
  - Audit gate: `apinex/free-hy4` for hard/core reviews.
- **Rules:** workers get small, tightly scoped tasks with explicit source files +
  invariants + required tests. Worker output lands in staging; orchestrator diffs,
  verifies (source comparison + EditMode suite), then integrates. One integration at a
  time. Weak models never own novel core combat design alone — faithful ports with tests
  are OK because the orchestrator verifies against source. Verify before applying.
- **Cost discipline:** minimize orchestrator tokens; delegate bulk codegen to workers;
  read targeted source, not whole trees; verify with headless tests, not eyeballing.

## 7. Verification

- `Unity.exe -batchmode -runTests -testPlatform EditMode -projectPath <proj>
  -testResults <xml> -logFile <log>` → NUnit results XML, parse pass/fail.
  **CRITICAL: do NOT pass `-quit` with `-runTests`** — it exits before the async test
  runner completes (no XML produced). Batchmode auto-exits when tests finish. The first
  ever run primes imports/compilation; if no XML appears, run once more.
  Editor: `C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe`.
- PlayMode smoke + windowed FPS capture at 436 soldiers (the pivot's whole point).
- Determinism test: same seed twice ⇒ identical casualties/positions sums.
- Commit only after green suite + smoke. CHANGELOG entries carry model attribution.