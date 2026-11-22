# Enemies

Record of every enemy in the project: what it does, where its files are, and how to set it up.
Code lives in `Assets/Settings/Scripts/Enemies`, prefabs in `Assets/Prefabs/Enemies`, enemy types (weights) in
`Assets/Data/Enemies`. Try them all in `Assets/Scenes/Enemy Test.unity`.

## Test scene

`Enemy Test` is a row of 15 rooms (30 × 18 each, joined by doorways), **one enemy per room**, left to right:
Turret, Hover Turret, Ground Path Walker, Flying Path Walker, Ground Chaser, Flying Chaser, Ground Shooter,
Flying Shooter, Recoil Hunter, Shield Bearer, Splitter, Moth Swarm, Lantern Bearer, Echo, Fog Sniper.
Each room is named `<Enemy> Room`, holds its enemy as a child object, lists it in *Enemies* (so killing it clears
the room), has its own spawn point, and shows a one-line hint about the enemy in the HUD.
Rooms for grounded enemies have a 1-high bump and a 2-high block to jump; rooms for flyers have a platform to fly
around. The Turret is mounted on the ceiling (its wake radius and range are raised to 18 in that room to reach the floor).

## How enemies are built

Every enemy is one class deriving from **`Enemy`** (`Enemies/Core/Enemy.cs`), which handles what they all share:

| Shared behaviour | Inspector field(s) on the enemy |
|---|---|
| Wakes when the player is within a radius and visible, gives up beyond another radius | Wake Radius, Give Up Radius |
| Walls always block sight; fog optionally does too (a Lantern Bearer's light cancels it) | Fog Blocks View, Sight Blockers |
| Contact damage (toggle). Enemies that only hurt by touch deal 2, others 1 | Contact Damage, Contact Damage Amount |
| Brief stun when hit (AI pauses, knockback plays out) | Stun Time |
| AI pauses while the grappling hook is stuck in it, then replans | (automatic) |
| Recoil and pushes divided by the Enemy Type's weight | via Grappleable → Enemy Type |
| Resets (position, health, ammo) when the player dies; dead ones revive unless their room was cleared | Reset On Player Death |
| Allies: enemies in the same **Enemy Group** don't hurt each other; bullets fly through allies | Group |

Shared pieces that variants reuse (grounded/flying versions of the same idea):

- **`EnemyGun`**: holds any player gun (`WeaponData`), so magazine, reload, cooldown, pellets, spread, sound and
  recoil match the player's exactly. Separate **Damage** per enemy. Leads moving targets (Lead Accuracy) with
  random Aim Spread, and flashes red (above the fog) for Telegraph Time before each shot.
  Grounded holders only reload on the ground, like the player.
- **`GroundMotor`**: walking/jumping. Jumps walls it can clear, gaps with ground across, and up to higher targets;
  stops at walls too tall and drops too deep (unless the target is below).
- **`FlyingMotor`** + **`FlightPathfinder`**: flies straight when clear, otherwise A* around walls on a grid
  tested on the fly against the Ground layer (works with streamed rooms, no baking).
- **`WaypointPath`** + **`Waypoint`**: looping paths made of invisible child objects (see below).
- **`AimLaser`**: red aiming line drawn above the fog. Any enemy with one shows it while its `EnemyGun` telegraphs
  (turrets); the Fog Sniper drives it itself. Add it to another shooter to give it the same warning.

The player's bullets have no group, so they hit every enemy. `Shield` colliders take hits without passing damage on.

## Waypoint paths

A path is an object with a `WaypointPath` component. Its direct children with a `Waypoint` component are the
points, in hierarchy order; the path always loops back to the first. Each waypoint sets the **shape of the segment
leaving it**:

- **Linear**: straight line.
- **Bezier**: bent by this waypoint's *Handle Out* and the next waypoint's *Handle In* (drag the yellow handles in
  the Scene view with the path selected).
- **Curved**: smooth curve through the points, shaped automatically (Catmull-Rom).

These match the Linear / Bezier / Auto knot modes of Unity's Splines package, but use plain child objects as asked.
The path is captured when the game starts, so it can sit inside the walker's prefab without moving with it.
Use the **Add Waypoint** button on the path's inspector to append points.

The path is drawn **red** in the Scene view wherever it runs through Ground (closer than *Gizmo Clearance*, 0.45 by
default). Keep flying paths clear of red. If a flying path does run through a wall, the Flying Path Walker detours
around it (with the flying pathfinder) to the next clear point on the loop instead of getting stuck, but it won't
follow the shape you drew there. Also note that moving one *Curved* waypoint reshapes its neighbouring segments too.

## Enemy list

| Enemy | Prefab | Script | Moves | Attack | HP | Weight |
|---|---|---|---|---|---|---|
| Turret | `Turret` | `Turret` (Surface) | Stationary, any surface (rotate it) | Gun (Pistol), 360°, range 12; red aim laser for 0.6 s before each shot | 4 | none (hook anchor) |
| Hover Turret | `Hover Turret` | `Turret` (Hover) | Hovers in place, bobbing | Gun (Pistol), 360°, range 12; red aim laser for 0.6 s before each shot | 3 | 2 |
| Ground Path Walker | `Ground Path Walker` | `GroundPathWalker` | Walks/jumps a looping path, ignores player | Contact 2 | 3 | 1.5 |
| Flying Path Walker | `Flying Path Walker` | `FlyingPathWalker` | Flies a looping path exactly, ignores player | Contact 2 | 2 | 0.5 |
| Ground Chaser | `Ground Chaser` | `GroundChaser` | Runs at player, jumping walls/gaps | Contact 2 | 3 | 0.8 |
| Flying Chaser | `Flying Chaser` (was *Light Flyer*) | `FlyingChaser` | Flies at player around walls | Contact 2 | 2 | 0.5 |
| Ground Shooter | `Ground Shooter` | `GroundShooter` | Keeps ~5 units away, never walks off ledges backing up | Gun (Shotgun) + contact 1 | 3 | 1.2 |
| Flying Shooter | `Flying Shooter` (was *Heavy Flyer*) | `FlyingShooter` | Keeps ~7 units away, flies around walls to get a shot | Gun (Pistol) + contact 1 | 4 | 3 |
| Recoil Hunter | `Recoil Hunter` | `RecoilHunter` | Jumps, then fires *away* from the player on the way up to launch itself at them (steeply over anything in the way); only launches while airborne; reloads only on the ground | Contact 2 | 3 | 1.4 |
| Lantern Bearer | `Lantern Bearer` | `LanternBearer` | Drifts near home, keeps away from player | None. Its light clears fog and lets enemies see through fog | 2 | 0.5 |
| Moth (Swarm) | `Moth` (0.6 wide), `Moth Swarm` (6 moths, spread out) | `Moth` | Chases nearby bullets and flocks to where you last fired | Contact 1 (swarm) | 1 | 0.25 |
| Splitter | `Splitter` | `Splitter` | Flying chaser | Contact 2; splits into 2 Splitlings on death (they join its room) | 5 | 2.5 |
| Splitling | `Splitling` | `FlyingChaser` | Flying chaser | Contact 2 | 1 | 0.4 |
| Shield Bearer | `Shield Bearer` | `ShieldBearer` | Slow ground chaser; shield blocks bullets. Waits *Reaction Time* (0.6 s) after you get behind it, then flips at *Flip Speed* (1.5 flips/s, ~0.67 s) | Contact 2 | 5 | 4 |
| Echo | `Echo` | `Echo` | Hovers ~7 units away | Fires your own last shot (same gun) back at you 1 s later | 3 | 1 |
| Fog Sniper | `Fog Sniper` | `FogSniper` | Stationary | Red laser through the fog: tracks 1.2 s, locks 0.35 s, fires the Bazooka Sniper (rocket explodes on contact: 2 damage to everything within 2 units, range 25) | 3 | 2 |
| Target Dummy | `Target Dummy` | `TargetDummy` | Stationary practice target | None | 3 | none |

New data assets: `Data/Enemies/Groups/Fog Creatures` (the group every enemy uses), one Enemy Type per enemy
(the old *LightFlyer* / *HeavyFlyer* types were renamed to *Flying Chaser* / *Flying Shooter*), and
`Data/Weapons/Bazooka Sniper` + `Sniper Rocket` (used by the Fog Sniper; a fat dark-green gun whose rocket explodes
on contact). The player can get it too, from `Prefabs/Pickups/Bazooka Sniper Pickup` (one is placed in the test
scene's first room, next to the spawn). The player's own blasts never hurt them.

## Placing enemies in a level

1. Drag the prefab in. Ground enemies need floor under them; turrets can be rotated onto walls/ceilings.
2. Add each enemy's **Health** to its Room's *Enemies* list if killing it should count toward clearing the room
   (for a Moth Swarm, add every moth). Splitter halves add themselves.
3. Path walkers: move the child **Path**'s waypoints; keep ground walkers' points at walkable height.
4. Optional: give some enemies a different **Group** to make them fight each other.

## Changes to existing systems

- `Projectile`: optional shooter group and damage override; passes through its shooter and allies; Shields block
  damage; `Projectile.Active` list (moths).
- `ProjectileData` **Explosion** settings (any bullet can use them): Explosion Radius > 0 makes it explode on contact,
  dealing its damage once to every Health in the radius (except the shooter and allies; splash goes around Shields),
  pushing physics objects away, clearing fog and showing an `ExplosionFlash`. Optional sound.
- `FogOfWar.FogAt(point)`: how foggy a point is (for Fog Blocks View).
- `Grappleable.IsHooked` (set by `GrapplingHook`); the hook's impact damage is blocked by Shields.
- `PlayerLife.Respawned` event (enemies reset on it).
- `Room.AddEnemy / RemoveEnemy / Holding` (Splitter halves).
- `TargetDummy` now derives from `Enemy`.

## Tuning notes from playtesting

- Ground enemies use box colliders with a small **Edge Radius** (0.08). Square corners snag on the seams between
  tiles because the ground tilemap has no Composite Collider; keep the radius if you resize them.
- Recoil scales with 1 / weight. At weight 0.6 a shotgun-firing Recoil Hunter flew ~12 units up; 1.4 gives a hop of
  about 2 units.
- Turrets and snipers need a clear line to where the player will stand: the edge of the block a turret sits on
  blocks its view of the floor right below. The test scene's Fog Sniper is perched in mid-air for that reason.
- Wake radius and gun range are measured straight-line: a ceiling or high turret needs them raised to reach the floor.

## Known limits

- Ground chasers follow, they don't pathfind: they can be led into dead ends (as agreed).
- Ground path walkers can't follow the exact shape of curves in the air; they walk/jump point to point and skip
  points they can't reach after 3 seconds.
- The Echo copies guns only; the grappling hook isn't echoed.
