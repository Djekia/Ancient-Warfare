# Contributing to Ancient Warfare

Thanks for your interest in **Ancient Warfare**, a battle-only real-time tactics game built in Unity 6 (MIT licensed). All skill levels are welcome — documentation, translations, data/balance tweaks, and small code fixes are equally valuable.

## Read before you start

1. [AGENTS.md](AGENTS.md) — hard constraints that prevent integration failures (assembly order, 20 Hz tick, seeded RNG, ground coordinates).
2. [docs/AI_ONBOARDING.md](docs/AI_ONBOARDING.md) — architecture, ownership table, runtime flow, and verification commands.
3. [docs/CONVENTIONS.md](docs/CONVENTIONS.md) and [docs/INTERFACE_CONTRACT.md](docs/INTERFACE_CONTRACT.md) — code rules and API contracts.
4. [docs/FILE_GUIDE.md](docs/FILE_GUIDE.md) — what every file does (generated from source by `tools/docs/build_file_guide.py`; do not hand-edit).

## Setup

- **Unity 6000.6.8f1** (Built-in renderer, legacy Input Manager, IMGUI). Open the repository root as a Unity project.
- The Test Runner contains **281 EditMode** and **117 PlayMode** tests (last full green run: 2026-12-12). Run both suites before submitting a code or data PR.
- To play on Windows, run `Play Ancient Warfare.bat` or build via `Assets/Editor/SceneSetup.cs`.

## Architecture rules (must not break)

- `Data` has no project-assembly dependencies; `Sim` references `Data`; `Presentation` references `Sim`/`Data`; `UI` and `Input` reference `Presentation`/`Sim`/`Data`. Never make `Presentation` reference `UI`.
- Simulation code stays free of `MonoBehaviour`, `GameObject`, and scene APIs (Unity math types are fine).
- Keep the fixed **20 Hz tick**, soldier SoA arrays, tombstone deaths, stable indices, and the existing seeded `SimRandom` streams.
- Sim yaw/facings and terrain slopes are **radians**; ground coordinates are **XZ**; camera Euler angles are **degrees**.

## Good first contributions

Look for issues labelled `good first issue`. Typical low-risk starting points:

- **Translations**: English/Russian/Azerbaijani strings in `Assets/Data/Localization.cs` (English strings are the stable keys; leave them untouched).
- **Documentation**: README, `docs/UNIT_KITS.md`, controls/keybinding guides, onboarding clarifications.
- **Data & balance**: unit and faction definitions in `Assets/Data/` with matching EditMode test coverage.
- **Small bug fixes**: a repro, a focused fix, and a regression test in `Assets/Tests/`.

## Pull request checklist

- [ ] One focused change per PR — no unrelated formatting or generated-file churn.
- [ ] Describe what changed, why, and how you verified it (EditMode/PlayMode results if Unity was used).
- [ ] Link the issue it fixes (`Fixes #123`).
- [ ] Add or update tests for code/data changes; do not lower soldier counts or simulation frequency to hide performance issues.
- [ ] Keep the MIT license header/notice intact.

## Reporting bugs

Open an issue with the Unity version, a minimal repro, expected vs. actual behavior, and any relevant log lines. Screenshots or short clips help for UI and camera issues.

By contributing you agree that your contribution is licensed under the project's [MIT License](LICENSE).
