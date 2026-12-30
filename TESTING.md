# Tiny Wizard — Testing Strategy

Nothing in this file has been executed yet. Every box below is a manual Unity
Editor step. The v0.6.0 vertical-slice push has **not** been compiled or play-tested.

## 0. One-Time Setup Run

Do this first, once, after opening the project:

- [ ] Unity 6000.3.11f1 opens `Assets/Scenes/TinyWizard.unity` and finishes importing.
- [ ] Console shows zero compile errors.
- [ ] Run `Tiny Wizard/Build Vertical Slice/Build Everything`.
- [ ] Run `Tiny Wizard/Validate Project Setup` and get zero `[ERR]` entries.
- [ ] Save the scene (Ctrl+S) so the NavMesh bake persists.

## 1. Compilation

Every development cycle begins with:
- Unity compilation.
- No C# compiler errors.
- No missing script errors.
- No serialization errors.
- Player build compiles (editor-only APIs such as `UnityEditor.Handles` are `#if UNITY_EDITOR` guarded).

## 2. Player Tests

### Movement
- [ ] WASD/gamepad movement works.
- [ ] Sprint works.
- [ ] Jump works.
- [ ] Gravity works.
- [ ] Ground detection is stable.
- [ ] Player does not fall through valid geometry.
- [ ] Camera follows correctly.

### Health
- [ ] Damage reduces HP.
- [ ] I-frames prevent immediate repeated damage.
- [ ] Hit flash works.
- [ ] Death triggers.
- [ ] Respawn works.
- [ ] UI updates.

## 3. Spell Tests

### Attack
- [ ] Cast input works.
- [ ] Projectile/spell effect appears.
- [ ] Target receives expected effect.
- [ ] Cooldown works.
- [ ] Mana is consumed when enabled.

### Lightning
- [ ] The bolt strikes the enemy under the crosshair.
- [ ] It chains to nearby enemies and stuns them.
- [ ] A wall between two enemies stops the chain.

### Shockwave
- [ ] Nearby enemies are damaged and thrown back.
- [ ] The caster rises higher than a normal jump.

## 4. Enemy Tests

For each enemy (`Cockroach`, `Spider`, `Fly`) in `Assets/Prefabs/Enemies/`:
- [ ] Spawn works.
- [ ] Idle works.
- [ ] Patrol works (4 local waypoints per prefab).
- [ ] Detection works.
- [ ] Chase works.
- [ ] Attack works and **ends** — no enemy may sit in `Attack` forever.
- [ ] Attack deals damage. The prefabs ship with no `Animator`, so this proves the
      `EnemyAttack` timing fallback / `OnAttackHit` path works without animation events.
- [ ] Spider lunge starts from outside `attackRange` and still connects.
- [ ] Fly dive starts from outside `attackRange` and still connects.
- [ ] Lose-player behavior works.
- [ ] Return-to-patrol works.
- [ ] Damage works (`EnemyHealth` hit flash).
- [ ] Death works.
- [ ] Spawner receives death event.

Enemy `NavMeshAgent` radius/height must stay at the baked `TinyAgent` values
(0.15 / 0.3) or the agent will not be on the NavMesh.

## 5. Spawner Tests

- [ ] Wave starts.
- [ ] Correct enemy count spawns (3 in wave 1, 4 in wave 2).
- [ ] `aliveCount` is correct.
- [ ] Last enemy death advances the wave.
- [ ] Killing the last enemy **while a wave is still spawning** does not stall the
      spawner (this was a deadlock).
- [ ] `maxWaves = 2` ends the waves and fires `OnAllWavesComplete`.
- [ ] Difficulty scaling changes expected parameters.
- [ ] Empty spawn configuration produces a useful error instead of a silent failure.

## 6. Encounter Tests

Encounter geometry lives on the open kitchen floor behind the counters
(`z 5..24`); the counters occupy `z -1..5`.

- [ ] Player starts at the `Encounter` start position and does not fall through the floor.
- [ ] `BreadSlice_Step` is solid and its 0.6 m top is reachable with jump height
      (`jumpForce 5`, gravity `-9.81` gives roughly 1.27 m of apex).
- [ ] `Collectible_Mana` is a trigger, not a solid object, and grants mana.
- [ ] `Collectible_Health` on the step heals and is only reachable from the step.
- [ ] `LevelGoal` fires once the player reaches the step.
- [ ] `WinCanvas` becomes visible and then the scene loads `MainMenu`.
- [ ] Enemies path on the NavMesh and do not walk off the counter or through the step.

## 7. UI Tests

- [ ] Health bar updates.
- [ ] Mana bar updates (mana is enabled, so casting drains it).
- [ ] Mana text updates.
- [ ] Spell name updates.
- [ ] Interaction prompt appears/disappears.
- [ ] Pause canvas opens.
- [ ] Pause canvas closes.
- [ ] Time scale returns to 1.
- [ ] `ManaUI.spellIcon` renders (currently a placeholder with no sprite).

## 8. Main Menu Tests

- [ ] `MainMenu.unity` is build index 0 and loads on a fresh build.
- [ ] Play loads `TinyWizard`.
- [ ] Continue is hidden with no save and appears once a save exists.
- [ ] Continue restores position, health, and spell index.
- [ ] Settings opens and Back returns.
- [ ] Pause → Main Menu returns here.
- [ ] Quit exits a build.

## 9. Save Tests

- [ ] Save file is created.
- [ ] Position persists.
- [ ] Health persists.
- [ ] Spell index persists.
- [ ] Load works.
- [ ] Delete works.
- [ ] Missing save is handled.

## 10. Build Test

A final build must be tested outside the Unity Editor.

Check:
- scene loading (MainMenu first, then TinyWizard)
- input
- materials
- animation
- audio
- save/load
- pause
- quit
- missing references
- performance

## 10a. Automated Play Mode Verification

Runs the real enemy prefabs, the real player, and the real gameplay scene in Play
Mode and reports PASS/FAIL per check, then exits non-zero on any failure.

```
Unity -batchmode -nographics -projectPath . \
      -executeMethod PlayModeVerifier.Run -logFile verify.log
```

Do **not** pass `-quit`. The driver has to stay alive to enter Play Mode, read the
results file, and choose the exit code itself; `-quit` kills the editor first and
the run is reported as a harness error.

Exit codes: `0` all passed, `1` at least one failure, `2` harness error.

How it works:
- Set the environment variable `RTVERIFY_ONLY` to part of a group name (for example `FullLoop`)
  to run only the matching groups while debugging.
- `PlayModeVerifier` copies the gameplay scene to `Assets/Scenes/__RuntimeVerification.unity`,
  adds the harness, and enters Play Mode. The copy is deleted afterwards, so
  `TinyWizard.unity` is never modified by verification.
- `RuntimeVerificationHarness` runs the checks and writes
  `RuntimeVerificationResults.txt` in the project root. Run state lives in
  `SessionState` because entering Play Mode reloads the domain.

Current coverage (254 checks in 35 groups), including:
- `Spells/aim`, `Spells/lightningAndShockwave`, `Enemy/flyDives`
- `FullLoop/realDevices`: menu, play, pause, save, Continue, win, menu, on virtual devices.
- `EnemyAttack` termination for Cockroach, Spider, and Fly.
- `EnemyAttack` damage, hit event, and HP change on the Cockroach.
- Repeated attacks and cooldown recovery on the Cockroach.
- `EnemySpawner` reporting on an invalid configuration.
- `PlayerHealth` damage, clamping, events, invulnerability, death, and respawn.
- `SpellManager` spell switching, mana spend, cooldown, and insufficient mana.
- `LevelGoal` non-player rejection, win canvas, and time-scale change.
- `SaveManager` save, load, delete, has-save, and missing-save handling.
- `PauseManager` pause, resume, canvas, events, and time scale.

Notes learned while building this (keep these if you extend the harness):
- The scene pauses via `Time.timeScale` (`PauseManager`) and the level goal slows
  time to `0.5` (`LevelGoal`). The harness holds the scale at `1` every frame;
  without this, attacks never time out and the run hangs.
- Disabling the scene's `EnemySpawner` is **not** enough on its own: `enabled =
  false` does not stop coroutines that are already running, so the wave queued by
  `Start` keeps spawning. The harness waits for that wave, despawns, waits again,
  and despawns a second time to catch late arrivals.
- Order matters. The player/spell/save groups run first, while the scene is still
  cheap to simulate. Creating and destroying several `NavMeshAgent`s in one run
  makes frames expensive enough that later groups crawl, which reads as a hang.
  The enemy groups run last, and the player is restored to full health and its
  spawn transform before they start.
- Assert on values read either side of the call under test, not on a value written
  earlier. `SpellManager` regenerates mana every frame, so comparing against a
  figure written a frame ago fails on regen drift alone.
- Results are flushed after every group. A per-group stall budget and a whole-run
  watchdog both write a failure naming the offending group, so a hung run is
  reported rather than silently timing out.
- `SpellBase.TryCast` compares `CurrentMana` directly against `manaCost`, so a
  spell with a cost is refused at exactly zero mana. The earlier guard also
  required `HasMana` (`CurrentMana > 0f`), which short-circuited at zero and
  allowed a free cast. The `SpellManager/mana` group covers this.

## 10b. Manual Play Mode Walkthrough

Automated checks do not replace playing the game. Work through this in order in the
Editor and record a result for every step.

| # | Step | Expected | PASS | FAIL | NOTES |
|---|------|----------|:----:|:----:|-------|
| 1 | Open `MainMenu.unity` and press Play | Menu renders, no Console errors | | | |
| 2 | Press Play | `TinyWizard` loads, player spawns on the floor | | | |
| 3 | Move (WASD / left stick) | Player moves, camera follows | | | |
| 4 | Jump | Player jumps and lands, no fall through floor | | | |
| 5 | Sprint | Movement is faster while held | | | |
| 6 | Look around | Camera orbits and clamps correctly | | | |
| 7 | Traverse `BreadSlice_Step` | Step is solid and reachable by jump | | | |
| 8 | Cockroach encounter | Enemy spawns, patrols, detects, chases | | | |
| 9 | Attack spell | Projectile spawns, Cockroach takes damage, mana drains | | | |
| 10 | Spider encounter | Spider spawns and attacks | | | |
| 11 | Spider lunge | Lunge starts from outside `attackRange` and connects | | | |
| 12 | Fly encounter | Fly spawns and attacks | | | |
| 13 | Lightning | The targeted enemy is hit and stunned, the bolt chains | | | |
| 14 | Shockwave | Nearby enemies are thrown back, the player is lifted | | | |
| 15 | Pickups | `Collectible_Health` heals, `Collectible_Mana` restores mana | | | |
| 16 | `LevelGoal` | Win canvas appears, then `MainMenu` loads | | | |
| 17 | Pause | Pause canvas opens, time scale is 0 | | | |
| 18 | Resume | Canvas closes, time scale returns to 1 | | | |
| 19 | Restart | Restart reloads the current scene cleanly | | | |
| 20 | Return to Main Menu | Menu is shown again | | | |

Record any failure as a bug before starting a standalone build. Steps 16 and 19
both change scenes, so run them in order rather than jumping around.

## 11. Regression Rule

A bug fix must include either:
- an automated test, or
- a documented manual reproduction + verification procedure.

## 12. Release Gate

Do not tag a version if:
- there are Console errors,
- the automated Play Mode verification is not green,
- the manual walkthrough in section 10b is not complete,
- the standalone build has not been launched and played,
- `TinyWizard.unity` is not text/YAML,
- the diff contains unreviewed generated files,
- a core system is only editor-functional,
- required prefabs are missing,
- the main gameplay loop cannot be completed.

## Level 1 Playthrough

`PlayModeVerifier.RunLevel1` solves Level 1 from start to finish through the input router.
Set `LEVEL1_SHOTS` to a folder to save a picture at each step.

Last run 2026-12-30: 27 pass / 0 fail. Regression run the same day: harness 255 pass / 0 fail,
inspector 222 pass / 0 fail. Not yet played by hand.
