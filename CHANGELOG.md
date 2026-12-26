# Changelog — AncientWarfareUnity

## 2.4 · 2026-12-12

Rome II feel pass over the battle camera, controls and notifications. Full suites on this tree: **281/281 EditMode** and **117/117 PlayMode** pass (fresh `Logs/rome2-editmode.xml` / `Logs/rome2-playmode.xml`); the Windows player builds clean.

- **Rome II camera**: zoom now tilts the view — closing in drops toward a ground-level angle, zooming out climbs toward the overview (log-scale curve, `RtsCamera.PitchForDistance`). Keyboard and edge pan accelerate and glide out (Rome II accel/decel) instead of starting and stopping instantly. Focus jumps (Tab cycle, group recall, minimap clicks, event jumps) tween over ~0.45 s instead of teleporting. X/Z height and V/C pitch join WASD pan, wheel zoom and Q/E yaw.
- **Camera style setting**: *Standard* (zoom tilts, the Rome II default) and *Classic Total War* (manual pitch, the wheel only changes distance) — the two camera schemes Rome II itself ships. Settings → Camera.
- **Tactical map view**: a locked top-down overview pose (86° tilt at 320 m), rebindable in Settings → Controls; deep zoom approaches it naturally through the tilt curve. Unbound by default because Tab is cycle-selection here.
- **Rome II battle keys** (all rebindable, defaults taken from Rome II's own `default_keys.xml`): `.` / `,` step through friendly formations, Backspace cancels orders, J about-faces the selection, Home pans to the general, End pans to the selection, N (intelligent zoom) jumps the camera to the latest battle event.
- **Battle event notifications**: gate breaches, friendly routs, either general falling and either army breaking are detected from sim state once per frame (`BattleEventFeed`) and shown in a fading strip under the battle bar (`BattleEventNotifier`) in English, Russian and Azerbaijani. The strip is the intelligent-zoom target.
- Controls reference (main menu manual) documents every new binding in all three languages.
- Test adaptation: `ResumePreservesCameraPose` completes the focus glide before capturing the pose (assertions unchanged). 15 new `CameraRome2Tests` pin the tilt curve, pan inertia, tactical view, focus glide, height offset, selection stepping, about face, the event feed (breach/rout/general death) and the keybind table.

## 2.3.1 · 2026-12-12

Improvement pass over 2.3 (seven parts, each tested before moving on). Full suites on the final tree: **281/281 EditMode** and **102/102 PlayMode** pass; Windows player builds clean (240,664,337 bytes, 0 errors).

- Multiplayer desync detection: TURN packets now carry a state hash (FNV-1a over quantized soldier positions/HP/states); divergence raises a DESYNC warning naming the turn instead of silently splitting. Lockstep gate also runs from the first battle tick.
- Shadow quality now honors the Settings choice everywhere (scene setup no longer stomps cascades/distance/resolution); Ultra quality tier distance corrected to match the runtime profile (150 m → 360 m).
- Custom Battle shows a live preview thumbnail of the selected battlefield (all 18 maps ship baked previews; a guard test fails any future map missing one).
- CPU difficulty is reaction speed: re-plan cadence scales Easy 8 s / Standard 4 s / Hard 2.5 s, and Standard/Hard commanders route advance destinations around enemy missile range discs (Easy does not).
- Horses trot: generated cavalry rigs shipped with static-leg walk clips; a trot gait (diagonal pairs, leg fold, body bob) is now authored into the walk action and 16 mounted units re-baked with 16 walk poses.
- Spear brace: stationary spear formations in Line/Phalanx/Square blunt frontal charges (damage ×0.3, knockback ×0.25, shock ×0.35); spears deal ×1.3 damage to cavalry generally.
- Cohesion under fire: landed arrows disorder the struck formation (decays after 4 quiet seconds), scaling its effective cohesion in melee.
- Two new battlefields: **Mountain Pass** (defile — twin massif wall chains pinch the field to one throat) and **City Interior** (both armies muster inside the walls for a street fight over the plaza). Catalog is now 18 maps.

## 2.3 · 2026-12-11

- Baselines re-verified on the current tree: **267/267 EditMode** and **94/94 PlayMode** tests pass, and the Windows player builds clean (224,214,713 bytes, 0 errors). Full suites run on 2026-12-11.
- Added LAN / VPN multiplayer (TCP, port 7777): host/join lobby with faction and preset choice, ready handshake, and a deterministic lockstep battle feed (10 Hz turns — 2 sim ticks per turn — with a 2-turn input buffer). Both players deploy and fight the same seeded battle; the host's setup (map, weather, mode, siege attacker, rams) seeds the match.
- Added city siege depth: the attacker can bring up to two battering rams that an infantry formation crews to hammer a gate (column layout and axes speed the work); defenders stiffen their gate while standing near it, and wall towers fire volleys at assaulting soldiers. Gates progress intact → battered → critical → breached, and a breach opens a real gap in the wall ring.
- Added wall garrisons: a formation can mount a tower or wall segment and fight from height.
- All factions now field pose-baked unit models (idle / walk / attack poses, GPU-instanced, no per-soldier renderer). Units without a baked model fall back to the procedural class meshes.
- Balance can be patched externally from `balance_overrides.json`, and player-built army compositions save to `army_compositions.json` (both keyed by unit name, no rebuild needed).
- Three languages: English, Russian, Azerbaijani.

## 2.2 · 2026-12-08

- Added the approved Roman Hastati and Triarii models to the game. Hastati carry a short sword, and Triarii carry the long spear with red equipment and three helmet feathers.
- Reworked Roman Militia, Velites, Auxilia, and Sagittarii with separate equipment silhouettes. Militia use a spear and levy shield. Velites and Auxilia carry javelins. Sagittarii carry a bow and quiver.
- Baked idle, walk and attack poses for all six models into the shared instanced renderer. Each pose stays under 5,500 triangles, including equipment.
- Battlefield grown to 400 × 400 m (was 300 × 300). The red perimeter, camera limits, navigation grid, deployment zones and every catalog layout follow the new extent; the horizon mesh now runs out to the distance as continuous ground, so the field no longer reads as a plate floating over a flat backdrop.
- AI command layering: the commander picks a battle plan (Hold, Advance, Flank, Assault) every few seconds, commits a reserve once the line is engaged, rotates exhausted formations out of melee with the reserve, and leashes pursuit to the current plan instead of chasing routers across the map.
- Balance data can be patched from `balance_overrides.json` (persistent data first, then StreamingAssets) without a rebuild: absent fields keep their authored values. The faction roster is built once and cached instead of rebuilt on every call.
- Added a headless balance harness: preset mirror matchups run 150 s of battle and report kills, damage and survivors per side, asserting byte-identical results across runs.
- Added Veterancy. Formations earn experience from damage dealt and kills, rising Recruit → Seasoned → Veteran → Elite → Legendary; rank improves damage, steadies morale shock and reduces fatigue drain, and starts from the unit definitions.
- Added an army morale pool with general death effects. Each army has a slow strategic morale meter: losing the general takes a large bite, routing formations take more, and a collapsed army routs all its remaining formations at once. A low pool also raises each formation's rout threshold.
- Weather now bites in battle: mud slows marching, wind throws missiles off line, and the hour of day shortens sight. The battle bar shows the hour, wind strength and ground state beside the battle clock.
- Added siege depth. Column formations batter gates faster, towers fire volleys at attackers (reduced by testudo and structure cover), defenders stiffen a gate while they stand near it, and gates track intact → battered → critical → breached.
- The post-battle screen now lists kills and damage for every formation plus army totals and an MVP, not just casualties.
- Drill buttons in the tactical dock show their actual multipliers on hover, not only the prose description.
- Custom Battle can save the army you built and load it back later; compositions are kept per faction in `army_compositions.json`.
- Restyled the main menu tabs and the settings screen after Roman precedent: numbered bronze medallions, spaced capitals, laurel ornaments, plate panels and carved row edges. The main menu background art is unchanged.
- Added Parthia and Ptolemaic Egypt as the seventh and eighth factions, each with its own flag, colour palette, procedural soldier kit, unit roster and three army presets. Parthia fields horse archers, cataphracts and a Median spear line; Egypt fields a Ptolemaic phalanx, Machimoi levy, Galatian mercenaries, companion cavalry, skirmishers and African elephants.
- Added the general's rally: one morale-boost ability per army, per battle. It steadies every friendly formation within medium range of the general and nudges the army pool up; the AI spends it when its army is buckling, and the player gets a Rally button beside the battle clock.
- More map detail: every battlefield scatters extra groves and boulders across its flanks for cover and silhouette, on top of the existing camps, palisades, houses and tents.
- Verification: 262/262 EditMode and 94/94 PlayMode tests passed, and the Windows player built successfully.

## 2.1 · 2026-12-08

- Fixed units freezing in place while marching. A soldier who ended up standing inside blocked ground (knocked back into an obstacle, a structure raised over him, a slot squeezed into a tree line) had every candidate step rejected by the passability test, so he stopped dead and never recovered; an enemy formation could sit motionless for the rest of the battle while still holding a move order. Steering now detects the embedded state and walks him out to the nearest legal cell, and the escape/detour probes are at least one agent-clearance wide — a stationary soldier was only probing a few millimetres, which could never clear the clearance band around an obstacle.
- Formation anchors get the same treatment: an anchor standing on illegal ground is lifted onto the nearest passable cell so the march continues. Stalling is now measured as "no progress toward the waypoint" instead of "could not take a step", so a formation that slides along the same wall can no longer hug it forever while resetting the stall timer on every slide.
- Removed the remaining diagnostic instrumentation from the simulation and presentation (frame, tick, subsystem, morale and navigation probes).
- Added faction flags. Rome, Gaul, Carthage use the supplied reference banners; Greece, Epirus and Seleucid use a generated heraldry set. Each formation flies its army's flag on a pole above the troops in deployment and battle, and the flag now also appears next to the army name on both sides of the battle bar and in the faction selector of the custom battle screen.
- Soldiers are drawn 67% taller and 88% wider than in 2.0 (with matching blob shadows) so formations read as troops instead of dots at the strategic camera distance. Slot spacing, hit boxes and every gameplay distance are unchanged.
- Verification: 246/246 EditMode and 94/94 PlayMode tests passed, including two new freeze regression tests (ordered soldiers never stall on blocked ground; an embedded soldier walks out and ends on legal ground). Windows player rebuilt and smoke-tested menu → Custom Battle → Deploy Armies → live battle at 0:25 with flags on both armies, 59.9 FPS and a clean player log.
## 2.0 · 2026-12-07

- Removed the on-screen control hints completely: no legend in battle, no deployment hint under the top bar, and no Settings toggle left behind. The Controls reference in the main menu still documents every binding. A stale saved preference is migrated to off.
- Fixed random micro-freezes despite a steady reported FPS. Navigation was the main culprit: the AI issued roughly 80 path requests per second and each one flooded the whole 301 × 301 grid with BFS and cleared 90k cells. `NavQuery` now uses allocation-free A* with generation-stamped buffers and a deterministic binary heap, so it expands only the cells it needs. IMGUI styles no longer reassign the same font every frame, and audio source volumes are no longer rewritten every frame.
- Added a red perimeter around the playable battlefield. The terrain-following boundary is visible in deployment and battle and marks the outer limit of the ground armies can move and fight over.
- Increased the walkable deployment area inside the unchanged 300 × 300 m map: standard open-field zones grow from 80 × 133 m to 90 × 153 m per side, city zones gain depth, and coast/river zones widen within their terrain constraints. No map extent, terrain grid or camera limit changed.
- Added an EditMode test for repeated A* determinism with interleaved path requests.

## 1.9 · 2026-12-07

Hermes independent QA + feature pass.

**Bugs fixed**
- Loose order now actually does what its tooltip promises: its missile hit multiplier was 1.15 (easier to hit) and damage 1.15, contradicting "hard to hit with missiles, fragile in melee". It is now 0.70 hit / 1.00 damage while keeping the elevated melee fragility, with a live-impact test proving fewer arrows land on Loose than on Line.
- IMGUI font caching was keyed only by font size. Switching language at runtime reused the English Georgia face for Russian/Azerbaijani, so the documented OS fallback for ə, ğ, ı and ş never applied. Fonts are cached per (language, size) and a locale test verifies the faces are distinct and restored.

**New content and mechanics**
- Added the Seleucid Empire as a sixth faction: crimson-and-gold palette, its own procedural tiara/round-shield/royal-sarissa soldier kit, an eleven-unit roster and three presets (Seleucid Phalanx, Cataphract Hammer, Hellenistic Mix). New units include Cataphract, Companion Lancer, Camel Archer, Cretan Bowmen, Javelin Skirmisher, Scythed Chariot, Silver Shield and Seleucid Ballista, with full English/Russian/Azerbaijani strings.
- Added Gaugamela as a sixteenth battlefield: a dusty open plain with dry irrigation cuts, a royal camp, earthworks, trampled mustering lanes and deterministic scatter, tuned for massed cavalry.
- Area shock is now a real mechanic: heavy shot and scythed-chariot impacts lower nearby enemy morale with distance falloff, skipping friendlies and consuming no RNG. The existing per-projectile and per-charge shocks are unchanged.
- Skirmisher fall-back: units flagged as skirmishers (Javelin Skirmisher, Camel Archer) perform one automatic withdrawal away from the nearest enemy when their last missile is thrown, as a real queued move order rather than a cosmetic flag.
- Six-faction atlas/mesh support: the procedural soldier atlas is now one column per faction (six), with a constant count shared by UV math and texture construction.
- Verification: EditMode 242/242 and PlayMode 92/92 passed (eight new EditMode tests plus updated catalog assertions); Windows player rebuilt successfully and smoke-tested menu → Custom Battle → Seleucid Empire → Gaugamela → Deploy Armies → live battle at 0:56 with a clean player log; map previews regenerated for all 16 battlefields.
- Final integration pass: area shock now has a visible cue. A bounded, presentation-only pulse feed in `MoraleSystem` drives pooled expanding ground rings in `AreaShockView`, tinted by shock strength and draped over the terrain. The sim stays allocation-free and deterministic; an EditMode test covers feed publication, capping and draining.

## 1.8 · 2026-12-07

- Formation layouts are now a real combat mechanic, not just a visual arrangement. Line, Column, Square, Wedge, Loose, Phalanx and Testudo change melee hit chance, block chance, landed damage, missile accuracy, charge shock, movement speed and morale pressure. Testudo soaks missiles, Square and Phalanx resist frontal cavalry, Wedge hits harder on the charge, and Column/Wedge trade protection for speed. The tactical dock explains each drill's trade-offs in all three languages.
- Weather now affects perception and missiles as well as lighting. Fog, mist and rain shorten target acquisition and projectile reach for both melee and ranged units, with a visibility floor so battles stay playable.
- Added the Epirote League as a fifth faction with its own procedural soldier silhouette, colour palette, ten-unit roster and three army presets. Its headline units are the war elephant and the torsion ballista.
- Added Cannae and Zama as historical open-field battlefields, bringing the catalog to 15 maps. Each has its own authored terrain, surface regions, camps, landmarks and deterministic scatter.
- Scenery now casts real shadows and the terrain shader receives them. Directional light uses soft high-resolution shadows, and the Graphics quality setting controls shadow type, resolution, distance and cascade count.
- The in-battle control legend is now a compact localized panel instead of a block of untranslated English text, with a separate deployment and live-battle wording and resolution-aware sizing.
- Verification: 234/234 EditMode and 92/92 PlayMode tests passed, including new formation, weather, faction and map tests. Windows player rebuilt and smoke-tested from menu -> Custom Battle -> Epirote League -> Cannae -> Deploy Armies -> live battle with a clean player log.

## 1.7 · 2026-12-07

- Added full Russian and Azerbaijani localization with English as the stable catalog key set. Language selection lives in Settings → Interface and persists in `PlayerPrefs`; `Reset all` restores English.
- Menu, Controls reference, Settings, Custom Battle, HUD, pause menu, tactical command dock, unit cards and battle results now translate their labels, tooltips, hints and dynamic summaries. Faction, army preset, unit, map, weather and battle-mode names resolve through the same catalog.
- IMGUI styles use a locale-aware OS font fallback chain so Cyrillic and Azerbaijani letters (ə, ğ, ı, ş) render without missing glyphs. Cached strings and GUIContents rebuild when the language changes; shared fonts are no longer destroyed by individual views.
- Added EditMode locale tests covering catalog completeness for both languages, unknown-key fallback, persisted selection, reset behavior and style-cache invalidation.
- Verification: 228/228 EditMode and 92/92 PlayMode tests passed. Windows player rebuilt and smoke-tested from menu → Settings → Interface → English → Russian → Azerbaijani → Custom Battle → Deploy Armies, including a selected unit card and the tactical dock. No clipped menu, settings, setup, HUD or dock text was found in the captured screens.

## 1.6 · 2026-12-07

- The playable battlefield is now 300 × 300 m (HalfExtent 150, 301 × 301 one-metre cells) instead of 180 × 180 m. Terrain height/blocked masks, surface effects, the spatial hash, camera pan/zoom limits and all authored map layouts share the new extent. Deployment rectangles scale with the field: standard maps now give each side 80 × 133 m, up from 48 × 80 m, and every zone remains passable and structure-free.
- Authored layouts scale once in `BattlefieldCatalog.Get()`. Long terrain features, rivers, roads, walls and bridges scale with the field; houses, towers and tents keep human-sized footprints. Authored scatter now samples the authored extent before scaling, while post-scale enrichment samples the full 300 m field, so trees and rocks no longer land outside the map.
- Camps, palisade lines, houses and tents are denser and more detailed across every battlefield. Walled cities grow their interiors 1.25× before the global field scale, with extra longhouse rows, broader street grids and denser suburban blocks.
- Gates and doors now read as reinforced siege hardware: iron bands and straps between stone jambs, a lintel and a worn threshold, in addition to the destructible gate state introduced in 1.5.
- Custom Battle preset rosters compress their rows to fit the 252 px roster panel. Ten-unit Roman rosters now keep every row, count and +/- control inside the panel with legible 18 px text, clear of the totals and the Battlefield and rules section.
- Verification: 224/224 EditMode and 92/92 PlayMode tests passed; all 13 map previews regenerated at the new extent; Windows player rebuilt and native smoke-tested from menu -> Custom Battle -> Deploy Armies -> a running battle with a clean player log.

## 1.5 · 2026-12-07

- City Siege is now a siege rather than a flag race. Hillfort, Walled City and Great City have destructible gates that block movement until assaulted; the courtyard flag does not score control until a gate is breached. Right-click a gate to storm it, or let the CPU commander assign one breaching formation automatically.
- Added the Border Fortress: a fourth walled city map with two gates, night lighting, a clear courtyard flag and a compact street grid. The walls, gate footprints and breach state are all covered by EditMode tests.
- Gate breaches clear the authoritative blocker cells, reopen real routes through the wall, drop the gate geometry from the static scenery mesh and update the HUD gate counter.
- Fixed the river marching-visibility regression. The failing case was a test camera that only covered +/-62 m of the 180 m battlefield, so soldiers keeping a far-flank X while crossing in Z projected off-screen; the overview now frames the full field and the pixel probe is bounds-safe.
- Rebuilt the Windows player from current source and ran the native smoke path: menu -> Controls/Settings -> Custom Battle -> City Siege -> Walled City -> Deploy Armies -> begin battle, with a clean player log.

## 1.4 · 2026-12-06

- Deployment zones roughly doubled: 48 × 48 m per side on the standard maps (was 32 × 36 m), 34 × 56 m on Coast where the sea limits the shore strip, and River Crossing keeps both armies clear of the water. Every zone stays structure-free, passable and non-overlapping.
- Formations now face the direction you place them. Soldiers spawn with their formation's facing and a deployment placement updates the previous-facing snapshot too, so a frozen deployment clock no longer renders the stale heading; a deployment drag that cannot fit the rigid group plan still places each formation with the dragged facing instead of doing nothing.
- Armies may field 14 formations per side (was 12).
- The left-drag selection box is always drawn, with a brighter frame and corner brackets; it used to disappear whenever the controls hint was switched off.
- River crossings no longer jam: a moving line narrows to the passable width of a bridge or gate and restores its ordered width on open ground, blocked slots are pulled in along the rank line instead of being thrown onto a bank, soldiers queue behind a friendly who is already fighting instead of shoving, and flanking flow is suppressed where there is no room to flow.
- Retreating formations follow a real route. The retreat point is snapped to passable ground and aimed along the first leg of the path from where the soldiers actually are, so a rout funnels over a bridge or ford instead of pressing into the bank.
- The CPU commander confirms its straight-line target with a real path: an unreachable enemy is skipped and a target that needs a long detour around water loses to a neighbour that is close on foot.
- The main menu credit is now a bronze plaque with a laurel-wreathed medallion, and the Controls, Settings and Custom Battle screens share a carved-stone and bronze treatment with laurel ornaments, corner studs and a highlighted Deploy Armies button.

## 1.3 · 2026-12-05

- All four factions now field real animated 3D soldiers. Carthage, Gaul and Greece each have their own infantry, skirmisher, general and cavalry rigs, and Rome gains an Equites cavalry model; before this every non-Roman unit and all cavalry were drawn from box-and-cylinder primitives.
- The five Roman infantry models are regenerated in the same shared style (banded armour, scutum, pilum on the back, transverse crest for the Consul). The original supplied rigs stay in `../roman-units` and can be re-baked to revert.
- Added `tools/art/generate_units.py`, a parametric Blender generator for those sixteen rigs (shared skeleton, per-unit helmets, armour, shields and weapons, procedurally authored idle/walk/attack clips, and a horse with its own bones for mounted units).
- The bake now takes any rig root and optional unit list, and the runtime assets moved from `Resources/RomanUnits` to `Resources/Units`.
- Fixed the Roman unit bake. The glTF importer leaves `attack` as the armature's active action, which overrode clip selection, so every baked idle and walk pose was really an attack frame. Idle and walk now come from their own clips; each baked pose was checked against its source clip.
- Roman units now play a four-pose idle loop instead of standing frozen.
- Raised the baked pose budget from 1,800 to 3,000 triangles per pose. Exposed back faces dropped from up to 0.66% of a frame to under 0.09%, and silhouettes now sit within about 1% of the source rigs.
- The instanced soldier shader draws both sides and lights back faces, so thin shields, cloth and decimation artifacts no longer appear as holes.
- `tools/live_smoke.ps1`, `tools/run_tests.sh` and the onboarding verification commands now use the current project path.
- Every battlefield now carries man-made landmarks. Each of the nine maps gained a seeded camp, palisade lines, houses and tents placed outside the deployment zones and the central meeting ground, and their footprints are real cover and blocking structures rather than decoration.
- Scenery gained two material families, canvas and banner, so tents, awnings and camp standards are no longer painted in stone or timber colours.
- Terrain gained slow drifting cloud shadows and a grass blade plus lush/dry variation layer, and ground cover is denser (spacing 1.75 m to 1.6 m).
- Added `Assets/Tests/PlayMode/MapPreviewTests.cs`, which renders one 1280×720 overview PNG per battlefield into `Logs/MapPreviews` and asserts a full field with no error-shaded surfaces and at least one camp, palisade, house and tent per map.

## 1.2 · 2026-12-05

- Rebuilt the battle results with larger right-aligned numbers, higher contrast, full formation rows, clear army totals and the match outcome.
- Expanded both deployment zones to 32 × 36 m across all nine maps, an increase of about 48% over 1.1.1.
- Custom Battle lets you control either army or watch two CPU armies. Choose factions, presets or individual formations, the map, weather, difficulty and a time limit. Field Battle, Timed Battle and Hold Ground have separate victory conditions.
- CPU armies distribute their targets, approach with ranged and mounted units by role, and position generals behind nearby infantry. Defensive formations pursue within a shorter range, move orders stay active through incidental contact, and spent missile formations switch to melee.
- Added the menu credit “By Qafarzade Celil.”

## 1.1.1 · 2026-12-05

- Expanded both deployment zones on each battlefield from 24 × 28 m to 26 × 30 m. Initial ranks still fit inside the ground outline.
- Rebuilt Settings around separate label, control, and value columns. The footer has its own space, and the key-binding list scrolls independently.
- Replaced the old Controls text with five reference pages for camera, selection, orders, army layouts, and battle. The guide displays current key bindings and links directly to the rebind screen.
- Added settings for camera rotation speed, formation labels, ground deployment outlines, and menu highlight animation. The Audio tab now labels interface click volume by what it controls.

## 1.1 · 2026-12-05

- Reworked the main menu and custom battle setup. The battle HUD keeps faction names in the upper-left and shows the battlefield and elapsed time when the center has room. Formation labels clear the HUD controls.
- Added an original stereo score. The menu plays *Before the Standards* and battles play *Across the Ford*.
- Expanded deployment to 24 × 28 m per side across the nine battlefields. Ground outlines and the minimap show the same limits used by placement. Initial formations fit their full ranks inside those outlines.
- Reworked all nine landscapes with new landmarks, terrain palettes and lighting. Additions include coastal ruins and a shrine, a desert caravan camp, woodland shelters, Plains farm walls, mountain pass posts, a masonry river bridge, Crossroads courtyards, a valley hamlet, and outpost palm groves.
- River Crossing has two passable routes: the western masonry bridge and the central shallow ford. The former eastern and outer fords are blocked by water.
- The five Roman models and the diagonal formation movement from the preceding Windows build are included in this numbered release.

## 2026-11-14 — Camera reset and detached formation banners

- Restart and new-map deployment no longer inherit the previous camera yaw, pitch, zoom or
  smoothing state. `RtsCamera.ResetView` immediately restores the default deployment view;
  returning from the menu with Resume preserves the chosen camera pose. Q/E rotation remains.
- Both fresh-battle camera cases failed before this repair (`Logs/visibility-diagnostic.xml`)
  and pass afterward, alongside Resume preservation (`Logs/temporal-visibility.xml`).
- Reproduced misleading empty-ground banners in a 60-second battle/order scenario: pursuit
  scattered surviving formations across 44–68 metres, leaving some centroid banners 12–40 metres
  from the nearest living member (`Logs/formation-spread.log`). This can look like a living unit
  has vanished although its soldiers are elsewhere. Banners now use a nearby living survivor
  when their centroid is more than 2 metres from every member; compact formations stay centered.
  This changes only the presentation snapshot, not combat, routing, selection or simulation bounds.
- The split-survivor regression failed at a 30-metre banner gap before the repair; its compact
  control passed (`Logs/banner-red.xml`). Dead members are excluded and alive counts retained.
- Seven standalone Windows visibility tests passed before this banner repair
  (`Logs/player-visibility.xml`), including 436/1200 bodies, repeated-frame poses/casualties and
  grassland/river marching. No separate GPU/body-rendering failure has been reproduced; this entry
  does not claim to fix an unproven rendering fault. Desktop input stopped at a foreground-window
  guard failure; final native verification uses automated Windows-player tests rather than
  claiming an interactive smoke check.
- Final editor suites: 181/181 EditMode and 85/85 PlayMode passed
  (`Logs/visibility-green-editmode.xml`, `Logs/visibility-green-playmode.xml`). Final standalone
  Windows-player checks passed 26/26 (`Logs/visibility-green-player.xml`), covering body pixels,
  normal-frame battle orders, detached banners, camera reset/resume and terrain regressions.
  Existing obsolete-API and unused-field warnings remain. The release Windows player rebuilt
  successfully (`Logs/visibility-build.log`); `Build/AncientWarfare.exe` uses the updated presentation
  assembly. The existing launcher still points to this build. Interactive post-build verification
  was not repeated after the foreground guard failure.

## 2026-11-14 — Post-v1.3 battlefield transform repair

- Reproduced the disappearing ground / tilted scenery / floating units in the shipped player
  with friendly units selected and the pointer over an enemy.
- `EnemyHoverView` was attached to `BattleBootstrap` and added its sword `SpriteRenderer` to
  that same GameObject. Billboarding, moving and pulsing the sword consequently transformed
  the battle root, including terrain, scenery, collider and camera. Instanced soldiers stayed
  in simulation world coordinates. The sword now lives on its own child GameObject.
- Removed the unconditional `Start` / `VerifyProbe` coroutine from `BattleBootstrap`; it was
  still auto-launching battles, changing maps, issuing orders and capturing screenshots.
- Added four hover-transform regressions (grassland, mountain, river, forest) and extended
  the startup-menu regression beyond the probe's 1.5-second delay. All five failed against
  the unfixed source for the expected reasons (`Logs/hover-red.xml`).
- Verification after repair: 181/181 EditMode and 74/74 PlayMode tests passed
  (`Logs/hover-green-editmode.xml`, `Logs/hover-green-playmode.xml`); the Windows player rebuilt
  successfully (`Logs/hover-build.log`). Native checks confirmed the mountain enemy-hover
  sword/ring with a friendly selected, camera pan/rotation/zoom, issuing movement/attack input,
  starting combat, restarting into deployment, and switching to River Crossing without terrain
  collapse. Startup remains at the menu. The current player log contains no exception/error
  matches. All nine maps and long-session performance have not been exhaustively tested.
- Version audit: the changelog's last numbered release is 1.3, but `PlayerSettings.bundleVersion`
  is still 1.0 and the launcher comment says v1.1. No release-number change is included here.

## 2026-11-14 — Version 1.3: attempted shared-mesh repair

**Correction:** the historical "fixed" claim below was disproved by native reproduction.
Copying shared primitive meshes did not fix the battle-root transform bug described above;
the claimed causal link between primitive bounds and terrain disappearance was not established.

The real cause of the battlefield vanishing mid-battle (ground disappears, units float in a
brown void, only a far strip of terrain remains) — triggered when you **select units or order
them to move**. Found by reproducing it with an automated select/order probe and confirmed fixed
with the game's own screenshots. Verified: licensed Unity EditMode 181/181 + PlayMode 70/70,
offline compile 7/7, fresh Windows build, clean boot. Not committed.

### Root cause
- `CorpseView`, `ProjectileView` and `FormationPreviewView` each grabbed Unity's **built-in shared
  mesh** (`GameObject.CreatePrimitive(...).GetComponent<MeshFilter>().sharedMesh`) and then set
  `.bounds = 600×80×600` on it. Those primitive meshes are **global engine resources**, so this
  mutated a shared mesh for the whole player. When these views activated — corpses/projectiles in
  combat and the ghost preview on a move order — the corrupted shared mesh knocked out the
  **terrain renderer**, so the ground stopped drawing while units, rings and scenery kept rendering
  (the "flat map / floating units / sky" you saw). It was not the camera and not the heightfield.

### Fix
- All three views now take a **private copy** of the primitive mesh (`Object.Instantiate(...)`)
  before enlarging its bounds, so the global built-in meshes are never touched. The instanced
  corpses / arrows / ghost previews still render (and still never frustum-cull), and the terrain
  now stays drawn while you select and order units.

### Also in this build (from v1.2, retained)
- Soldier/shadow instanced-bounds override (armies no longer vanish when the camera pans off origin).
- Procedural unit animation, richer faction/class textures, always-distinct army colours.
- Reworked terrain shader (slope-aware rock, relief shading) + seeded grass/ground cover.

### Verification
- Reproduced the vanish with an automated select/order probe, then confirmed the terrain renders
  correctly during selection/orders after the fix (game-captured screenshots, no void).
- Licensed Unity Test Runner: **EditMode 181/181, PlayMode 70/70 (251 total, 0 failed)** — fresh
  `Logs/ai-editmode.xml` / `Logs/ai-playmode.xml`.
- Offline Roslyn compile 7/7 (0 errors); fresh Windows player (`Logs/ai-build-final.log`,
  Result: Success); boot smoke clean (no exceptions). Temporary diagnosis hooks were removed.

## 2026-11-14 — Version 1.2: attempted rendering repair + visual overhaul

**Correction:** this bounds workaround did not resolve the reported map collapse. Treat the
historical diagnosis below as superseded, not evidence that the terrain bug was fixed.

Fixed the mid-battle "map goes flat / 2D, units vanish" bug and overhauled battlefield and unit
visuals. Verified with the licensed Unity runner (EditMode 181/181, PlayMode 70/70), offline Roslyn
compile (7/7 assemblies), a 2031-assertion headless harness, and a fresh Windows player build
(~98 MB, clean boot). Not committed.

### The map bug — root cause & fix (`Presentation`)
- **Root cause:** `Graphics.DrawMeshInstanced` frustum-culls each batch against the *mesh's own
  bounds*, not the instance positions. The soldier/shadow meshes are ~2-unit primitives at the
  origin, and the battlefield-sized bounds override had been lost in the mesh-factory refactor.
  The moment the camera panned away from the origin during battle, the **entire army and its
  shadows were culled**, leaving bare ground — the "map loses its dimensions / becomes 2D" report.
- **Fix:** `SoldierRenderer` restores the `600×80×600` instanced-bounds override on all three class
  meshes **and** the blob-shadow disc (the same proven pattern already used by corpses, projectiles
  and the ghost preview). Armies now stay visible at every camera position on every map.
- Confirmed the terrain heightfield itself is genuinely 3D on all nine maps (headless check:
  mountain relief 12.7 m, coast 6.4 m, no NaN) — the "2D" look was the vanished armies, not flat
  terrain data.

### Battlefield visuals (`Presentation` terrain + scenery)
- **Terrain shader reworked** (`TerrainVertexColor.shader`): multi-octave procedural grain, dry
  grass patches, **slope-aware exposed rock** on steep faces, and height-based ambient occlusion +
  stronger sun shading so hills/ridges/valleys read as real relief instead of flat paint.
- **Slope-aware vertex bake** (`TerrainView`): steep ground is tinted toward weathered rock at bake
  time (also feeds the minimap), with richer per-surface grain.
- **New seeded ground cover** (`BattlefieldSceneryView`): thousands of deterministic grass tufts,
  low bushes and pebbles scattered across grass/forest/dirt — automatically kept off water, sand,
  roads, fords, steep faces, structure footprints and both deployment zones. Baked into the static
  scenery meshes (no new draw calls, no per-frame cost). Lush on grassland/forest, sparse on desert.

### Unit visuals (`Presentation`)
- **Procedural animation** (`SoldierRenderer.AnimatedMatrix`): per-soldier march bob + forward lean
  while moving/routing, attack lunge + swing while fighting, subtle idle breathing. Presentation-only
  (the sim snapshot is untouched); shared with the rendering regression tests so they stay in sync.
- **Richer faction/class textures** (`SoldierVisualStyles`): atlas resolution doubled (64→128 px/cell),
  woven-cloth crosshatch, segmented scale armour, shield bosses, quiver straps and trim hems.
- **Armies always distinct** (`BattleBootstrap.EnsureDistinctTeamColors`): mirror matches or similar
  faction palettes no longer render both sides the same — team 1 is shifted to a complementary hue
  whenever the two team colours are too close.

### Verification
- Licensed Unity Test Runner: **EditMode 181/181, PlayMode 70/70 (251 total, 0 failed)** — fresh XML
  in `Logs/ai-editmode.xml` / `Logs/ai-playmode.xml`.
- Offline: Roslyn compile 7/7 assemblies (0 errors), headless harness 2031/0, ground-cover
  determinism + terrain-relief checks on all nine maps.
- Fresh Windows player built (`Build/AncientWarfare.exe`, ~98 MB, `Logs/ai-build.log` Result:
  Success); boot smoke clean (D3D11, input initialized, no exceptions). Perceived visual quality /
  GPU FPS still need a human play session.

## 2026-11-14 — Version 1.1

Orchestrated worker slices (QwenWork/Qwen-4-Max for maps + mechanics, WorkBuddy/HY4 for
menu/HUD/models), integrated and verified offline (compile 7/7, NUnit 181/0, headless
harness 2031/0) then built as a fresh Windows player. Not committed.

### Battlefields 2× bigger & richer (`Sim.Terrain`, `Data`)
- World span doubled to **[-60,+60]** on X/Z, **121×121** grid (~1 m cells); `BattleTerrain`,
  `TerrainEffects`, `SpatialHashGrid` (extent 120), `RtsCamera` (zoom 140) and deployment
  zones (±36) all follow. Continuous sampling and public API unchanged.
- All **nine maps** re-authored at 2× with a seeded build-time heightfield detail pass
  (river channel + ford flattening, coast seabed, valley rims, mountain pass, desert dunes +
  oasis, level crossroads/outpost). River reworked: passable ford + bridge lanes across the
  wider 16 m channel. ~200 deterministic trees/rocks/ruins scattered with rejection rules.
- New `BattlefieldScaleTests` (15 tests): grid/extent, per-map bounds/zones/richness, river
  lanes, determinism, soldiers in-bounds + grounded on all nine maps.

### Rome-themed menu + click sound (`UI`)
- `MainMenuView` / `CustomBattleSetupView`: warm candlelight marble/bronze/oxblood/parchment
  redesign — SPQR wax seals, laurel, pilaster framing, beveled bronze buttons. No blue/neon.
- New `UiClickSound`: lazily synthesized ~45 ms warm PCM tick, cached clip + pooled 2D
  sources, follows persisted SFX/master volume, no extra AudioListener, no per-frame alloc.

### Battle HUD (`UI`)
- **Begin Battle** moved to top-center; clicking it starts the battle **running, not paused**.
  Simpler layout; top-left info box enlarged/recolored for readability.

### Unit model detail (`Presentation`)
- `SoldierMeshFactory`: added small armor parts and weapons to the procedural meshes; new
  `SoldierMeshDraft`/`BuildDraft`/`BuildShadowDraft` API. Still GPU-instanced (≤3 soldier
  draws); factions differentiated by atlas color (shared silhouette — see docs caveat).

### RTW-inspired mechanics (`Sim.Combat`)
- New `FatigueSystem`: per-soldier fatigue (0–100) drains fighting/moving/routing/charging,
  recovers idle, modified by terrain/weather; **scales melee damage** (`CombatSystem`).
- **Structure cover** now reduces missile damage (`ProjectileSystem` → `StructureStore.CoverFactorAt`).

### Launcher
- New `Play Ancient Warfare.bat` (project root) → launches `Build/AncientWarfare.exe`.

### Verification
- **Licensed Unity Test Runner: EditMode 181/181, PlayMode 70/70 (251 total, 0 failed)** —
  fresh XML in `Logs/u7-editmode.xml` / `Logs/u7-playmode.xml`, both `result="Passed"`.
- Offline cross-check: Roslyn compile 7/7 assemblies (0 errors), headless assertion harness 2031/0.
- Fresh Windows player built (~98 MB); boot smoke clean (D3D11 on RX 580, input initialized,
  no exceptions). Perceived visual/audio quality and GPU FPS still need a human play session.

## 2026-11-12 — Soldier models, music, banners, pause menu, terrain fixes (Slice 3)

Four parallel worker slices (mistral-large-4/NVIDIA, deepseek-v4.1-flash x2, glm-5.3-flash —
harbor had no active plan; APINEX free tier dropped) plus integrator additions. kimi-k3 audit:
18 findings, all blockers/majors fixed. Not committed.

### Soldier models & shadows (`AncientWarfare.Presentation`)
- New `SoldierMeshFactory`: procedural low-poly per-class meshes — infantry (body+shield+spear
  hint, 88 tris), archer (body+bow arc), cavalry (horse+rider) — picked per formation's
  `UnitClass`, still GPU-instanced (max 3 soldier draws) with the faction/class atlas intact.
- Instanced **blob shadows**: one extra transparent instanced draw of soft discs under living
  soldiers; new `SoldierBlobShadow.shader` (always-included, build guard extended). Soldiers
  grounded (meshes pivot at the feet; HeightOffset 0).

### Music (`AncientWarfare.Presentation`)
- `ProceduralMusic`: fully synthesized 16 s loops (calm lyre menu bed / martial drum+horn battle
  bed), full-length drones, relative-time pluck transients, honest tail-to-head seam crossfade.
- `MusicPlayer`: DontDestroyOnLoad, background-thread DSP with **main-thread clip upload**,
  hosts the single AudioListener (menu music audible before any battle camera), ~2 s crossfade
  driven by menu/battle state; Resources/Menu clips can override.
- Settings → Audio: working Music slider + toggle (persisted).

### Terrain & minimap fixes
- Minimap black-terrain root cause fixed (GUI.color reset before blit + robust texture rebuild).
- Terrain coloring made robust for all catalog maps (fallback surface instead of gray/transparent
  reports); `TerrainVertexColor.shader` fallback corrected.

### Banners & feedback
- New `FormationBannerView`: RTW-style floating banners over every living formation (team color,
  class glyph, name, strength bar, red routing pulse, distance fade, draw-only/click-through),
  per-frame sim snapshot cache. `OrderMarkerView` gained direction ticks toward order targets.

### Integrator additions
- **Pause menu** (`PauseMenuView`, Esc in battle): auto-pauses, Resume/Restart/Settings/Main
  Menu/Quit; modal gate (`UiModalOpen`) now covers hotkeys, camera input and minimap panning;
  Esc closes it; previous-frame-idle check kills the Esc race with selection clearing.
- **Camera feel**: frame-rate-independent exponential smoothing on zoom/rotation (RtsCamera).

### Verification
- EditMode **124/124** (`Logs/orch-editmode12.xml`), PlayMode **29/29**
  (`Logs/orch-playmode5.xml`), Windows build OK (`Logs/orch-build5.log`), native launch clean
  (no exceptions; menu/battle reached via live smoke).
- Fixed during integration: illegal double-Shader .shader asset (broke Shader.Find and all
  PlayMode tests), menu pointer-space refactor compile errors, music double→float and
  main-thread upload.
- Pending: GPU FPS / audio audible-check on a real session; music thread model verified by
  design review only.

## 2026-11-12 — Polish pass: visuals, settings, formations, battle UI (Slice 2)

Four parallel worker slices, integrated and audited (glm-5.3 audit; 20 findings triaged, all
blockers/majors fixed in the integration pass). Not committed.

### Visuals (`AncientWarfare.Presentation`)
- Soldiers ~30% smaller (capsule scale 0.32/0.58/0.32), corpses matched; selection/order/hover
  rings thinner, tighter and subtler with a slow breathing pulse.
- **Faction/class cloth atlas**: new `SoldierVisualStyles` builds a procedural 4x3 texture atlas
  (Rome/Carthage/Gaul/Greece x Infantry/Cavalry/Archer); `InstancedSoldier.shader` samples it via
  instanced `_TexST` with per-instance `_TeamTint` strength; team colors stay readable.
- `ProjectileView`/`FormationPreviewView` feed the full-texture window so arrows keep their
  bronze color and ghosts keep valid/invalid green/red.

### Settings & menu (`AncientWarfare.UI` + Presentation)
- New `DisplaySettingsApplier` (RuntimeInitializeOnLoadMethod): fullscreen mode (windowed/
  borderless/exclusive via the FullScreenMode overload), resolution, vsync, quality, FPS cap
  (cap forces vsync off so it actually applies).
- `GameSettings`: display/graphics settings + remappable keybind table (`GameAction`,
  `KeyFor`/`SetKey`/`KeyLabel`, PlayerPrefs-persisted); `SimpleBattleInput` consumes all
  bindings (control-group number keys remain fixed).
- `SettingsView`: six tabs (Gameplay/Camera/Interface/Audio/Graphics/Controls) with
  click-to-rebind capture; draws at GUI.depth -40 so it shows over the menu wallpaper.
- `BattleBootstrap.UiModalOpen` gates battle hotkeys (no more F5 restarts while rebinding) and
  minimap panning while a modal is open.
- Main menu reworked Roman-empire style: new painted background (`Resources/Menu/roman-empire-bg.jpg`),
  carved title, laurel divider, bronze buttons, vignette; falls back to the old camp image.
- `BeginBattle` now applies the configured battle speed and start-paused preference.

### Formations & selection (`AncientWarfare.Sim` + input)
- Planner fix: a blocked anchor cell now rejects the placement (previously only slots were
  validated); regression test added.
- New layouts **Phalanx** (tight, long frontage) and **Testudo** (compact block) wired through
  `FormationLayout`, the command panel cycle and card name table; `EffectiveFiles` now reports
  Wedge's true widest row.
- Deployment plain-click fallback: when the rigid group does not fit the zone, formations place
  individually at the clamped click point instead of silently no-oping.
- Selection: Tab cycle focuses the camera; double-click selects all formations of the same unit
  type; Shift+box is add-only; two-stage Esc (gesture first, selection second); ghost preview
  shows per-formation validity plus a facing arrow.

### Battle UI (`AncientWarfare.UI`)
- Compact RTW-style unit cards (92x64, bottom-left, faction banner + class glyph + ammo pips +
  routing flash), single-selection detail panel with unit stats, procedural **minimap** (cached
  terrain texture, unit dots, camera frustum, click-to-move), cleaner HUD top bar, RTW-style
  result screen with per-side casualty table.

### Verification
- Unity EditMode: **124/124 passed** (`Logs/orch-editmode.xml`, post-integration).
- Unity PlayMode: **29/29 passed** (`Logs/orch-playmode.xml`, post-integration).
- Windows player build succeeded (`Logs/orch-build2.log`); native menu/settings/formation
  gesture checks still pending.
- Known deferred: HUD scale slider still has no consumer (pre-existing); planner drag-preview
  allocations are gesture-scoped (accepted); music/sfx volume sliders are stored, not yet
  routed (no audio sources exist yet).

## 2026-11-12 — Formation/group control, attack feedback, settings (Slice 1)

### Simulation (`AncientWarfare.Sim`)
- **New `ArmyFormationPlanner`** (`Assets/Sim/ArmyFormationPlanner.cs`): pure-geometry planner for
  army-level arrangements of multiple formations — `Line`, `EchelonLeft`, `EchelonRight`, `Column`,
  `Wedge`, `DoubleLine` — plus `RotateGroup` (rigid orbit of anchors around the group centre with a
  uniform yaw delta). Filters enemy/dead/duplicate/invalid ids; never mutates authoritative state.
- 6 new EditMode tests in `FormationOrderPlannerTests` covering line/column/wedge/double-line
  invariants, id filtering, and rigid-rotation shape preservation.

### Presentation / bootstrap (`AncientWarfare.Presentation`)
- `BattleBootstrap`: added `AddToControlGroup`, `RemoveFromControlGroup`, `FocusControlGroup`,
  `ControlGroup`, `ControlGroupCount`, `ApplyArmyFormation`, `RotateSelection(delta, rigid)`,
  `EnemyAtWorld` (forgiving hover/right-click pick). Existing `AssignControlGroup`/`RecallControlGroup`
  kept compatible; single-formation callers unchanged.
- **New `GameSettings`** (`Assets/Presentation/GameSettings.cs`): PlayerPrefs-backed settings
  (game speed, start-paused, volume, camera pan/zoom/edge-scroll, attack cursor, FPS, controls
  hint, HUD scale, group rotate step, preserve-shape) with load/save/reset and `Apply(bootstrap)`.
- **New `EnemyHoverView`** (`Assets/Presentation/EnemyHoverView.cs`): code-drawn billboarded sword over
  the hovered enemy group, pulsing red ground ring, unit name + alive/total label, and a sword mouse
  cursor while a valid attack target is hovered.
- `OrderMarkerView`: now pooled — one ring per selected formation's order target (green move / red
  attack) **plus a large red ring on each attack target** so group attack orders are readable.
- `SimpleBattleInput`: new hotkeys — `R`/`Shift+R` turn in place, `Ctrl+R`/`Ctrl+Shift+R` rigid group
  rotate, `Alt+1..6` army formations, `Ctrl+Shift+1..9` add to group, `Ctrl+Alt+1..9` remove,
  double-tap `1..9` focuses camera, `Ctrl+A` select all friendly, `F5` restart (R no longer restarts).
  Updated on-screen controls hint.
- `BattleBootstrap.BuildBattle` applies `GameSettings` (camera/volume/pause) and ensures the
  `EnemyHoverView` exists.

### UI (`AncientWarfare.UI`)
- **New `SettingsView`** (`Assets/UI/SettingsView.cs`): tabbed settings panel (Gameplay / Camera /
  Interface / Audio) with sliders, toggles and cycle buttons; reachable from the main menu
  (SETTINGS entry) and from the in-battle HUD. Blocks world input while open; persisted via
  `GameSettings`.
- `MainMenuView`: added SETTINGS menu entry + keyboard nav, refreshed Field Manual text.
- `BattleHudView`: added Settings button, FPS counter gated by `GameSettings.ShowFps`, and
  settings-panel pointer blocking.
- `FormationCommandView`: second row with TURN L/R (in place), GRP ROT L/R (rigid), and six ARMY
  formation buttons (LINE, ECH L/R, COL, WEDGE, 2 LINE).
- `UnitCardsView`: morale bar per card (green/amber/red) and control-group chips showing which
  saved groups contain the formation.

### Verification
- Offline tactical checks (`offline_tactical_checks.csproj`): 16/16 PASS (incl. 6 new army tests).
- Unity EditMode: **117/117 passed, 0 failed**.
- Unity PlayMode: see run log; fixed an Awake-time `GUI.skin` access in `EnemyHoverView` that broke
  PlayMode scene boot.

## 2026-11-12 — Rendering bug fixes: map vanish/gray, invisible units

### Root causes
- **Instanced-draw frustum culling.** `Graphics.DrawMeshInstanced(mesh, …, matrices, count, …)`
  culls each batch against the *mesh's own bounds*. Soldier/corpse/projectile/preview meshes are
  ~2-unit primitives at the origin, so whenever the RTS camera looked away from the origin the
  whole batch was culled — the army (and corpses/projectiles/ghost preview) vanished.
- **No shader fallback.** If `Shader.Find("AncientWarfare/…")` ever returned null (stripped/renamed
  shader, compile error), `TerrainView.Build` early-returned leaving the MeshRenderer with **no
  material** (invisible/gray map) and the instanced views built null-shader (magenta/invisible)
  materials.

### Fixes
- `SoldierRenderer`, `CorpseView`, `ProjectileView`, `FormationPreviewView`: overwrite each instanced
  mesh's `bounds` with a battlefield-sized box (`600×80×600` at origin) so instanced draws are never
  frustum-culled.
- `TerrainView.Build`: material fallback chain `AncientWarfare/TerrainVertexColor → Legacy
  Shaders/VertexLit (honours COLOR) → Diffuse → Standard`, so the ground always gets a vertex-colour
  material and can never render as untextured gray.
- Instanced views: fall back to `Legacy Shaders/Diffuse` if the custom soldier shader is missing.
- The three custom shaders are already listed in `m_AlwaysIncludedShaders`, so they are kept in
  player builds; the code fallbacks are a second line of defence.

### Verification
- Unity EditMode: **124/124 passed, 0 failed**. Unity PlayMode: **29/29 passed, 0 failed**.
