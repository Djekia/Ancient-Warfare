<div align="center">

![Ancient Warfare](Assets/Resources/Menu/roman-empire-bg.jpg)

# ⚔ Ancient Warfare

**A Total War–inspired real-time tactics game built from scratch in Unity 6 — eight ancient factions, siege battles, a thinking commander AI, and LAN multiplayer.**

![Unity](https://img.shields.io/badge/Unity-6000.6.8f1-000000?logo=unity&logoColor=white)
![Version](https://img.shields.io/badge/version-2.4-c0392b)
![Tests](https://img.shields.io/badge/tests-281%20EditMode%20%C2%B7%20117%20PlayMode-2e7d32)
![Languages](https://img.shields.io/badge/languages-EN%20%C2%B7%20RU%20%C2%B7%20AZ-1f6feb)
![Platform](https://img.shields.io/badge/platform-Windows-555)

</div>

---

## About

**Ancient Warfare** is a standalone, battle-only RTS in the spirit of *Rome: Total War* and *Rome II*. Pick one of eight ancient powers, build an army from its roster, deploy on a 400 × 400 m battlefield and fight real-time battles against a commander AI — or against a friend over LAN.

The game is a data-oriented C# simulation: hundreds of individually simulated soldiers at a fixed 20 Hz tick, drawn with GPU instancing, driven by deterministic seeded RNG. No per-soldier GameObjects, no physics engine.

## Highlights

- **8 factions** — Rome, Gaul, Carthage, Greece, Epirus, Seleucid, Parthia and Ptolemaic Egypt. Each has its own flag, colour palette, unit roster, army presets and pose-baked unit models.
- **16 battlefields** — open plains, forests, deserts, rivers, a wooded valley, a desert outpost, historical fields (Cannae, Zama, Gaugamela), a hill fort, walled cities and a mountain pass.
- **City siege** — battering rams crewed by infantry, gate integrity from intact → battered → critical → breached, wall towers firing on assaulting troops, wall garrisons, testudo cover.
- **Real-time tactics** — formations (line, phalanx, square, column, testudo…), move / attack / rally orders, drag-to-set width and facing, group hotkeys, veterancy, fatigue, cohesion under fire, spear brace against cavalry charges.
- **Morale & command** — army morale pool, general-death shock, rout and rally, one general's rally per battle.
- **Commander AI** — picks a plan (Hold, Advance, Flank, Assault), keeps a reserve, rotates exhausted formations, avoids missile zones on higher difficulties, reacts faster as difficulty rises.
- **Weather & time of day** — mud slows marches, wind throws missiles off line, the hour shortens sight.
- **LAN multiplayer** — TCP port 7777 host/join lobby with faction and preset choice, deterministic lockstep (10 Hz turns, 2-turn input buffer), desync detection via state hashes.
- **Three languages** — English, Русский, Azərbaycanca.
- **Mod-friendly data** — balance overrides (`balance_overrides.json`) and saved army compositions (`army_compositions.json`) load without a rebuild.

## Screenshots

<p align="center">
  <img src="Assets/Resources/MapPreviews/cannae.png" width="49%" alt="Cannae — open field">
  <img src="Assets/Resources/MapPreviews/walledcity.png" width="49%" alt="Walled city — siege">
  <img src="Assets/Resources/MapPreviews/gaugamela.png" width="49%" alt="Gaugamela">
  <img src="Assets/Resources/MapPreviews/mountainpass.png" width="49%" alt="Mountain pass">
</p>

*Battlefield previews — every map ships a baked overview image used in the Custom Battle picker.*

## Controls (in battle)

| Action | Input |
|---|---|
| Pan camera | `W A S D` / arrow keys (`Shift` = fast), middle-mouse drag |
| Zoom | Mouse wheel |
| Rotate camera | `Q` / `E`, middle-drag (free camera) |
| Raise / lower camera · tilt | `X` / `Z` · `V` / `C` |
| Select formation / box-select | Left click / left drag (`Shift` adds) |
| Cycle friendly formations | `Tab` or `.` `,` |
| Move / attack | Right click (right drag = width & facing, hold = destination preview) |
| Save / recall groups | `Ctrl+1–9` / `1–9` (double-tap recalls and focuses the camera) |
| Pan to general / selection | `Home` / `End` |
| About face · cancel orders | `J` · `Backspace` |
| Jump to latest battle event | `N` |

Camera styles: *Standard* (zoom tilts toward ground level, Rome II style) and *Classic Total War* (manual pitch). Everything is rebindable in **Settings → Controls**; the in-game manual lists every binding.

## Getting started

**Requirements:** Unity **6000.6.8f1** (Unity 6) with Windows build support. The repository is source-only — the built player (`Build/`) is not committed.

1. Clone the repo and open the folder in Unity Hub.
2. Open `Assets/Scenes/Battle.unity` and press **Play** — the main menu, Custom Battle, deployment and live battle all run from that scene.
3. To build: *File → Build Profiles → Windows*, output to `Build/AncientWarfare.exe`; `Play Ancient Warfare.bat` then launches it in one click.

**Tests:** 281 EditMode + 117 PlayMode tests — run them in the Unity Test Runner or with the CLI commands in [`docs/AI_ONBOARDING.md`](docs/AI_ONBOARDING.md#verification-windows--git-bash).

## How it's built

| Layer | Role |
|---|---|
| `Assets/Data` | Data definitions and catalogs — factions, units, battlefields, localisation |
| `Assets/Sim` | Pure C# battle simulation: soldiers, formations, combat, projectiles, morale, AI, navigation, terrain |
| `Assets/Presentation` | Scene-side rendering and input: GPU-instanced soldiers, terrain, camera, battle event feed |
| `Assets/UI` | IMGUI views: main menu, HUD, minimap, army builder, multiplayer lobby, results |
| `Assets/Tests` | EditMode + PlayMode test suites |

- **Fixed 20 Hz tick**, decoupled from rendering; the renderer interpolates between previous and current soldier positions.
- **Structure-of-arrays soldier store** with tombstone deaths and stable indices; spatial hash grids for neighbour queries; allocation-free A* navigation.
- **GPU instancing** (`Graphics.DrawMeshInstanced`) with pose-baked unit models (idle / walk / attack) — no per-soldier renderers.
- **Deterministic seeded RNG** streams (SplitMix64): the same seed and inputs replay the same battle, which is what makes lockstep multiplayer and the balance harness possible.
- **Assembly boundaries** — `Data → Sim → Presentation → UI`, one-way, enforced with `.asmdef` files.

## Unit stats

Select one of your formations to see its stats in the detail panel above the unit cards.

| Label | What it means |
|---|---|
| ATK | Attack helps melee and missile attacks hit and sets the base damage of a hit that gets through. |
| DEF | Defense makes incoming melee and missile attacks less likely to hit. |
| ARM | Armor reduces damage from unblocked melee and missile hits. |
| MOR | Starting morale sets how steady soldiers are at the start of battle, and low morale during battle can make a formation rout. |
| SPD | Speed is the base movement rate in metres per second, with fatigue, formation shape and terrain affecting the actual march. |
| AMM | Ammo lists the starting number of shots per soldier, which only missile units can fire. |
| KIL | When AMM is absent, KIL shows the kills credited to the formation in the current battle. |
| FORM | Formation shows the planned shape and its width in files (soldiers across). |
| MEN | The two numbers show surviving soldiers out of the formation's starting headcount. |
| Strength bar | The upper horizontal bar fills according to surviving soldiers as a share of the starting headcount. |
| Morale bar | The lower horizontal bar starts full in deployment and shows the current average morale of surviving soldiers once the battle simulation updates. |
| Stamina strip | The strip on the right shows surviving soldiers' average stamina, which falls with exertion and recovers at rest, with low stamina slowing movement and reducing melee damage. |
| Ammo pips | On missile cards the pips show average shots remaining per surviving soldier rounded up, with at most 10 pips displayed. |
| Veterancy | The rank shown as gold marks or an R number rises as the formation earns experience through damage and kills, improving melee damage and reducing fatigue drain and morale loss from casualties. |

## Documentation

- [Unit stats](#unit-stats) — what the numbers and bars on unit cards mean
- [`docs/DESIGN_SPEC.md`](docs/DESIGN_SPEC.md) — vision, architecture and roadmap
- [`docs/INTERFACE_CONTRACT.md`](docs/INTERFACE_CONTRACT.md) — API contracts between layers
- [`docs/AI_ONBOARDING.md`](docs/AI_ONBOARDING.md) — build, test and verification commands
- [`docs/UNIT_KITS.md`](docs/UNIT_KITS.md) — unit model pipeline
- [`docs/FILE_GUIDE.md`](docs/FILE_GUIDE.md) — what lives where
- [`CHANGELOG.md`](CHANGELOG.md) — release-by-release history (current: **2.4**)

## License

[MIT](LICENSE) © 2026 Celil Qafarzade — free to use, fork and build on.
