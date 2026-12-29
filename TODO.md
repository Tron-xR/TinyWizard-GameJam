# Tiny Wizard — Active Task Board

Status legend: `[x]` done in code · `[~]` implemented but **not yet verified in Unity** · `[ ]` not started

## Fixed: zero-mana cast

`SpellBase.TryCast` (`Assets/Scripts/Spells/SpellBase.cs`) guarded the mana cost
with:

```csharp
if (spellManager != null && spellManager.HasMana && spellManager.CurrentMana < manaCost)
    return false;
```

`SpellManager.HasMana` is `currentMana > 0f`. At exactly zero mana the first term
was false, so the condition short-circuited and the cast was allowed through for
free — the player could cast with an empty mana bar.

Fixed by comparing the mana value directly:

```csharp
if (spellManager != null && spellManager.CurrentMana < manaCost)
    return false;
```

`HasMana` was left as-is; it had no other consumer, so its semantics are unchanged.
Regression coverage lives in the `SpellManager/mana` group of the runtime harness,
which asserts zero mana, insufficient mana, sufficient mana, cooldown blocking, and
the exact mana deduction.

## Fixed: core loop blockers

Covered by the harness groups `Level/standOnStep`, `PlayerHealth/controlsAndRespawnPoint`,
`SaveManager/restoresHealth` and `Enemy/spellReactions`.

- [x] Player stands on every solid collider, not only the `Ground` layer; vertical movement is swept.
- [x] Enemies can be stunned and launched by spells.
- [x] `HealthUI` with a death overlay, and Resume / Restart / Main Menu on `PauseCanvas`.
- [x] `AttackSpell` ignores its caster; enemies do not damage each other; any hit draws aggro.
- [x] Jump buffer expires after 0.15 s.
- [x] Death disables input and respawns at the level start.
- [x] Pause -> Main Menu saves, finishing the level deletes the save, Continue restores health.
- [x] Player shows the wizard model with generated idle, walk, run, jump, fall and cast clips.
      `PlayerAnimation.fbx` still has no takes; clips of the same names added there take over
      after `7 - Build Player Visual`.
- [x] Mouse look no longer depends on frame rate (`mouseSensitivity`, degrees per pixel).
- [x] Gamepad can cast (right trigger), pick spells (d-pad left/up/right) and pause (Start).
- [x] `PlayerInput` uses C# events; Send Messages threw an exception on every key press.

## Fixed: falling through the floor

Covered by `Interaction/heldBlock`. A carried block stayed solid, and `SlideMove` slid along its
underside, down through the floor.

- [x] A held block is a trigger; overhangs act as walls; the slide step is swept.
- [x] A block dropped at a wall stays on the player's side.

## Fixed: aiming, flies, and two spells replaced

Covered by `Spells/aim`, `Spells/lightningAndShockwave` and `Enemy/flyDives`.

- [x] Shots go from the hand to the point under a new crosshair, and the projectile is swept.
- [x] The fly's collider sat 0.9 m below its visible body; it now matches.
- [x] Flies dive at the player and climb away. They used to circle outside their dive range.
- [x] Enemies reach their patrol points, which used to move along with them.
- [x] Freeze and Bounce replaced by Lightning and Shockwave.

## P0 — Do First

### Scene
- [x] Remove duplicate `ManaUI`.
- [x] Enable `SpellManager.useMana`.
- [x] Fix `PlayerHealth.playerRenderer`.
- [~] Assign `ManaUI.spellIcon` (placeholder `Image`, no sprite yet — see `RESOURCES.md`).
- [~] Assign `ManaUI.spellNameText` (plain label, no per-spell data yet).

### Tooling
- [x] Make `SystemSetupWindow` idempotent (commit `5dc09a9`).
- [x] Add duplicate checks before creating ManaUI/Pause objects.
- [x] Add setup validation — `Tiny Wizard/Validate Project Setup`.
- [x] Add `Tiny Wizard/Build Vertical Slice` builder (prefabs + encounter + menu + NavMesh).

### Enemies
- [~] Build Cockroach prefab (`VerticalSliceBuilder` generates it; unverified).
- [~] Build Spider prefab (same).
- [~] Build Fly prefab (same).
- [~] Create spawn points (5, generated under `Encounter/SpawnPoints`).
- [~] Configure EnemySpawner (3 prefabs, 5 points, 2 waves).
- [x] Test wave completion (`EnemySpawner/waves`).
- [x] Fix attacks that can never end without animation events (`EnemyAttack` fallback).
- [x] Fix Spider never entering `Attack` (and therefore never dealing damage).
- [x] Fix Fly dive never ending its attack.
- [x] Fix `EnemySpawner` deadlock when the last enemy dies mid-spawn.
- [x] Guard `UnityEditor.Handles` for player builds.
- [x] Initialize `EnemyVFXHandler` from `EnemyBase`.

## P1 — Playable Loop
- [~] Create first kitchen combat area (`Encounter` root on the open floor, `z 5..24`).
- [~] Place enemy encounter.
- [~] Place health/mana collectibles.
- [~] Add traversal challenge (`BreadSlice_Step`, 0.6 m step onto the goal).
- [~] Add objective trigger (`LevelGoal` + `WinCanvas`).
- [x] Test death → respawn (`PlayerHealth/death`).
- [x] Test objective → win (`LevelGoal/winState`).

## P1.5 — Input Migration (landed)
All input now flows `InputSystem_Actions.inputactions` → `PlayerInputRouter` → consumers.
`PlayerInputHandler` is deleted, scroll-wheel spell switching is gone (`<Mouse>/scroll/y`
belongs to `Zoom` alone), and cursor state is owned solely by `CursorController`.

- [x] Add `PlayerInputRouter` as the single `Player` action-map consumer.
- [x] Add `CursorController` for lock/unlock.
- [x] Re-point player, camera, shake, interaction, pushable, spell, tutorial, pause, and menu consumers.
- [x] Move the `Dpad` composite + WASD/arrow bindings into `InputSystem_Actions.inputactions`.
- [x] Delete `PlayerInputHandler` and its `.meta`.
- [x] Rewire the scene so every consumer has its references assigned.
- [x] Drop the `InteractionController` `Camera.main` fallback in favour of a reported error.
- [x] Add internal `Inject*` verification seams on the router (verifier only, not gameplay).
- [x] Update `CONTRIBUTING.md`, `ARCHITECTURE.md`, `README.md`, `PROJECT_CONTEXT.md`, `TESTING.md`.
- [ ] Play-test the real bindings by hand (see P4).

## P2 — Feedback
Generated placeholders from `8 - Build Sounds + Effects`. Replace a file under the same name and
rebuilds keep it.

- [x] Spell materials.
- [x] Spell VFX.
- [x] Spell SFX.
- [x] Enemy hit VFX.
- [x] Enemy death VFX.
- [x] Footstep clips.
- [x] Footstep animation events.
- [x] Pickup feedback (collectible SFX/VFX references).
- [ ] UI click sound.
- [ ] Spell icons.

Enemy visuals are intentionally primitive placeholders. See `RESOURCES.md`.

## P3 — Menu
- [~] Create MainMenu scene (`VerticalSliceBuilder` generates it; unverified).
- [~] Add MainMenu to Build Settings (index 0).
- [x] Test Play.
- [x] Test Continue.
- [x] Test Restart.
- [ ] Test Quit.

## P4 — Verification
### Automated, currently green
- [x] Compile with zero errors.
- [x] `VerticalSliceInspector.RunAll` — 221 pass / 0 fail. Confirms no legacy `Input` API in
      runtime source, `CursorController` is the only writer of `Cursor.lockState`/`visible`,
      `PlayerInputHandler.cs` is gone, and both scenes are enabled in build settings.
- [x] `PlayModeVerifier.Run` — 254 pass / 0 fail across 35 groups, including
      `PlayerController/movement`, `PlayerController/jump`, `InputStack/bindingContract`,
      `PlayerInputRouter/readiness`, `ThirdPersonCamera/look+pitch`,
      `ThirdPersonCamera/follow+zoom`, `CameraShake/additive`, `PauseManager/pauseResume`,
      `PauseManager/pauseAtZeroTimeScale`, `SaveManager/roundTrip`, `SpellManager/mana`,
      `SpellManager/switching`, `PlayerHealth/damage`, `PlayerHealth/death`,
      `LevelGoal/winState`, `EnemyAttack` for all three types, and `EnemySpawner/invalidConfig`.

Most groups drive input through `PlayerInputRouter`'s internal `Inject*` seams.
`FullLoop/realDevices` instead adds a virtual keyboard, mouse and gamepad, so it covers
the path from binding to action. It sets the Input System to ignore focus while it runs,
because a batch session never has focus and would otherwise drop the events.

### Still needs the Unity Editor
- [ ] Run `Tiny Wizard/Build Vertical Slice/Build Everything` in the GUI.
- [ ] Run `Tiny Wizard/Validate Project Setup` with zero ERR in the GUI.
- [x] Keyboard, mouse and gamepad bindings end to end, through virtual devices (`FullLoop/realDevices`).
- [ ] Feel check on physical devices: mouse sensitivity, stick speed, jump timing.
- [ ] Play-test cursor lock, pause, and scene transitions with a real cursor.
- [ ] Test death → respawn.
- [ ] Test objective → win → MainMenu.
- [ ] Test Play / Continue / Restart / Quit in `MainMenu`.

## v0.6.0 Release Checklist
- [ ] No duplicate scene objects.
- [ ] No missing prefab references.
- [ ] No missing serialized references.
- [ ] No Console errors.
- [ ] Core loop playable end to end.
- [ ] Git diff reviewed.
- [ ] Focused commits created.
- [ ] Tag `v0.6.0` (only after the whole loop passes).
