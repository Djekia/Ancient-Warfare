# Ancient Warfare — Unity Port: Design Spec & Build Plan

Created: **2026-11-11**. Source/architecture references refreshed: **2026-11-12**. This document owns intent and the roadmap, not completion status. Start with [AI onboarding](AI_ONBOARDING.md), [API contracts](INTERFACE_CONTRACT.md) and current source. The porting map is in section 4; scoped delegation is in [WORKER_STARTER.md](WORKER_STARTER.md).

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
  `Soldiers.PrevPositions` and `Soldiers.Positions`. Pause + speed (0.5/1/2/4×) scale tick accumulation.
- **sim ⟂ presentation.** The sim layer is pure C# (no `UnityEngine` scene objects, no
  MonoBehaviour) so it runs headless in EditMode tests. Presentation reads sim state.
- **Tombstone deaths.** Dead soldiers keep their index (`SoldierState.Dead`), never swap-removed
  mid-battle (stable indices for formation slots / targeting).
- **Seeded RNG determinism.** Mutable SplitMix64 `SimRandom` streams with fixed call
  order; combat/projectiles currently own separate seeds (1234/6606). CommanderAI's
  seed parameter is not currently consumed. Preserve each stream and its tie-breaking.
- **Spatial hash grids** for neighbor queries (flat head/linked-list backing, like the
  optimized Godot grid). Dedicated fine grids per radius to avoid over-scan.
- **GPU instancing for rendering** (`Graphics.DrawMeshInstanced`),
  faction tint via per-instance color. No per-soldier transform updates on the CPU side
  beyond writing instance matrices.

### Actual assembly layout

An arrow means "references", not runtime data direction. The corresponding asmdefs are the source of truth.

| Assembly | References | Owner |
|---|---|---|
| Data | none | `Assets/Data/AncientWarfare.Data.asmdef` |
| Sim | Data | `Assets/Sim/AncientWarfare.Sim.asmdef` |
| Presentation | Sim, Data | `Assets/Presentation/AncientWarfare.Presentation.asmdef` |
| UI | Presentation, Sim, Data | `Assets/UI/AncientWarfare.UI.asmdef` |
| Input | Presentation, Sim, Data | `Assets/Input/AncientWarfare.Input.asmdef` |

Input currently lives in Presentation's `SimpleBattleInput`; `Assets/Input` has an asmdef but no separate implemented controller. `BattleBootstrap` owns boot/session/player boundaries; `BattleSimulation` owns battle data/orders; `BattleFlow` owns deployment/battle/result; `SimulationTicker` owns frame accumulation. UI subscribes to `BattleBootstrap.Created` before scene load, avoiding a Presentation → UI reference. The current scene is `Assets/Scenes/Battle.unity`. See onboarding for the actual module map and tick sequence; planned controllers/AI/setup/settings/siege components are not an inventory of existing classes.

## 3. Invariants (do not break)

1. 20 Hz fixed tick; never "fix" perf by lowering tick rate or soldier counts.
2. SoA layout + tombstone deaths + stable soldier indices.
3. Preserve seeded-stream call order and each existing comparison/index tie-break.
4. Sim has no Unity scene dependency → headless-testable. Simulation angles and slopes
   are radians; rendering/camera Euler boundaries use degrees. Ground coordinates are XZ.
5. Preserve the actual phases: snapshots → orders → holding-missile anchors → formations
   → shared spatial rebuild → steering → combat → projectiles → morale → weather.
   Steering and morale have separate grids/timing; see onboarding.
6. Compare named ports to section 4 references unless an explicit, documented improvement
   is approved. Do not silently rebalance or revert later Unity improvements.
7. No git remote was configured at the source audit. Do not commit or push unless explicitly
   requested by the user; verify the relevant changes before an authorized commit.

## 4. Porting map (Godot reference `../1716b6d5/ancient_warfare`)

Current Unity source/tests define implementation behavior. These are reference paths,
not permission to edit the Godot project.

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

## 5. Staged build plan (roadmap, not completion status)

See onboarding for partial implementations and missing consumers. Destructible gates are a
siege slice, not a full ladder/ram/artillery system; charge math is not complete cavalry
tactics. Planned components in the stages below are not claims that those classes/screens
already exist.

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

## 6. Delegation

Use [WORKER_STARTER.md](WORKER_STARTER.md): one bounded assignment, exact read/edit
boundaries, actual interfaces, required tests and an evidence-based report. Do not equate
configured models with successfully running workers; access/quotas need checking at
execution time. Chat-only apps need relevant code/text attached or pasted; do not assume
local file access. Keep provider credentials and personal chat history out of the project.

The integrator reviews the actual diff, formulas, ordering, API compatibility and checks,
then integrates one change at a time. Workers use disjoint files or isolated worktrees.
Novel core combat changes require rigorous independent review, not an unchecked worker
claim. Delegate bulk implementation, read targeted source and verify before reporting.

## 7. Verification

[AI onboarding verification](AI_ONBOARDING.md#verification-windows--git-bash) owns complete
workstation commands, prerequisites, fresh XML/log interpretation and native checks.
Do not pass `-quit` with `-runTests`; use it for synchronous execute-method builds.
Missing XML requires log/import/compile diagnosis, not an assumed pass or blind retry.

Check deterministic repeat runs and native gameplay at the same soldier count. A green
headless suite or CPU draw-submission benchmark does not prove release shader variants
render or the GPU frame meets the target. Commit only with user authorization after the
required suite/smoke checks; report model attribution with the delivery.