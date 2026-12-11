# Worker conventions: AncientWarfareUnity

Read [AGENTS.md](../AGENTS.md) and the relevant [onboarding](AI_ONBOARDING.md)/[API contract](INTERFACE_CONTRACT.md) sections, then actual source and nearest tests. The [design spec](DESIGN_SPEC.md) contains the roadmap, not proof of implemented features.

## Source of truth

Current Unity source/tests define current behavior. Godot reference: `../1716b6d5/ancient_warfare`. For a named porting task, read the actual `.gd` source and preserve its formulas unless the assignment explicitly approves a documented improvement. Do not silently overwrite later Unity improvements or rebalance data.

## Code rules

- Sim uses `AncientWarfare.Sim` under `Assets/Sim`. No MonoBehaviour, GameObject or scene APIs. Unity math types (`Vector2`, `Vector3`, `Color`, `Mathf`) are allowed for headless tests.
- Data uses `AncientWarfare.Data` under `Assets/Data` and references no project assembly. Sim references Data; Presentation references Sim/Data; UI/Input reference Presentation/Sim/Data.
- Reuse the existing `SoldierStore`, `SpatialHashGrid`, `FormationLayout` and `SimRandom`; do not redefine shared foundations in another module.
- `SoldierStore.Count` includes dead tombstones. Iterate only valid indices and check `IsAlive` where required. Formation slots use `MemberStart + localSlot`; deaths do not compact members.
- `SpatialHashGrid.QueryNeighbors` returns bounding-box candidates, not exact-radius/live-only results. Apply the distance/team/alive filter needed by the caller and reuse the supplied buffer.
- Layout offsets are `(right, forward)`; ground vectors are XZ. Sim yaw/facings and terrain slopes are radians; camera Euler angles are degrees. Follow the source conversion at rendering boundaries.
- Preserve the fixed 20 Hz tick and system order. Use the enqueue API for battle orders; deployment placement is immediate through the bootstrap's phase/zone checks.
- `SimRandom` is a mutable SplitMix64 struct. Preserve the separately seeded combat/projectile streams, their call order and current strict comparisons/index tie-breaks. Pass by `ref` when advancing a stream in a callee; do not assume dictionary iteration gives deterministic simulation ordering.
- Avoid new per-tick allocations and LINQ in hot loops; reuse buffers/lists. Existing allocations are not permission for unrelated cleanup in a scoped task.
- Keep GUI state restoration and menu/phase/input gates. UI attaches through `BattleBootstrap.Created`; Presentation does not reference UI.
- Keep material instancing and shader retention. Runtime-created materials do not guarantee player-build instancing variants survive stripping.
- Comments explain only a non-obvious constraint; avoid docstring essays.

## Tests and delivery

- Simulation/data tests belong in `Assets/Tests/EditMode` (`AncientWarfare.Tests`). Runtime boot/menu/render gates belong in `Assets/Tests/PlayMode`.
- Test observable outcomes, hand-computed formulas, deterministic repeat runs and relevant empty/single/dead/routed/paused cases. Assert a behavior actually occurs; avoid vacuous assertions.
- Use the complete commands in [onboarding verification](AI_ONBOARDING.md#verification-windows--git-bash). Never use `-quit` with `-runTests`. Inspect fresh XML and matching logs, not just a wrapper exit code.
- Existing test asmdefs use `optionalUnityReferences: ["TestAssemblies"]`. Do not also add duplicate explicit TestRunner assembly references.
- Write only assigned files, preserving unrelated work and existing `.meta` files. Run Unity only when the task authorizes it. No installations or settings/permission changes without authorization. Do not commit or push unless explicitly requested by the user.
- Report files changed, checks actually run/results, deviations from reference/current behavior and remaining blockers. Do not report inferred gameplay/FPS as observed.
- Update the owning guide when changing a documented interface, command or completed feature. Use [WORKER_STARTER.md](WORKER_STARTER.md) to make boundaries explicit.
