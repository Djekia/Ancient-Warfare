# Worker Conventions — AncientWarfareUnity

Read `DESIGN_SPEC.md` first. These rules keep worker output consistent and integrable.

## Source of truth
Godot repo: `C:/Users/user/Desktop/Dev/Total war/1716b6d5/ancient_warfare`.
Port the named `.gd` file faithfully unless the task says otherwise. Read the actual
source — do not invent formulas. Balance numbers must match the source exactly.

## Code rules
- **Sim layer is pure C#** (`AncientWarfare.Sim` namespace, `Assets/Sim/...`). No
  MonoBehaviour, no GameObject, no scene APIs. `UnityEngine.Vector3/Vector2/Mathf`
  math structs ARE allowed (they work headless). This keeps the sim EditMode-testable.
- Data layer: `AncientWarfare.Data` namespace, `Assets/Data/...`, refs Sim.
- Presentation/UI/Input: `AncientWarfare.Presentation` etc., may use UnityEngine fully.
- Use the existing foundation (do not redefine):
  - `SoldierStore` (SoA): `Count`, `Positions/PrevPositions/Velocities` (Vector3[]),
    `Facings/Hp/Morale/Fatigue` (float[]), `FormationIds/SlotIndices/States` (int[]).
    `Spawn(formationId, slotIndex, pos, maxHp, baseMorale) -> id`, `SnapshotPrevious()`,
    `Kill(i)`, `IsAlive(i)`. `SoldierState { Forming, Moving, Fighting, Routing, Dead }`.
  - `SpatialHashGrid(cellSize)`: `Rebuild(Vector3[] positions, int count)`,
    `QueryNeighbors(Vector3 pos, float radius, List<int> buf) -> List<int>` (candidates
    in radius bounding box; caller does exact distance test; descending index per cell).
  - `FormationLayout`: `Line/Column/Square/Wedge/Loose(...) -> Vector2[]` (x=right,y=forward).
  - `SimRandom` (struct, SplitMix64): `new SimRandom(seed)`, `NextFloat() [0,1)`,
    `Range(min,max)`, `NextInt(maxExclusive)`. Pass by `ref` to keep one stream.
- Fixed 20 Hz tick. Tombstone deaths (never swap-remove). Stable soldier indices.
- Determinism: one seeded `SimRandom` stream, fixed call order, strict `<` tie-breaking,
  ascending soldier index. No `Dictionary` iteration order dependence in sim logic.
- No per-tick allocations in hot loops (reuse buffers/lists). No LINQ in tick paths.
- Comments: only for non-obvious WHY. No docstring essays.

## Tests (required for every module)
- EditMode NUnit tests in `Assets/Tests/EditMode/`, namespace `AncientWarfare.Tests`,
  asmdef `AncientWarfare.Tests.EditMode` (already refs Sim + Data).
- Test formulas against hand-computed values; test determinism (same seed twice);
  test edge cases (empty, single, dead soldiers). Aim for meaningful coverage.
- Run headless: `bash tools/run_tests.sh` from the project root. Parse the XML summary.
  **Never use `-quit` with `-runTests`.** First run after new files may need a repeat.

## Delivery
- Write files directly to your assigned paths (disjoint from other workers). Do not
  touch files outside your task's file list. Do not run Unity yourself unless asked.
- Report: files written, tests added, any deviation from source and why. Terse.