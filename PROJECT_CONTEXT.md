# Tiny Wizard — Project Context

Reference notes for developers working on this project.
Last updated: during the `v0.6.0` vertical-slice push (uncommitted work on top of `2c37edb`).

---

## 1. Project Basics

| Item | Value |
|------|-------|
| Project | Tiny Wizard |
| Path | `C:\Users\harsh\Tiny Wizard` |
| Unity version | 6000.3.11f1 |
| Render pipeline | URP (Universal Render Pipeline) |
| Input | NEW Input System (`PlayerInput` + `InputSystem_Actions.inputactions`) |
| UI | **Legacy `UnityEngine.UI`** (`Image`, `Text`) — NOT TextMeshPro |
| Repo | `git@github.com:Tron-xR/TinyWizard-GameJam.git` (the old `Tiny-Wizard.git` URL redirects), branch `master` |
| Tags | `v0.3.0` (5b2b5b1), `v0.4.0` (c70ecd4), `v0.5.0` (8b4527e) |
| Scenes | `Assets/Scenes/TinyWizard.unity` (gameplay), `Assets/Scenes/MainMenu.unity` (menu) |
| Build settings | `MainMenu.unity` (index 0) then `TinyWizard.unity` (index 1) |

Scale of the game is "tiny" — a small wizard in a giant kitchen.
Enemies use the `TinyAgent` NavMesh agent (radius `0.15`, height `0.3`, climb `0.1`, agentTypeID `-334000983`).

---

## 2. Git History (what was built, in order)

```
(uncommitted)  v0.6.0 vertical slice: enemy prefabs, encounter, main menu,
               validator, enemy AI bug fixes
2c37edb        Fix SystemSetupWindow duplicate guards + FootstepAudio null defaultSounds
3ef35a5        Add PROJECT_CONTEXT.md; commit scene setup results (ManaUI, PauseCanvas)
7e7b6a0        Fix font reference: Arial.ttf -> LegacyRuntime.ttf for Unity 6000
57ee98e        Fix ManaUI/PauseManager field access (private -> public)
8b4527e        Wire new systems into scene + create SystemSetupWindow editor tool   [v0.5.0]
c70ecd4        Add 12 missing systems + rename PushSpell -> AttackSpell             [v0.4.0]
5b2b5b1        Add health system + fix animation clips                             [v0.3.0]
ca594cc        Add enemy AI system (Cockroach, Spider, Fly) + modular state machine
493f9ac        Add spell system (Attack, Freeze, Bounce) + prefabs + editor tool
3cfa951        Refactor to kinematic MovePosition character controller
58afa60        Add modular interaction system (pickup, push, raycast)
1f70e79        Rewrite README
```

---

## 3. Script Inventory

### 3.1 Player — `Assets/Scripts/Player/`
| Script | Purpose |
|--------|---------|
| `PlayerController.cs` | Kinematic movement, `MovePosition`/`SlideMove`, jump, gravity, sprint, rotation. Public API: `GetCurrentSpeed()`, `IsGrounded`, `Launch(Vector3)`, `GetVelocity()` |
| `GroundChecker.cs` | OverlapSphere-based ground detection (rewritten several times) |
| `PlayerInputRouter.cs` | The single consumer of the `Player` action map. C# events: `JumpPressed`, `InteractPressed`, `CastSpellPressed`, `PausePressed`, `SpellSlot1Pressed`, `SpellSlot2Pressed`, `SpellSlot3Pressed`. Polled properties: `MoveInput`, `LookInput`, `ZoomInput`, `SprintHeld`. Internal `Inject*` seams exist for the automated verifier only. |
| `PlayerHealth.cs` | Implements `IDamageable`. HP, i-frames, hit flash, death/respawn. Event `OnHealthChanged(float,float)`, `OnPlayerDeath`, `OnPlayerRespawn` |
| `PlayerAnimation.cs` | **NEW (v0.4.0)**. Smooth-damps speed into Animator float `Speed`, sets `IsGrounded` |
| `FootstepAudio.cs` | **NEW (v0.4.0)**. `OnFootstep()` public method for animation events; picks clip by ground tag, random pitch, `PlayOneShot` |

### 3.2 Camera — `Assets/Scripts/Camera/`
| Script | Purpose |
|--------|---------|
| `ThirdPersonCamera.cs` | Orbit follow with pivot, zoom, collision, smoothing |
| `CameraShake.cs` | **NEW (v0.4.0)**. Singleton (`Instance`), `Shake()` / `Shake(duration, magnitude)`, offsets `localPosition` in `Update` |

### 3.3 Spells — `Assets/Scripts/Spells/`
| Script | Purpose |
|--------|---------|
| `SpellBase.cs` | Abstract: cooldown, mana cost, cast delay, VFX/SFX hooks, `StartCast`/`ExecuteCast` |
| `AttackSpell.cs` | **Renamed from `PushSpell.cs` in v0.4.0.** Fireball: projectile from `CastOrigin` to the crosshair, small area damage |
| `LightningSpell.cs` | Instant hit on the targeted enemy, chains to neighbours in line of sight, stuns |
| `ShockwaveSpell.cs` | Damages and launches enemies around the caster, lifts the caster |
| `SpellManager.cs` | Owns spell list, input, cooldown/mana. **Instance** events `OnSpellSwitched(int)`, `OnManaChanged(float)`, `OnCooldownUpdated(float)`. Public: `ActiveSpell`, `ActiveSpellIndex`, `SpellCount`, `CurrentMana`, `MaxMana`, `HasMana`, `CastOrigin`, `UseMana(float)`, `SwitchToSpell(int)` |
| `SpellProjectile.cs` | Swept projectile, ignores its caster and trigger volumes |
| `IDamageable.cs` | Shared damage interface (used by both player and enemy health) |

`SpellManager.GetAimPoint` is the single aiming source: a ray from the camera pivot, which is the
screen centre. `CrosshairUI` shows it and turns red over an enemy.

Prefab: `SpellProjectile.prefab`.

### 3.4 Enemy — `Assets/Scripts/Enemy/` (15 files)
`EnemyBase`, `EnemyStateMachine`, `EnemyPatrol`, `EnemyDetection`, `EnemyAttack`,
`EnemyHealth`, `EnemyAnimator`, `EnemyAudioHandler`, `EnemyVFXHandler`,
`EnemySpawner`, plus movement/types: `FlyingEnemyMovement`, `SpiderWallMovement`,
`CockroachEnemy`, `SpiderEnemy`, `FlyEnemy`.

State flow: `Idle → Patrol → DetectPlayer → Chase → Attack → LosePlayer → ReturnToPatrol → Patrol`
(there is no `DetectPlayer` state in the enum — detection is a per-frame check in
`EnemyBase.Update` that fires `OnPlayerDetected` and forces the transition to `Chase`.)

`EnemyHealth.OnDeath` is an instance `System.Action`. `EnemySpawner` subscribes per-instance
and advances waves when `aliveCount` hits 0, with difficulty scaling.

**Prefabs now exist** at `Assets/Prefabs/Enemies/`: `Cockroach.prefab`, `Spider.prefab`,
`Fly.prefab`. Built by `Tiny Wizard/Build Vertical Slice/1 - Build Enemy Prefabs`.

Enemy runtime fixes applied in v0.6.0:
- `EnemyAttack` gains a timing fallback. Without animation events an attack used to
  never deal damage *and* never end, so the state machine hung in `Attack` forever.
  `useAnimationEvents = false` auto-hits after `autoHitDelay`; `maxAttackDuration`
  force-ends the attack as a backstop. `BeginAttack()` was added for enemies whose
  impact happens away from their start position (Spider lunge, Fly dive).
- `SpiderEnemy.UpdateChase()` used to lunge without entering `Attack`, so it never
  applied damage. It now calls `attack.BeginAttack()` and transitions to `Attack`.
- `FlyEnemy` circles, pauses as a warning, then dives at the player. `FlyingEnemyMovement` carries
  the height in `NavMeshAgent.baseOffset`; writing the Y position has no effect.
- `Fly.prefab`: the collider must stay on the visible body (y 1.1), or shots pass through it.
- `EnemySpawner` replaces `Invoke` with a `Time.time` schedule and recovers if the
  last enemy of a wave dies mid-spawn. Empty config now logs a clear error.
- `EnemyBase` initializes `EnemyVFXHandler`; `EnemyAudioHandler.StartChaseLoop()`
  is null-guarded.
- `UnityEditor.Handles` calls in `EnemyBase`/`EnemyHealth` gizmos are now `#if UNITY_EDITOR`
  guarded so a player build cannot fail on an editor-only API.

### 3.5 Interaction — `Assets/Scripts/Interaction/`
`IInteractable`, `InteractableObject`, `InteractionController`, `InteractionUI`,
`PickupObject`, `PushableObject`. SphereCast radius 0.5 + OverlapCapsule fallback,
distance checked from the **player** (zoom-proof), `GetComponentInParent<IInteractable>()`.

### 3.6 UI — `Assets/Scripts/UI/`
| Script | Purpose | Notes |
|--------|---------|-------|
| `HealthUI.cs` | Filled `Image` bar, colour tiers, text, death overlay | subscribes `PlayerHealth.OnHealthChanged` |
| `ManaUI.cs` | **NEW (v0.4.0)**. Smoothed mana fill + text + spell name | `manaFill`/`manaText` are **public** (see §6) |
| `PauseManager.cs` | **NEW (v0.4.0)**. `Time.timeScale`, cursor, canvas toggle, `Restart()`, `MainMenu()`, `Quit()` | `pauseCanvas` is **public**; pause is driven by `PlayerInputRouter.PausePressed` (the dead `pauseKey` field was removed) |
| `MainMenuController.cs` | **NEW (v0.4.0)**. `Play()`, `Continue()`, `OpenSettings()`, `CloseSettings()`, `Quit()` | loads scene `gameSceneName = "TinyWizard"` |
| `TutorialManager.cs` | **NEW (v0.4.0)**. `TutorialPrompt[]` with optional dismiss-on-move / dismiss-on-interact |
| `InteractionUI.cs` | Interaction prompt text (legacy `Text`) | |

### 3.7 Gameplay / Utilities
| Script | Purpose |
|--------|---------|
| `Gameplay/Collectible.cs` | **NEW**. `CollectibleType { HealthOrb, ManaOrb, Key }`, rotate + bob idle motion, optional VFX/SFX |
| `Gameplay/LevelGoal.cs` | **NEW**. Trigger → show win canvas → load next scene after delay |
| `Utilities/ObjectPool.cs` | **NEW**. Generic `ObjectPool<T> where T : Component`; ctor `(prefab, initialSize, parent)`, `Get(pos,rot)`, `Return(obj)`, `Clear()` |
| `Utilities/SaveManager.cs` | **NEW**. Static JSON save. `SaveData { playerX/Y/Z, playerHealth, activeSpellIndex }`, `Save()`, `Load()`, `ApplySave()`, `DeleteSave()`, `HasSave()` |

### 3.8 Editor tooling — `Assets/Scripts/Editor/`
| Script | Menu |
|--------|------|
| `TinyWizardSceneSetup.cs` | `Tiny Wizard/Setup Scene` |
| `AnimatorSetupHelper.cs` | `Tiny Wizard/Setup Player Animations`, `Tiny Wizard/Replace Player Model` |
| `GiantKitchenBuilder.cs` | `Tiny Wizard/Build Giant Kitchen` |
| `InteractionSetupHelper.cs` | `Tiny Wizard/Setup Interaction System` |
| `SpellSetupWindow.cs` | `Tools/Spell System Setup` |
| `HealthSetupWindow.cs` | `Tools/Health System Setup` |
| `SystemSetupWindow.cs` | **`Tiny Wizard/System Setup`** (v0.5.0) |
| `SetupValidator.cs` | **`Tiny Wizard/Validate Project Setup`** (v0.6.0) — read-only reference audit + NavMesh rebake |
| `VerticalSliceBuilder.cs` | **`Tiny Wizard/Build Vertical Slice/...`** (v0.6.0) — enemy prefabs, encounter, main menu, NavMesh |

`SystemSetupWindow` buttons:
1. Create ManaUI on Canvas
2. Create Pause Canvas
3. Wire PauseManager
4. Fix PlayerHealth Renderer
Plus "Do All Steps" which runs all four.

All three are idempotent: `SystemSetupWindow` reuses an existing `ManaUI` / `PauseCanvas`,
`VerticalSliceBuilder` deletes and rebuilds what it created, `SetupValidator` only reads.

`VerticalSliceBuilder` sub-commands:
- `1 - Build Enemy Prefabs` → `Assets/Prefabs/Enemies/{Cockroach,Spider,Fly}.prefab` + `Assets/Materials/Generated/*.mat`
- `2 - Build Encounter` → `Encounter` root in the gameplay scene: player start, `BreadSlice_Step`, `LevelGoal`, `Collectible_Health`, `Collectible_Mana`, `SpawnPoints` (5), `EnemySpawner`; plus `WinCanvas`
- `3 - Create Main Menu Scene` → `Assets/Scenes/MainMenu.unity`
- `Bake NavMesh` → rebuilds the `NavMeshSurface` in the open scene
- `6 - Build HUD + Pause Menu` → `HealthUI`, death overlay, pause buttons
- `7 - Build Player Visual` → wizard model, generated clips, `PlayerController.controller`
- `8 - Build Sounds + Effects` → placeholder audio, particles, spell materials (`FeedbackBuilder`)
- `Build Everything` → all of the above, in the right order

---

## 4. Scene Wiring — `Assets/Scenes/TinyWizard.unity`

Kitchen layout (world units): floor `x -24..24`, `z -8..24`, top at `y = 0.1`.
Counters occupy `x -8..8`, `z -1..5` with a top surface at `y = 2`.
The open floor **behind** the counters (`z 5..24`) is where the encounter lives.

Key fileIDs (stable anchors for YAML editing):

| Object | fileID |
|--------|--------|
| Player GameObject | `1017788641` |
| Player Animator | `1017788645` |
| Player PlayerController | `1017788642` |
| Player PlayerInputRouter | `1017788656` |
| Player SpellManager | `1017788650` |
| Player PlayerHealth | `1017788652` |
| Player FootstepAudio | `1017788653` |
| Player PlayerAnimation | `1017788654` |
| Player AudioSource | `1017788655` |
| Player PlayerInput (Input System) | `1017788646` |
| Player CapsuleCollider | `1017788647` |
| Player Rigidbody | `1017788648` |
| Player CameraTarget (Transform) | `375842263` |
| Main Camera GameObject | `849415858` |
| Main Camera ThirdPersonCamera | `849415863` |
| Main Camera CameraShake | `849415864` |
| AttackSpell component | `81287849` |
| GameManager / PauseManager | `2000000000` / `2000000002` |
| ManaUI SpellIcon | `1920000000`–`1920000003` |
| ManaUI SpellNameText | `1920000010`–`1920000013` |

Wired in v0.5.0 (direct YAML edits):
- AttackSpell GUID fixed: `0ac53a8744c808645b182561f061b9de` → `e246c95641386874ebe1e4576183486a`
  and class identifier `PushSpell` → `AttackSpell`
- `CameraShake` added to Main Camera
- `GameManager` GameObject created with `PauseManager` (fileID `2000000000`/`1`/`2`)
- `AudioSource` + `FootstepAudio` + `PlayerAnimation` added to Player

Created by running `Tiny Wizard > System Setup`:
- `PauseCanvas` (inactive by default) with `Overlay` + `PauseText`, wired to `PauseManager.pauseCanvas`
- `ManaUI` under Canvas with `ManaBar_Fill` + `ManaText`

Fixed in v0.6.0 (direct YAML edits):
- Removed the duplicate broken `ManaUI` tree; exactly one `ManaUI` / `ManaText` / `ManaBar_Fill` remains
- `SpellManager.useMana` set to `1`
- `PlayerController.animator` → `1017788645`, `PlayerController.cameraTransform` → `375842263`
- `ManaUI.spellIcon` / `ManaUI.spellNameText` assigned to the new child objects
  (placeholder `Image` with no sprite + label text; see `RESOURCES.md`)

Created by `Tiny Wizard > Build Vertical Slice` (Editor-generated, so fileIDs are
assigned by Unity and are not stable anchors):
- `Encounter/` with `BreadSlice_Step`, `LevelGoal`, `Collectible_Health`, `Collectible_Mana`,
  `SpawnPoints/`, `EnemySpawner`
- `WinCanvas` (inactive until the goal is reached)

The stray `CockroachEnemy` object that used to sit loose in the scene is removed by
the builder — use the prefabs instead.

Script GUIDs for new scripts:
```
AttackSpell     e246c95641386874ebe1e4576183486a
CameraShake     94ad5cde1f7ecc443985d460e833583e
FootstepAudio   6dc97f7e9361e15479fd9f97c2843f80
PlayerAnimation 839606f70f350884f94ec18ba1e7d698
PauseManager    537200b33af156b4ea5a7b1acbb189b0
ManaUI          ed692bb80109c0443bd062ebdb2118df
```

---

## 5. Animation Setup

- Source clip FBX: `Assets/Animations/PlayerAnimation.fbx` (Generic rig). It currently contains no takes, so
  the clips in use are generated into `Assets/Animations/Generated/` by `7 - Build Player Visual`
  - idle `0-56`, walk `56-130`, run `130-190`, jump `190-247`
- Wizard model: `Assets/Prefabs/Player/Wizard.prefab`, generated by `Tiny Wizard/Build Wizard Model`
  (`WizardModelBuilder.cs`: shapes and colours). Clips animate its parts by name, so keep `body`, `head`,
  `hat`, `armL`, `armR`, `footL` and `footR`.
- Old mesh FBX, no longer used in a scene: `Assets/Animations/animated_wizard_final.fbx`
- Controller: `Assets/Animations/PlayerController.controller`
  - States: Idle, Walk, Run, Jump, Fall
  - Params: `Speed` (float), `IsGrounded` (bool), `JumpTrigger` (trigger)
- `AnimatorSetupHelper.SetupAnimations()` calls, in order:
  `ResetModelFBXClips()` → `ConfigureFBXClips()` → `CreateAnimatorController()` →
  `AssignClipsToController()` → `AssignControllerToPlayer()`
- **Important fix:** only the animation FBX gets custom clips. Earlier versions also
  re-imported clips on the mesh FBX and set an explicit `takeName`; both caused empty
  `curves: []` in the meta and broken animation. Do not reintroduce either.

---

## 6. Gotchas and Known Issues

1. **Built-in font renamed in Unity 6.** `Resources.GetBuiltinResource<Font>("Arial.ttf")`
   throws `ArgumentException`. Use `"LegacyRuntime.ttf"`. This bit us in
   `SystemSetupWindow` and again in `HealthSetupWindow`.
2. **`SystemSetupWindow` is now idempotent** (fixed in `2c37edb`). It reuses an existing
   `ManaUI` and `PauseCanvas` instead of creating duplicates. The scene currently has
   exactly one of each after the v0.6.0 cleanup.
3. **The `MainMenu` scene now exists** at `Assets/Scenes/MainMenu.unity`, generated by
   `Tiny Wizard/Build Vertical Slice`. It is build index 0 so it loads first.
   `PauseManager.MainMenu()` and `LevelGoal.nextSceneName` both point at it.
4. **`SpellManager.useMana` is now `1`.** The mana bar drains on cast and refills.
5. **`FootstepAudio` is null-safe** (fixed in `2c37edb`) — `defaultSounds` and
   `surfaceSounds` are guarded. Clips themselves are still missing; see `RESOURCES.md`.
6. **`PlayerHealth.playerRenderer` is assigned** to the `Model Cube` renderer
   (fileID `545831046`), done by the "Fix PlayerHealth Renderer" step.
7. **Enemy attacks need the timing fallback.** Prefabs ship with no `Animator`, so no
   attack animation events exist. `useAnimationEvents` must stay `false` for the
   Cockroach (auto-hit) and `true` for the Spider/Fly, which drive their own impact
   timing from the lunge/dive and call `OnAttackHit()` / `OnAttackFinished()`.
8. **Enemy agent settings must match the baked NavMesh.** The NavMesh was baked with
   `TinyAgent` (radius `0.15`, height `0.3`). Do not change a prefab's
   `NavMeshAgent.radius`/`height` above those values or the agent will not be on the mesh.
9. **The player is kinematic**, so launch it with `PlayerController.Launch`, not forces.
   Note `NavMeshAgent` still uses `.velocity` — AIModule has no `linearVelocity`.
10. **Scene YAML is edited by hand in this project.** It is legitimate to patch it
    directly, but always reuse the fileID anchors in §4 and verify component lists
    (`m_Component`) match the added MonoBehaviour blocks. Anything Unity generates
    (prefabs, `Encounter`, `MainMenu`, NavMesh data) must be created in the Editor.
11. **Nothing in the v0.6.0 push has been compiled or play-tested yet.** Run
    `Tiny Wizard/Build Vertical Slice/Build Everything`, then
    `Tiny Wizard/Validate Project Setup`, then Play, before committing.

---

## 7. How to Continue

Typical order for a new developer:

1. Open `Assets/Scenes/TinyWizard.unity` in Unity 6000.3.11f1 and let it compile.
2. Run `Tiny Wizard/Build Vertical Slice/Build Everything`. This creates the enemy
   prefabs, the `Encounter`, bakes the NavMesh, writes `MainMenu.unity`, and updates
   build settings.
3. Run `Tiny Wizard/Validate Project Setup` and clear every ERR.
4. Play-test the loop: move, jump the `BreadSlice_Step`, cast all three spells, take
   and deal damage, survive two waves, collect both orbs, touch the goal, return to
   the menu, use Play/Continue/Quit.
5. Fill the remaining asset gaps listed in `RESOURCES.md`, then update
   `TODO.md` / `ROADMAP.md` / `TESTING.md` with what was actually verified.
6. Commit in focused chunks and tag `v0.6.0`.

Useful commands: `Tiny Wizard/Setup Scene`, `Tiny Wizard/Setup Player Animations`,
`Tiny Wizard/Build Giant Kitchen`, `Tiny Wizard/Setup Interaction System`,
`Tiny Wizard/System Setup`, `Tiny Wizard/Validate Project Setup`,
`Tiny Wizard/Build Vertical Slice/...`, `Tools/Spell System Setup`,
`Tools/Health System Setup`.
