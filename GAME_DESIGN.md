# Tiny Wizard — Game Design Baseline

## Core Fantasy
The player is a tiny wizard navigating a giant kitchen.

The environment should make ordinary kitchen objects feel enormous:
- counters
- cupboards
- sinks
- plates
- utensils
- food containers
- appliances
- floor gaps and obstacles

## Core Gameplay Loop

```text
Explore
  ↓
Find obstacle / enemy / objective
  ↓
Use movement or spell
  ↓
Solve traversal/combat problem
  ↓
Collect resources
  ↓
Reach objective
  ↓
Progress
```

## Player Abilities

### Movement
- Walk
- Sprint
- Jump
- Gravity
- Third-person camera

### Spells
Current:
1. Fireball: a projectile that hits what is under the crosshair
2. Lightning: instant, chains to nearby enemies and stuns them
3. Shockwave: throws enemies back and lifts the caster higher than a jump

Each spell should have:
- clear input
- cast feedback
- cooldown
- mana cost where applicable
- visual/audio feedback
- predictable gameplay effect

## Enemy Roles

### Cockroach
Suggested role:
- ground-based common enemy
- patrol/chase
- direct attack
- relatively low durability

### Spider
Suggested role:
- stronger ground/wall traversal enemy
- positional pressure
- more difficult movement pattern

### Fly
Suggested role:
- flying enemy
- vertical mobility
- harassment / ranged or dive attack

Exact stats should be tuned during playtesting rather than treated as final.

## Progression

A first playable level should establish:
1. movement
2. interaction
3. first spell
4. enemy encounter
5. resource pickup
6. objective
7. level completion

Do not build a large campaign before one level proves fun.

## UX Requirements

The player should always understand:
- current health
- current mana
- selected spell
- cooldown state
- interaction availability
- current objective
- pause state

## Audio Feedback

At minimum:
- footsteps
- spell cast
- spell impact
- enemy attack
- enemy death
- pickup
- objective completion

## Visual Feedback

At minimum:
- player damage flash
- spell VFX
- enemy hit feedback
- enemy death feedback
- pickup feedback
- objective/win feedback

## Scope Control

The project should prioritize a polished vertical slice over quantity.

A feature should be postponed if it does not improve:
- traversal,
- combat,
- puzzle interaction,
- progression,
- feedback,
- or level completion.
