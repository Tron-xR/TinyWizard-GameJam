# Tiny Wizard — Development Roadmap

## Current State

Version: **v0.5.0** (tag `0118573`); `master` is ahead of it with the v0.6.0 push.

The project already contains substantial gameplay architecture:
- player movement
- input
- health
- animation
- camera
- spells
- enemy state-machine code
- interaction
- UI
- collectibles
- level goal
- save manager
- editor setup tools

The main gap is that several systems exist in code but are not yet fully converted into playable, configured content.

Status legend: `[x]` done in code · `[~]` implemented but **not verified in Unity** · `[ ]` not started

---

# Phase 1 — v0.6.0: Make the Existing Systems Actually Playable

## P0 — Must Do

### Scene Cleanup
- [x] Remove duplicate ManaUI objects.
- [x] Enable `SpellManager.useMana`.
- [x] Assign `PlayerHealth.playerRenderer`.
- [~] Assign ManaUI spell icon/text references (blank `Image` + label; no sprite data yet).
- [x] Verify pause canvas.
- [x] Verify all player references (`animator`, `cameraTransform`).

### Enemy Prefabs
- [~] Build Cockroach prefab.
- [~] Build Spider prefab.
- [~] Build Fly prefab.
- [x] Configure colliders.
- [x] Configure health.
- [ ] Configure animator (no `AnimatorController` exists for enemies yet).
- [x] Configure movement (`TinyAgent` radius/height to match the baked NavMesh).
- [x] Configure attack (script-driven timing, since no animation events exist).
- [x] Configure detection.
- [~] Configure audio/VFX references (sources exist; clips/VFX are pending — see `RESOURCES.md`).
- [ ] Test each prefab independently.

### Enemy Spawner
- [~] Create spawn points (5, on the open floor).
- [~] Assign enemy prefabs (3).
- [~] Configure first wave (3 enemies, 2 waves).
- [ ] Verify `aliveCount`.
- [ ] Verify wave progression.
- [ ] Test difficulty scaling.

## P1 — Core Gameplay

- [~] Create one playable kitchen section (open floor `z 5..24`).
- [~] Add one combat encounter.
- [~] Add one traversal challenge (`BreadSlice_Step`).
- [~] Add collectibles (health + mana).
- [~] Add a level goal (`LevelGoal` + `WinCanvas`).
- [ ] Verify respawn.
- [ ] Verify win state.

## P2 — Feedback

- [ ] Assign spell materials.
- [ ] Add spell VFX.
- [ ] Add spell SFX.
- [ ] Add enemy hit/death feedback.
- [ ] Add player footsteps.
- [ ] Add animation footstep events.
- [ ] Add pickup feedback.

## P3 — Menus

- [~] Create MainMenu scene.
- [~] Add it to Build Settings (index 0).
- [ ] Test Play.
- [ ] Test Continue.
- [ ] Test Restart.
- [ ] Test Quit.
- [ ] Test Save/Load.

## P4 — Tooling

- [x] Make `SystemSetupWindow` idempotent (commit `5dc09a9`).
- [x] Add duplicate guards.
- [x] Add validation warnings.
- [x] Add a project setup validation command/window (`Tiny Wizard/Validate Project Setup`).
- [x] Add a one-command vertical slice builder (`Tiny Wizard/Build Vertical Slice`).

**Remaining for v0.6.0:** everything above marked `[~]` still needs a Unity compile,
a validator run, and a Play test. See `TESTING.md`.

---

# Phase 2 — v0.7.0: Vertical Slice

- [ ] One complete kitchen level.
- [ ] Three enemy types.
- [ ] Three spells.
- [ ] Clear objective.
- [ ] Resource loop.
- [ ] Death/respawn.
- [ ] Win screen.
- [ ] Main menu.
- [ ] Save/load.
- [ ] Basic audio pass.
- [ ] Basic VFX pass.

## Vertical Slice Definition of Done

A new player can:
1. Start from Main Menu.
2. Understand movement.
3. Move around the kitchen.
4. Encounter an enemy.
5. Fight using spells.
6. Take damage.
7. Collect health/mana.
8. Use traversal mechanics.
9. Reach the objective.
10. Complete the level.
11. Restart or continue.

---

# Phase 3 — v0.8.0: Content

- [ ] Additional kitchen areas.
- [ ] More enemy configurations.
- [ ] Additional encounters.
- [ ] More environmental puzzles.
- [ ] Better level progression.
- [ ] More collectibles.

---

# Phase 4 — Polish

- [ ] Lighting pass.
- [ ] Camera polish.
- [ ] Animation polish.
- [ ] Audio mix.
- [ ] VFX polish.
- [ ] Performance profiling.
- [ ] Build testing.
- [ ] Bug fixing.

---

# Rule

Do not start Phase 3 until the Phase 2 vertical slice is playable from start to finish.
