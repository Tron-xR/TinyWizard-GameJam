# Tiny Wizard

You are a wizard the size of a fork, lost in a giant kitchen. Solve puzzles with your spells,
eat something magic at the end of each level, and grow a little closer to your real size.

![The wizard raises a bridge, carries cheese, crosses floating plates and grows](docs/images/gameplay.gif)

A third-person 3D puzzle game in a soft, bright low-poly style, made with Unity 6.

## Screenshots

| | |
|---|---|
| ![The wizard on a cutting-board bridge in front of a glowing crystal](docs/images/bridge.jpg) | ![The wizard dropping a block of cheese on a green plate](docs/images/cheese.jpg) |
| **Light the crystal** to raise a bridge | **Carry the cheese** to hold the gate open |
| ![A fireball hitting a lettuce leaf that floats over a jar](docs/images/burger.jpg) | ![The wizard jumping between floating plates](docs/images/plates.jpg) |
| **Build the burger** by hitting its fillings in order | **Cross the plates** before the crystal fades |

## Levels

| Level | Wizard | Spells |
|---|---|---|
| 1. The Countertop: four puzzles, no enemies | Half size | Fireball |
| 2. The Kitchen: cockroaches, spiders and flies | Full size | Fireball, Lightning, Shockwave |

The Kitchen still uses placeholder art.

## Controls

| Action | Keyboard and mouse | Gamepad |
|---|---|---|
| Move | WASD or arrow keys | Left stick |
| Look | Mouse | Right stick |
| Jump | Space | South button (A / Cross) |
| Sprint (hold) | Left Shift | Left stick press |
| Cast spell | Left click or Q | Right trigger |
| Choose spell | 1, 2, 3 | D-pad left, up, right |
| Pick up / drop | E | North button (Y / Triangle) |
| Zoom | Scroll wheel | |
| Pause | Escape | Start |

## Run it

1. Install **Unity 6000.3.11f1** from Unity Hub.
2. Clone the repository and open the folder in Unity Hub:

   ```
   git clone https://github.com/Tron-xR/TinyWizard-GameJam.git
   ```

3. Open `Assets/Scenes/MainMenu.unity` and press Play. To skip the menu, open
   `Assets/Scenes/Level1.unity` instead.

## Project layout

| Folder | Contents |
|---|---|
| `Assets/Scenes` | `MainMenu`, `Level1` (Countertop), `TinyWizard` (Kitchen) |
| `Assets/Scripts` | Game code, one folder per system: `Player`, `Spells`, `Puzzles`, `Enemy`, `UI` and more |
| `Assets/Scripts/Editor` | Builders behind the **Tiny Wizard** menu, which generate the level, wizard and enemies |
| `Assets/ThirdParty` | External art |

`Tiny Wizard > Build Level 1 (Countertop)` and `Tiny Wizard > Build Wizard Model` regenerate their
output and replace changes made to it by hand.

## More documentation

- [Game design](GAME_DESIGN.md)
- [Architecture](ARCHITECTURE.md)
- [Testing](TESTING.md)
- [Roadmap](ROADMAP.md)
- [Assets and licences](RESOURCES.md)
- [Contributor rules](CONTRIBUTING.md)

## Credits

Countertop models: [KayKit Restaurant Bits](https://github.com/KayKit-Game-Assets/KayKit-Restaurant-Bits-1.0)
by Kay Lousberg (CC0 1.0).
