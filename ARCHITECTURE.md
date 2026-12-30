# Tiny Wizard — Architecture

## 1. High-Level Structure

```text
TinyWizard Scene
│
├── Player
│   ├── PlayerController
│   ├── PlayerInputRouter
│   ├── PlayerHealth
│   ├── PlayerAnimation
│   ├── FootstepAudio
│   └── SpellManager
│       ├── AttackSpell
│       ├── LightningSpell
│       └── ShockwaveSpell
│
├── Main Camera
│   ├── ThirdPersonCamera
│   └── CameraShake
│
├── Enemies
│   └── EnemySpawner
│       ├── CockroachEnemy
│       ├── SpiderEnemy
│       └── FlyEnemy
│
├── Canvas
│   ├── HealthUI
│   ├── ManaUI
│   ├── InteractionUI
│   ├── Tutorial UI
│   └── Pause UI
│
└── Gameplay
    ├── Collectibles
    ├── LevelGoal
    └── Interactable Objects
```

## 2. Player Flow

```text
InputSystem_Actions.inputactions (Player map)
       ↓
PlayerInputRouter
       ↓
PlayerController / SpellManager / PauseManager
       ↓
Gameplay systems
```

The input layer should not contain gameplay logic.

## 3. Spell Flow

```text
Input
  ↓
PlayerInputRouter.CastSpellPressed
  ↓
SpellManager
  ↓
Active Spell
  ↓
SpellBase.StartCast()
  ↓
SpellBase.ExecuteCast()
  ↓
Target / Projectile / Environment
```

Mana and cooldown ownership remain in `SpellManager` / `SpellBase`.

## 4. Enemy Flow

```text
EnemySpawner
    ↓
Enemy prefab
    ↓
EnemyBase
    ↓
EnemyStateMachine
    ↓
Idle / Patrol / Detect / Chase / Attack / Lose / Return
```

Enemy-specific movement should be isolated from generic state transitions.

## 5. Damage Flow

```text
Attack source
    ↓
IDamageable
    ↓
PlayerHealth / EnemyHealth
    ↓
HealthChanged / Death
    ↓
UI / VFX / Spawner / Respawn
```

Avoid direct dependencies such as `EnemyAttack -> PlayerHealth` when an interface can be used.

## 6. Interaction Flow

```text
Player
 ↓
InteractionController
 ↓
SphereCast / OverlapCapsule
 ↓
GetComponentInParent<IInteractable>()
 ↓
InteractableObject / PickupObject / PushableObject
```

Distance must be evaluated from the player, not from the camera.

### Puzzles

`PuzzleSwitch` (`SpellTarget`, `PressurePlate`, `SequencePuzzle`) reports on/off, and
`PuzzleMover` slides a gate, bridge or platform while all its switches are on.
`LevelGuide` shows the hint for the current section and returns the player to its
checkpoint after a fall.

Player size is the scale of the Player transform. Movement, ground checks and camera
distance follow it. `LevelGoal.growTo` grows the player, and `SpellManager.unlockedSpells`
sets how many spells a level allows.

## 7. UI Event Flow

```text
PlayerHealth.OnHealthChanged   → HealthUI
SpellManager.OnManaChanged    → ManaUI
SpellManager.OnSpellSwitched  → ManaUI
PlayerInputRouter.PausePressed → PauseManager
```

UI should observe gameplay events rather than polling every frame where possible.

## 8. Persistence

`SaveManager` currently stores:
- player position
- player health
- active spell index

Future saves should be extended deliberately. Do not serialize transient runtime state unless required.

## 9. Editor Tools

Existing tools:
- `Tiny Wizard/Setup Scene`
- `Tiny Wizard/Setup Player Animations`
- `Tiny Wizard/Build Wizard Model`
- `Tiny Wizard/Replace Player Model`
- `Tiny Wizard/Build Giant Kitchen`
- `Tiny Wizard/Setup Interaction System`
- `Tiny Wizard/System Setup`
- `Tools/Spell System Setup`
- `Tools/Health System Setup`

Editor tools should be idempotent whenever possible.

## 10. Architectural Priorities

1. Stable player loop.
2. Stable enemy loop.
3. Stable spell loop.
4. Level/gameplay loop.
5. UI/polish.
6. Persistence and menus.
7. Content expansion.

Do not add large new systems before the core loop is playable.
