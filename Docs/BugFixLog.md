# Bug Fix Log

## 2026-11-26: Whole-repo audit

### 1. Rooms could load twice when the player turned back at a border
- **File:** `Assets/Settings/Scripts/Rooms/RoomStreamManager.cs` (`LoadRoom`, `UnloadRoom`)
- **Bug:** If the player left a room's neighbourhood before that room finished loading, the unload ran on a scene that wasn't loaded yet. Unity rejected it, but the room had already been dropped from `loadedRooms`. The load then finished, the room stayed loaded, and coming back loaded a second copy, with duplicate enemies, `Room`s and fog reveals.
- **Fix:** Each room's load is now stored in `loads`. An unload that arrives mid-load waits: the load's `completed` callback unloads the room if it's no longer wanted. A room wanted again mid-load reuses the load already running instead of starting a second one.

### 2. Room streaming needed every scene to re-tag the player
- **File:** `Assets/Settings/Scripts/Rooms/RoomSceneRoot.cs`
- **Bug:** The room trigger checked `CompareTag("Player")`, but `Player.prefab` is Untagged. Only scenes that overrode the tag by hand streamed rooms, so a new level using the plain prefab would never load its neighbours, and nothing reported an error.
- **Fix:** It now checks `GetComponentInParent<PlayerLife>()`, the same way every other trigger finds the player.

### 3. Moths chased a gunshot from the previous Play session
- **File:** `Assets/Settings/Scripts/Enemies/Types/Moth.cs`
- **Bug:** Domain reload is off, so static fields survive between Play sessions while `Time.time` restarts at 0. A shot at second 200 kept moths flying to that old spot for about the first 200 seconds of the next session (editor only).
- **Fix:** `lastShotTime` is reset when Play mode starts, the same pattern `UsedOnce` uses.

### 4. No test for room clearing
- **File:** `Assets/Tests/Editor/ObjectTests.cs`
- **Gap:** Nothing tested the rule that opens a room's gates, so a change that broke it could leave rooms impossible to clear.
- **Fix:** Added `RoomClearsOnlyOnceEveryEnemyIsDeadIncludingLateAdditions`. It checks that the room stays closed while any enemy lives, that enemies added late (like a Splitter's halves) count, and that the room clears when the last one dies.

### 6. Leftover debug logs and dead code in room streaming
- **Files:** `RoomSceneRoot.cs`, `RoomStreamManager.cs`
- **Problem:** `"Entered not triggerd"` printed for every collider entering a room trigger (and threw a NullReferenceException when `roomData` was empty). Five more `Debug.Log` lines printed on every load, unload and room change. `detectedRoomSize`, `roomBounds` and `RoomSceneRoot.Awake` were never read.
- **Fix:** Deleted them.

### Not changed
- **5. Unused `com.unity.ai.inference` package:** kept, because another developer may need it.

## 2026-11-26: Review of commit 03b5fe8 (game objects)

1. **Ammo orb core stayed visible during cooldown** (`AmmoOrb.cs`): it now hides the orb sprite's GameObject, so the Core child hides too. If the sprite is on the orb's own object, it only turns off the renderer, so `Update` keeps running.
2. **VS Code solution name** (`.vscode/settings.json`): `dotnet.defaultSolution` was committed with a machine-specific folder name. It needs to be `Fog-World.slnx` in commits, but local tooling keeps rewriting it, so leave this file out of commits.
3. **Light shadows from slow-moving walls didn't redraw** (`FogLight.cs`, `CastRays`): wall distances are now only stored when they change by more than half a fog pixel, so slow movement adds up until it triggers a redraw.
4. **Rotation math repeated per pixel** (`FogLight.cs`, `FogOfWar.cs`): the light's direction is stored once per frame (`trackedDir`) instead of recomputing sin/cos for every pixel.
