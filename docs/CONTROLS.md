# Battle controls — quick reference

These are the default keyboard and mouse controls. The in-game **Controls**
manual shows your current bindings for remappable actions.

## Camera

| Action | Input |
|---|---|
| Pan | `W A S D` or arrow keys; hold `Shift` for faster movement |
| Orbit / pan with mouse | Middle-mouse drag / `Shift` + middle-mouse drag |
| Zoom | Mouse wheel |
| Rotate left / right | `Q` / `E` |
| Raise / lower; tilt | `X` / `Z`; `V` / `C` (tilt is locked in tactical view) |
| Focus general / selection / latest battle event | `Home` / `End` / `N` |
| Toggle free camera / cinematic unit camera / telescopic zoom | `F` / `Insert` / `B` |
| Save / recall a camera bookmark | `Ctrl+F1`–`Ctrl+F4` / `F1`–`F4` |
| Toggle tactical map | Unbound by default; assign a key in Settings |

## Selection and groups

| Action | Input |
|---|---|
| Select formation / box-select | Left click / left drag |
| Toggle one formation / add a box to the selection | `Shift` + left click / left drag |
| Select all friendlies | `Ctrl+A` |
| Cycle / select next / select previous friendly formation | `Tab` / `.` / `,` |
| Save selection to group | `Ctrl+1`–`Ctrl+9` |
| Recall group (double-tap to recall and focus camera) | `1`–`9` |
| Recall group into current selection | `Shift+1`–`Shift+9` |
| Add selection to saved group / remove it | `Ctrl+Shift+1`–`Ctrl+Shift+9` / `Ctrl+Alt+1`–`Ctrl+Alt+9` |

## Orders and army layouts

| Action | Input |
|---|---|
| Move to ground, attack an enemy, or rally routing formations to a point | Right click |
| Preview destination / set formation width and facing | Hold right mouse / right drag |
| Rotate selected formations right / left | `R` / `Shift+R` |
| Rotate the selected group right / left | `Ctrl+R` / `Ctrl+Shift+R` |
| Turn selected formations 180° | `J` |
| Halt selected formations / cancel orders | `H` / `Backspace` |
| Change an individual formation's layout or number of files | Formation panel |
| Apply army layout (select at least two formations): line, left echelon, right echelon, column, wedge, two lines | `Alt+1`, `Alt+2`, `Alt+3`, `Alt+4`, `Alt+5`, `Alt+6` respectively |

## Battle and interface

| Action | Input |
|---|---|
| Begin battle during deployment, pause/resume in battle | `Space` |
| Increase / decrease battle speed | `]` / `[` |
| Restart battle | `F5` |
| Cancel active order gesture or open pause menu | `Esc` |
| Toggle battle HUD | `K` |

Pause/resume and battle-speed changes are disabled in LAN multiplayer.

## Rebind a key

Open **Settings → Controls** (or select **Rebind keys** from the Controls
manual). Click the binding beside an action. When **Press a key…** appears,
press the new key with any desired `Ctrl`, `Shift` or `Alt` modifiers. Press
`Esc` to cancel capture. Successful changes are saved; **Reset this tab**
restores default control bindings. Fixed mouse gestures, camera movement and
control-group number shortcuts are not entries in the remappable action list.

For the current control definitions, see the in-game
[manual entries](../Assets/UI/MainMenuView.cs),
[default bindings](../Assets/Presentation/GameSettings.cs),
[camera input](../Assets/Presentation/RtsCamera.cs) and
[battle input](../Assets/Presentation/SimpleBattleInput.cs).
