using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Fog;
using FogWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

namespace FogWorld.EditorTools
{
    /// <summary>
    /// Adds "Room 6 - Rooftops" after the tutorial's last room, built entirely from the CITY tileset
    /// (Assets/Art/tilemaps/Assets_City_N tiles) instead of placeholder rectangles.
    ///
    /// Works on the currently open FirstScene and does NOT touch rooms 1-5, apart from:
    ///   - a door in Room 5's right wall (a small tilemap that opens when Room 5 is cleared),
    ///   - Room 5's cleared prompt, which now points at the new room.
    /// It also widens the fog area and kill zone and adds the room to the Room Manager.
    ///
    /// Everything is undoable (Ctrl+Z). Running it again rebuilds Room 6 from scratch.
    /// The scene is NOT saved automatically: press Ctrl+S once you're happy with it.
    /// </summary>
    public static class Room6Builder
    {
        const int RoomWidth = 32, RoomHeight = 18;
        const int RoomIndex = 5;                       // 0-based: this is the 6th room.
        const int Ox = RoomIndex * RoomWidth;          // World x of the room's left edge (160).
        const int GroundLayer = 6;

        const string RoomName = "Room 6 - Rooftops";
        const string DecorName = "Decor - Room 6";
        const string HazardName = "Water - Room 6";
        const string DoorName = "Door to Room 6 (opens when Room 5 is cleared)";
        const string FogZoneName = "Fog Zone - Room 6 - Rooftops";
        const string TileDir = "Assets/Art/tilemaps";
        const string DummyPrefabPath = "Assets/Prefabs/Target Dummy.prefab";

        // ---- CITY tileset ids (Assets_City_N). The sheet is 17 x 14 tiles of 16 px. ----
        static readonly int[] FloorTop = { 46, 47, 48 };   // cracked brick floor with a slab on top (same as rooms 1-5)
        const int Brick = 122;                             // solid brick fill (under the floor, walls, ceiling)
        // 3x3 framed brick block, used for the tower: [row][col], row 0 = top.
        static readonly int[,] BrickBlock = { { 0, 1, 2 }, { 15, 16, 17 }, { 30, 31, 32 } };
        const int PillarBody = 155, PillarCap = 169;       // striped pillar, like the one in Room 3
        const int SmallCrate = 35;
        static readonly int[,] BigCrate = { { 33, 34 }, { 49, 50 } };
        const int LedgeLeft = 137, LedgeMid = 138, LedgeRight = 139;  // hazard-striped ledge
        static readonly int[] Girder = { 177, 178 };       // thin steel girder bar
        static readonly int[] Water = { 104, 105, 106, 107 };  // wavy water (hurts)
        // Decoration (no collision, drawn behind the level).
        static readonly int[,] Lamp = { { 3, 4 }, { 18, 19 } };
        static readonly int[,] Window = { { 63, 64 }, { 79, 80 }, { 95, 96 } };
        static readonly int[,] Bush = { { 119, 120, 121 }, { 134, 135, 136 } };
        static readonly int[,] Bench = { { 131, 132, 133 }, { 147, 148, 149 } };

        static Tilemap ground, decor, water, door;
        static readonly Dictionary<int, TileBase> tileCache = new Dictionary<int, TileBase>();

        [MenuItem("Fog World/Build Room 6 (Rooftops)")]
        static void BuildFromMenu()
        {
            var existing = GameObject.Find(RoomName);
            if (existing != null && !EditorUtility.DisplayDialog("Rebuild Room 6?",
                    "Room 6 already exists. Rebuild it from scratch? Hand edits to Room 6 will be lost (Ctrl+Z still works).",
                    "Rebuild", "Cancel"))
                return;
            Build();
        }

        public static void Build()
        {
            tileCache.Clear();
            var manager = Object.FindAnyObjectByType<RoomManager>();
            var fog = Object.FindAnyObjectByType<FogOfWar>();
            ground = FindTilemap("Ground");
            if (manager == null || ground == null)
            {
                EditorUtility.DisplayDialog("Room 6", "Open FirstScene first (couldn't find the Room Manager or the Ground tilemap).", "OK");
                return;
            }
            var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            if (dummyPrefab == null) { Debug.LogError($"[Fog World] Missing {DummyPrefabPath}."); return; }
            if (Tile(Brick) == null) return; // Tileset missing; Tile() already logged which file.

            Undo.SetCurrentGroupName("Build Room 6");
            int undoGroup = Undo.GetCurrentGroup();

            Room room5 = manager.rooms.Count > 0 ? manager.rooms[manager.rooms.Count - 1] : null;
            if (room5 != null && room5.name == RoomName) room5 = manager.rooms.Count > 1 ? manager.rooms[manager.rooms.Count - 2] : null;

            RemovePrevious(manager, room5);

            Transform grid = ground.transform.parent;
            Transform levelRoot = grid.parent;
            decor = NewTilemap(DecorName, grid, -1, new Color(0.6f, 0.62f, 0.68f), collider: false, trigger: false, layer: 0);
            water = NewTilemap(HazardName, grid, 1, new Color(0.75f, 0.8f, 0.9f), collider: true, trigger: true, layer: 0);
            water.gameObject.AddComponent<Hazard>();
            door = NewTilemap(DoorName, grid, 0, ground.color, collider: true, trigger: false, layer: GroundLayer);

            Undo.RegisterCompleteObjectUndo(ground, "Build Room 6");
            BuildShell();
            BuildDoor();
            BuildLayout();
            BuildDecor();

            // ---- Room object ----
            var roomGo = new GameObject(RoomName);
            Undo.RegisterCreatedObjectUndo(roomGo, "Build Room 6");
            roomGo.transform.SetParent(levelRoot);
            roomGo.transform.position = new Vector3(Ox + RoomWidth * 0.5f, RoomHeight * 0.5f, 0f);
            var room = roomGo.AddComponent<Room>();
            room.size = new Vector2(RoomWidth, RoomHeight);
            room.prompt = "BONUS ROOM: Rooftops. Use everything you've learned.\n" +
                          "Dash over the water, recoil-jump the tower and destroy every target.";
            room.clearedPrompt = "Rooftops cleared! You've mastered the basics.";
            room.clearedMessage = "ROOFTOPS CLEARED";

            var spawn = new GameObject("Spawn Point").transform;
            spawn.SetParent(roomGo.transform);
            spawn.position = new Vector3(Ox + 3.5f, 2.75f, 0f);
            room.spawnPoint = spawn;

            // Targets: on the girder bridge, the tower, both ledges and the floor.
            room.enemies.Add(Dummy(room, dummyPrefab, 14, 9));
            room.enemies.Add(Dummy(room, dummyPrefab, 20, 7));
            room.enemies.Add(Dummy(room, dummyPrefab, 25, 7));
            room.enemies.Add(Dummy(room, dummyPrefab, 29, 11));
            room.enemies.Add(Dummy(room, dummyPrefab, 23, 2));

            // A lamp by the entrance keeps the start readable, like Room 1.
            FogLightAt(room, new Vector2(Ox + 3f, 7f), 6f);

            // ---- Hook into the rest of the level ----
            Undo.RecordObject(manager, "Build Room 6");
            manager.rooms.Add(room);

            if (room5 != null)
            {
                Undo.RecordObject(room5, "Build Room 6");
                room5.openOnClear.Add(door.gameObject);
                room5.clearedPrompt = "Tutorial complete! A door opened to the right: try the bonus room.";
            }
            else Debug.LogWarning("[Fog World] Couldn't find Room 5; the door to Room 6 won't open by itself. Add it to Room 5's Open On Clear.");

            if (fog != null)
            {
                Undo.RecordObject(fog, "Build Room 6");
                fog.worldSize = new Vector2(Mathf.Max(fog.worldSize.x, Ox + RoomWidth - fog.worldOrigin.x), fog.worldSize.y);
                var zones = fog.transform.Find("Density Zones") ?? fog.transform;
                var zoneGo = new GameObject(FogZoneName);
                Undo.RegisterCreatedObjectUndo(zoneGo, "Build Room 6");
                zoneGo.transform.SetParent(zones, false);
                zoneGo.transform.position = roomGo.transform.position;
                var zone = zoneGo.AddComponent<FogDensityZone>();
                zone.size = room.size;
                zone.weight = 1f;
            }

            var killZone = Object.FindAnyObjectByType<KillZone>();
            if (killZone != null && killZone.TryGetComponent(out BoxCollider2D killCollider))
            {
                Undo.RecordObject(killZone.transform, "Build Room 6");
                Undo.RecordObject(killCollider, "Build Room 6");
                int totalWidth = Ox + RoomWidth;
                killZone.transform.position = new Vector3(totalWidth * 0.5f, killZone.transform.position.y, 0f);
                killCollider.size = new Vector2(totalWidth + 20f, killCollider.size.y);
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(ground.gameObject.scene);
            Selection.activeGameObject = roomGo;
            SceneView.lastActiveSceneView?.Frame(new Bounds(roomGo.transform.position, new Vector3(RoomWidth, RoomHeight, 1f)), false);
            Debug.Log("[Fog World] Room 6 - Rooftops built. Press Ctrl+S to save the scene.");
        }

        // ---------------------------------------------------------------- Layout

        /// <summary>Floor, ceiling and the new right-hand wall of the level.</summary>
        static void BuildShell()
        {
            var rng = new System.Random(6); // Fixed seed: the same floor every rebuild.
            for (int lx = 0; lx < RoomWidth; lx++)
            {
                Set(ground, lx, 0, Brick);
                Set(ground, lx, 1, FloorTop[rng.Next(FloorTop.Length)]);
                Set(ground, lx, RoomHeight - 1, Brick);
            }
            for (int y = 0; y < RoomHeight; y++) Set(ground, RoomWidth - 1, y, Brick);
        }

        /// <summary>Opens a 4-tall gap in the old right wall (x = 159) and plugs it with a door tilemap.</summary>
        static void BuildDoor()
        {
            for (int y = 2; y <= 5; y++)
            {
                ground.SetTile(new Vector3Int(Ox - 1, y, 0), null);
                door.SetTile(new Vector3Int(Ox - 1, y, 0), Tile(y == 5 ? PillarCap : PillarBody));
            }
        }

        static void BuildLayout()
        {
            // Crates near the start: small crate, then a big one to jump from.
            Set(ground, 6, 2, SmallCrate);
            Stamp(ground, 4, 3, BigCrate);              // occupies x 4-5, y 2-3

            // Water pit x 8-16: the floor top becomes water (hurts, like spikes). Brick stays underneath.
            for (int lx = 8; lx <= 16; lx++)
            {
                ground.SetTile(Cell(lx, 1), null);
                Set(water, lx, 1, Water[lx % Water.Length]);
            }
            // Striped pillar in the middle of the pit (stand on it, or dash straight over).
            Set(ground, 12, 1, PillarBody);
            Set(ground, 12, 2, PillarBody);
            Set(ground, 12, 3, PillarCap);

            // Girder bridge high above the pit, holding a target.
            for (int lx = 12; lx <= 15; lx++) Set(ground, lx, 8, Girder[lx % 2]);

            // Brick tower x 18-21, five tiles tall: recoil-jump over it (jump, then shoot down).
            for (int lx = 18; lx <= 21; lx++)
                for (int y = 2; y <= 6; y++)
                {
                    int row = y == 6 ? 0 : y == 2 ? 2 : 1;
                    int col = lx == 18 ? 0 : lx == 21 ? 2 : 1;
                    Set(ground, lx, y, BrickBlock[row, col]);
                }

            // Hazard-striped ledges climbing toward the right wall.
            Ledge(24, 26, 6);
            Ledge(27, 30, 10);
        }

        static void BuildDecor()
        {
            Stamp(decor, 2, 7, Lamp);       // lamp-lit brick by the entrance
            Stamp(decor, 0, 3, Bush);       // planter right inside the door
            Stamp(decor, 8, 11, Window);
            Stamp(decor, 22, 12, Window);
            Stamp(decor, 27, 3, Bench);
        }

        static void Ledge(int fromLx, int toLx, int y)
        {
            for (int lx = fromLx; lx <= toLx; lx++)
                Set(ground, lx, y, lx == fromLx ? LedgeLeft : lx == toLx ? LedgeRight : LedgeMid);
        }

        // ---------------------------------------------------------------- Cleanup for rebuilds

        static void RemovePrevious(RoomManager manager, Room room5)
        {
            foreach (var name in new[] { RoomName, DecorName, HazardName, DoorName, FogZoneName })
            {
                var go = GameObject.Find(name);
                if (go != null) Undo.DestroyObjectImmediate(go);
            }

            Undo.RecordObject(manager, "Build Room 6");
            manager.rooms.RemoveAll(r => r == null);
            if (room5 != null)
            {
                Undo.RecordObject(room5, "Build Room 6");
                room5.openOnClear.RemoveAll(g => g == null);
            }

            // Clear the room's area on the Ground tilemap (but not the old wall at x = 159; BuildDoor handles that).
            Undo.RegisterCompleteObjectUndo(ground, "Build Room 6");
            for (int lx = 0; lx < RoomWidth; lx++)
                for (int y = 0; y < RoomHeight; y++)
                    ground.SetTile(Cell(lx, y), null);
        }

        // ---------------------------------------------------------------- Helpers

        static Vector3Int Cell(int lx, int y) => new Vector3Int(Ox + lx, y, 0);

        static void Set(Tilemap map, int lx, int y, int tileId) => map.SetTile(Cell(lx, y), Tile(tileId));

        /// <summary>Paints a block of tiles. Rows are listed top first; (lx, topY) is the top-left cell.</summary>
        static void Stamp(Tilemap map, int lx, int topY, int[,] ids)
        {
            for (int row = 0; row < ids.GetLength(0); row++)
                for (int col = 0; col < ids.GetLength(1); col++)
                    Set(map, lx + col, topY - row, ids[row, col]);
        }

        static TileBase Tile(int id)
        {
            if (tileCache.TryGetValue(id, out var cached)) return cached;
            string path = $"{TileDir}/Assets_City_{id}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<TileBase>(path);
            if (tile == null) Debug.LogError($"[Fog World] Missing tile {path}.");
            tileCache[id] = tile;
            return tile;
        }

        static Tilemap FindTilemap(string name)
        {
#pragma warning disable CS0618 // The sort-mode overload is deprecated in Unity 6.6 but works in every Unity 6 version.
            foreach (var map in Object.FindObjectsByType<Tilemap>(FindObjectsInactive.Include, FindObjectsSortMode.None))
#pragma warning restore CS0618
                if (map.name == name) return map;
            return null;
        }

        static Tilemap NewTilemap(string name, Transform grid, int sortingOrder, Color color, bool collider, bool trigger, int layer)
        {
            var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            Undo.RegisterCreatedObjectUndo(go, "Build Room 6");
            go.transform.SetParent(grid, false);
            go.layer = layer;
            var map = go.GetComponent<Tilemap>();
            map.color = color;
            go.GetComponent<TilemapRenderer>().sortingOrder = sortingOrder;
            if (collider) go.AddComponent<TilemapCollider2D>().isTrigger = trigger;
            return map;
        }

        static Health Dummy(Room room, GameObject prefab, int lx, int footY)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, "Build Room 6");
            go.transform.SetParent(room.transform);
            go.transform.position = new Vector3(Ox + lx + 0.5f, footY + 0.8f, 0f);
            return go.GetComponent<Health>();
        }

        static void FogLightAt(Room room, Vector2 position, float radius)
        {
            var go = new GameObject("Fog Light");
            Undo.RegisterCreatedObjectUndo(go, "Build Room 6");
            go.transform.SetParent(room.transform);
            go.transform.position = position;
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = new Color(1f, 0.85f, 0.6f);
            light.intensity = 0.3f;
            light.pointLightInnerRadius = 0f;
            light.pointLightOuterRadius = radius;
            go.AddComponent<FogLight>().radius = radius;
        }
    }
}
