# Scoped AI worker starter

Use one assignment per worker. Replace each bracketed field before sending; these are intentional template fields, not implemented features. Give file-aware agents relative paths under this Unity root. Give chat-only models the referenced text/code as attachments or pasted sections; a local path by itself is not file access.

## Copy and fill

```text
You are helping with AncientWarfareUnity, the active Unity battle RTS.
The sibling Godot project is reference-only. Do not modify it.

Task: [one specific behavior to implement/fix/review]
Reason: [what is currently wrong or why the behavior is needed]
Mode: [code implementation OR read-only review; select one]

Read in order:
1. AGENTS.md
2. docs/AI_ONBOARDING.md: [relevant ownership/flow/status sections]
3. docs/INTERFACE_CONTRACT.md: [relevant API sections]
4. docs/CONVENTIONS.md
5. [exact source paths, including caller and callee]
6. [exact nearest test paths]

Allowed edits: [exhaustive source/test/document paths]
Do not edit anything else. If another file is necessary, explain why and stop.
Preserve unrelated work. No installs, permission/configuration changes
or generated-file edits unless this assignment explicitly authorizes them.
Do not commit or push unless explicitly requested by the user.

Current observed behavior: [reproduction and evidence, not a guessed diagnosis]
Required behavior: [observable result]
Acceptance checks:
- [specific normal case]
- [specific edge case]
- [regression that must remain unchanged]

Keep the existing layering, 20 Hz tick, SoA/stable indices, radians,
seeded-stream ordering, instancing and phase/player-permission gates.
Inspect real declarations before calling methods; do not invent APIs.
Avoid unrelated cleanup, new abstractions and balance changes.

Test execution: [authorized or not authorized]
Exact verification commands: [paste complete applicable commands from the onboarding guide]
Live verification required: [specific player actions, or not applicable]
Do not claim tests/build/gameplay passed without actual evidence.
If unable to run a check, name the missing prerequisite and leave it unverified.

Return a short report:
- Files changed (or suggested changes if read-only).
- Root cause/design and any deliberate behavior/API deviation.
- Commands actually run, exit codes and fresh XML results.
- Live checks actually observed.
- Remaining risks/blockers and checks not run.
```

## Choose the smallest context packet

- Commander AI: `Assets/Sim/AI/CommanderAI.cs`, simulation enqueue declarations, flow gating in bootstrap, `Assets/Tests/EditMode/CommanderAITests.cs`.
- Main menu: `Assets/UI/MainMenuView.cs`, `Assets/UI/BattleHudView.cs`, bootstrap session APIs, `Assets/Tests/PlayMode/MainMenuTests.cs` and relevant smoke tests.
- Combat changes: actual combat/damage code, soldier storage, steering charge-effect consumption, relevant `Assets/Tests/EditMode/CombatTests.cs` assertions. Require review of formulas and ordering, not just a compile check.

For Qwen desktop or another chat-only model, paste the task and relevant kit sections, then attach the scoped source/tests. Ask for code or a patch, not claims that the model edited local files. The integrator checks the real diff, tests it and applies only approved scoped changes. Do not send provider credentials, personal chats, `Library`, build binaries or the entire project history.
