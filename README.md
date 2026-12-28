# Fog World

Fog World is a 2D pixel-art platformer shooter made in Unity. Thick fog covers the level. You push it back by moving and shooting, and it grows back over time. Your guns also kick you backwards, so firing is a way to move as well as a way to fight.

Made by a team of three.

## Features

- **Real-time fog:** you clear fog around you as you move, and your shots cut paths through it. Cleared fog slowly returns. Lights keep areas clear, and beating every target in some rooms opens a permanent clearing.
- **Recoil movement:** a pistol and a shotgun that push you opposite to where you aim. Guns reload while you are on the ground.
- **Grappling hook:** swing from walls and reel yourself in, or pull lighter enemies towards you.
- **Enemies:** chasers, shooters, turrets, shield bearers, moth swarms drawn to gunfire, snipers that aim through the fog, and others. See [Docs/Enemies.md](Docs/Enemies.md).
- **Connected rooms:** rooms load and unload around you as you explore. Find four keys to open the way to the last room.
- **Checkpoints and tutorial shadows:** you respawn at the current room's checkpoint, and shadow figures demonstrate moves in some rooms.
- **HUD:** hearts, ammo, keys, a corner map and an optional speedrun timer.

## Controls

| Action | Keyboard and mouse | Gamepad |
|---|---|---|
| Move | A / D or left / right arrow | Left stick |
| Jump (hold to jump higher) | Space or W | Bottom face button (A / Cross) |
| Aim | Mouse | Right stick |
| Fire | Left mouse button | Right trigger |
| Weapon wheel (hold, point, release) | Right mouse button | Left trigger |
| Previous / next weapon | Scroll up / down | Left / right shoulder |
| Select weapon 1, 2 or 3 | 1, 2, 3 | None |
| Full map (hold) | Tab | Select |
| Pause | Escape | None |

With the grappling hook equipped, press fire to launch it, keep holding fire to stay attached, and hold jump to reel in. Let go of fire to release.

## Open and run

You need:

- Unity **6000.6.0f1**, installed through Unity Hub
- [Git](https://git-scm.com/), which Unity also uses to download one of the packages
- [Git LFS](https://git-lfs.com/), because the art and audio files are stored with it

1. Clone the project:

   ```
   git lfs install
   git clone https://github.com/DenzHa24/Fog-World.git
   ```

2. In Unity Hub, add the `Fog-World` folder and open it with Unity 6000.6.0f1. The first import takes longer than later ones.
3. Open `Assets/Scenes/Test main.unity`. The level scenes open alongside it.
4. Press Play, then click **Start** in the game's menu.

To try a single room, open its `Level_` scene on its own and press Play.

## Project layout

| Path | Contents |
|---|---|
| `Assets/Settings/Scripts` | Game code |
| `Assets/Scenes` | Main scene, levels and test scenes |
| `Assets/Prefabs` | Player, enemies, objects and pickups |
| `Assets/Data` | Weapon, enemy and key settings |
| `Assets/Tests/Editor` | Edit Mode tests, run from Unity's Test Runner window |

## Credits

Third-party art and audio are listed in [Assets/references.txt](Assets/references.txt).
