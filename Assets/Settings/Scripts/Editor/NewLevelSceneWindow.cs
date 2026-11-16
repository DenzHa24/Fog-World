using System.Collections.Generic;
using System.IO;
using FogWorld.Fog;
using FogWorld.Player;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace FogWorld.EditorTools
{
    /// <summary>
    /// Dev tool: Fog World > New Level Scene... makes a new gameplay scene ready for tilemap painting.
    ///
    /// It copies a template scene (FirstScene by default), so the player, camera, HUD, fog, room manager and
    /// parallax background keep all their wiring. Then it strips out the template's level: every room (with everything
    /// inside it: enemies, hazards, pickups, gates), every fog density zone, every tilemap, and any other solid level
    /// shapes. In their place it builds:
    ///  - Level/Grid with three tilemaps: Background Decor (behind), Ground (solid, Ground layer), Foreground Decor (in front)
    ///  - Room 1 with a spawn point standing on a small floating platform painted into the Ground tilemap
    ///  - the Room Manager pointed at Room 1, the player on the spawn point, and the starting weapons you pick
    ///
    /// Level geometry and collision come only from the Ground tilemap. The platform is the only thing painted for you;
    /// everything else is yours to paint. (Hardcoded rectangles belong in test scenes like GrappleTest, not here.)
    /// The new scene is opened with the Ground tilemap selected, so the Tile Palette paints onto it.
    /// </summary>
    public class NewLevelSceneWindow : EditorWindow
    {
        const string DefaultTemplatePath = "Assets/Scenes/FirstScene.unity";
        // The rooftop platform pieces FirstScene uses: left end, middle, right end.
        const string DefaultPlatformLeftPath = "Assets/Art/placeholder2/Assets_City_137.asset";
        const string DefaultPlatformMiddlePath = "Assets/Art/placeholder2/Assets_City_138.asset";
        const string DefaultPlatformRightPath = "Assets/Art/placeholder2/Assets_City_139.asset";
        static readonly string[] DefaultWeaponPaths = { "Assets/Data/Weapons/Pistol.asset", "Assets/Data/Weapons/GrapplingHook.asset" };

        // Rooms match the existing levels: 32 x 18 world units.
        static readonly Vector2 RoomSize = new Vector2(32f, 18f);

        // Starting platform, in tile cells: 5 wide, 1 thick, floating left of center in Room 1 with open air below.
        const int PlatformLeftCell = 6;
        const int PlatformWidth = 5;
        const int PlatformRow = 5;
        // The player's pivot sits this far above the surface it stands on (matches the existing levels' spawn points).
        const float SpawnHeightAboveSurface = 0.75f;
        const float CameraZ = -10f;

        // Tilemap draw order: decor behind characters, decor in front of the player's body (10), all under the fog (100).
        const int BackgroundOrder = -1;
        const int GroundOrder = 0;
        const int ForegroundOrder = 20;

        [SerializeField] SceneAsset template;
        [SerializeField] string sceneName = "NewLevel";
        [SerializeField] string folder = "Assets/Scenes";
        [SerializeField] TileBase platformLeft;
        [SerializeField] TileBase platformMiddle;
        [SerializeField] TileBase platformRight;
        [SerializeField] List<WeaponData> startingWeapons = new List<WeaponData>();
        [SerializeField] bool addToBuildSettings;

        SerializedObject serializedWindow;

        string ScenePath => $"{folder.TrimEnd('/')}/{sceneName}.unity";

        [MenuItem("Fog World/New Level Scene...")]
        static void Open() => GetWindow<NewLevelSceneWindow>(true, "New Level Scene");

        void OnEnable()
        {
            if (template == null) template = AssetDatabase.LoadAssetAtPath<SceneAsset>(DefaultTemplatePath);
            if (platformLeft == null) platformLeft = AssetDatabase.LoadAssetAtPath<TileBase>(DefaultPlatformLeftPath);
            if (platformMiddle == null) platformMiddle = AssetDatabase.LoadAssetAtPath<TileBase>(DefaultPlatformMiddlePath);
            if (platformRight == null) platformRight = AssetDatabase.LoadAssetAtPath<TileBase>(DefaultPlatformRightPath);
            if (startingWeapons.Count == 0)
            {
                foreach (var weaponPath in DefaultWeaponPaths)
                {
                    var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(weaponPath);
                    if (weapon != null) startingWeapons.Add(weapon);
                }
            }
            serializedWindow = new SerializedObject(this);
        }

        void OnGUI()
        {
            serializedWindow.Update();
            EditorGUILayout.HelpBox(
                "Copies the template's player, camera, HUD, fog and background, removes its level, and gives you " +
                "empty tilemaps with the player spawning on a small floating platform.", MessageType.Info);

            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(template)),
                new GUIContent("Template Scene", "Scene whose systems (player, camera, HUD, fog...) are copied. Its level is removed."));
            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(sceneName)), new GUIContent("Scene Name"));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(folder)), new GUIContent("Folder"));
                if (GUILayout.Button("...", GUILayout.Width(28))) PickFolder();
            }
            EditorGUILayout.LabelField("Starting Platform Tiles", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(platformLeft)), new GUIContent("Left End", "Empty = use the middle tile."));
            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(platformMiddle)), new GUIContent("Middle"));
            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(platformRight)), new GUIContent("Right End", "Empty = use the middle tile."));
            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(startingWeapons)), new GUIContent("Starting Weapons"), true);
            EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(addToBuildSettings)), new GUIContent("Add To Build Settings"));
            serializedWindow.ApplyModifiedProperties();

            EditorGUILayout.Space();
            string problem = Validate(template, ScenePath, platformMiddle);
            if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Warning);
            else EditorGUILayout.LabelField("Will create", ScenePath);

            using (new EditorGUI.DisabledScope(problem != null))
            {
                if (GUILayout.Button("Create Scene", GUILayout.Height(30)))
                {
                    // Opening the new scene replaces the current one, so offer to save it first (Cancel aborts).
                    if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                    string error = CreateLevelScene(template, ScenePath, new[] { platformLeft, platformMiddle, platformRight },
                                                    startingWeapons, addToBuildSettings);
                    if (error != null) EditorUtility.DisplayDialog("New Level Scene", error, "OK");
                    else Close();
                }
            }
        }

        void PickFolder()
        {
            string picked = EditorUtility.OpenFolderPanel("Folder for the new scene", folder, "");
            if (string.IsNullOrEmpty(picked)) return;
            // The panel returns an absolute path; scenes must live under this project's Assets folder.
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).Replace('\\', '/');
            picked = picked.Replace('\\', '/');
            if (picked.StartsWith(projectRoot + "/Assets")) folder = picked.Substring(projectRoot.Length + 1);
            else EditorUtility.DisplayDialog("New Level Scene", "Pick a folder inside this project's Assets folder.", "OK");
        }

        /// <summary>Returns why the scene can't be made, or null if it can.</summary>
        static string Validate(SceneAsset templateScene, string scenePath, TileBase platformMiddleTile)
        {
            if (templateScene == null) return "Pick a template scene.";
            if (platformMiddleTile == null) return "Pick a middle platform tile (the player needs something to spawn on).";
            string name = Path.GetFileNameWithoutExtension(scenePath);
            if (string.IsNullOrWhiteSpace(name)) return "Enter a scene name.";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "The scene name has characters that can't be in a file name.";
            string sceneFolder = Path.GetDirectoryName(scenePath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(sceneFolder) || !AssetDatabase.IsValidFolder(sceneFolder)) return $"Folder '{sceneFolder}' doesn't exist in the project.";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null) return $"{scenePath} already exists.";
            return null;
        }

        /// <summary>
        /// Builds the new level scene and leaves it open. Returns an error message, or null on success.
        /// <paramref name="platformTiles"/> is { left end, middle, right end }; a missing end falls back to the middle.
        /// Public so other dev scripts can call it without the window.
        /// </summary>
        public static string CreateLevelScene(SceneAsset templateScene, string scenePath, IList<TileBase> platformTiles,
                                              IList<WeaponData> weapons, bool addToBuild)
        {
            TileBase middle = platformTiles != null && platformTiles.Count > 1 ? platformTiles[1] : null;
            string problem = Validate(templateScene, scenePath, middle);
            if (problem != null) return problem;

            // Opening a scene unloads assets that no open scene uses, which would turn these references into nulls
            // (e.g. a weapon only the previous scene used). Remember them by path and load them again afterwards.
            var tilePaths = new List<string>();
            foreach (var tile in platformTiles) tilePaths.Add(tile != null ? AssetDatabase.GetAssetPath(tile) : null);
            var weaponPaths = new List<string>();
            if (weapons != null)
                foreach (var weapon in weapons)
                    if (weapon != null) weaponPaths.Add(AssetDatabase.GetAssetPath(weapon));

            // Copying the scene file (rather than rebuilding objects) keeps every reference between the systems intact.
            string templatePath = AssetDatabase.GetAssetPath(templateScene);
            if (!AssetDatabase.CopyAsset(templatePath, scenePath)) return $"Couldn't copy {templatePath} to {scenePath}.";
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            var tiles = tilePaths.ConvertAll(p => p != null ? AssetDatabase.LoadAssetAtPath<TileBase>(p) : null);
            middle = tiles[1];
            TileBase left = tiles[0] != null ? tiles[0] : middle;
            TileBase right = tiles.Count > 2 && tiles[2] != null ? tiles[2] : middle;
            weapons = weaponPaths.ConvertAll(AssetDatabase.LoadAssetAtPath<WeaponData>);

            Transform level = FindOrCreateRoot(scene, "Level");
            RemoveTemplateLevel(scene);

            Transform grid = FindOrCreateGrid(scene, level);
            CreateTilemap(grid, "Background Decor", BackgroundOrder, solid: false);
            Tilemap ground = CreateTilemap(grid, "Ground", GroundOrder, solid: true);
            CreateTilemap(grid, "Foreground Decor", ForegroundOrder, solid: false);

            Vector2 spawnPosition = PaintStartingPlatform(ground, left, middle, right);
            Room room = CreateRoom(level, "Room 1", RoomSize * 0.5f, spawnPosition);
            CreateFogZone(scene, room);

            var warnings = new List<string>();
            WireSystems(scene, room, weapons, warnings);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if (addToBuild) AddToBuildSettings(scenePath);

            // Select the Ground tilemap so the Tile Palette paints onto it, and frame Room 1.
            Selection.activeGameObject = ground.gameObject;
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.in2DMode = true;
                SceneView.lastActiveSceneView.Frame(new Bounds(room.transform.position, RoomSize), false);
            }

            foreach (var warning in warnings) Debug.LogWarning($"[Fog World] New Level Scene: {warning}");
            Debug.Log($"[Fog World] Created {scenePath}. Paint on Level/Grid/Ground (Window > 2D > Tile Palette).",
                      AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath));
            return null;
        }

        /// <summary>Removes everything that belongs to the template's level, keeping the shared systems.</summary>
        static void RemoveTemplateLevel(Scene scene)
        {
            // Rooms own their content (enemies, hazards, pickups, gates, lights), so removing a room removes all of it.
            foreach (var room in FindAll<Room>(scene)) DestroyImmediate(room.gameObject);
            foreach (var zone in FindAll<FogDensityZone>(scene)) DestroyImmediate(zone.gameObject);
            // Tilemaps are rebuilt from scratch so every new level starts with the same clean layers.
            foreach (var tilemap in FindAll<Tilemap>(scene)) DestroyImmediate(tilemap.gameObject);

            // Level collision comes only from the Ground tilemap, so remove any other solid shapes left on the Ground
            // layer (sprite walls, gates). Triggers such as the Kill Zone aren't geometry and are kept.
            int groundLayer = LayerMask.NameToLayer("Ground");
            foreach (var shape in FindAll<Collider2D>(scene))
                if (shape != null && !shape.isTrigger && shape.gameObject.layer == groundLayer)
                    DestroyImmediate(shape.gameObject);
        }

        static Tilemap CreateTilemap(Transform grid, string name, int sortingOrder, bool solid)
        {
            var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(grid, false);
            go.GetComponent<TilemapRenderer>().sortingOrder = sortingOrder;
            if (solid)
            {
                // The Ground layer is what the player stands on and what bullets and the grappling hook hit.
                int groundLayer = LayerMask.NameToLayer("Ground");
                if (groundLayer >= 0) go.layer = groundLayer;
                else Debug.LogWarning("[Fog World] New Level Scene: there's no 'Ground' layer; the Ground tilemap was left on Default.");
                go.AddComponent<TilemapCollider2D>();
            }
            return go.GetComponent<Tilemap>();
        }

        /// <summary>
        /// Paints the starting platform into the Ground tilemap and returns where the player should spawn on it
        /// (centered on the platform, standing on its top surface).
        /// </summary>
        static Vector2 PaintStartingPlatform(Tilemap ground, TileBase left, TileBase middle, TileBase right)
        {
            int lastCell = PlatformLeftCell + PlatformWidth - 1;
            for (int x = PlatformLeftCell; x <= lastCell; x++)
            {
                TileBase tile = x == PlatformLeftCell ? left : x == lastCell ? right : middle;
                ground.SetTile(new Vector3Int(x, PlatformRow, 0), tile);
            }

            // Work from the tilemap's real cell geometry so this stays right if the grid's cell size changes.
            Vector3 leftEdge = ground.CellToWorld(new Vector3Int(PlatformLeftCell, PlatformRow + 1, 0));
            Vector3 rightEdge = ground.CellToWorld(new Vector3Int(PlatformLeftCell + PlatformWidth, PlatformRow + 1, 0));
            float surfaceY = leftEdge.y; // Bottom of the row above the platform = the platform's top.
            return new Vector2((leftEdge.x + rightEdge.x) * 0.5f, surfaceY + SpawnHeightAboveSurface);
        }

        static Room CreateRoom(Transform level, string name, Vector2 center, Vector2 spawnPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(level, false);
            go.transform.position = center;

            var room = go.AddComponent<Room>();
            room.size = RoomSize;
            room.tutorialShadow = false;

            var spawn = new GameObject("Spawn Point").transform;
            spawn.SetParent(go.transform, false);
            spawn.position = spawnPosition;
            room.spawnPoint = spawn;
            return room;
        }

        static void CreateFogZone(Scene scene, Room room)
        {
            FogOfWar fog = FindFirst<FogOfWar>(scene);
            if (fog == null) return; // Template has no fog: nothing to set up.

            Transform zones = fog.transform.Find("Density Zones");
            if (zones == null)
            {
                zones = new GameObject("Density Zones").transform;
                zones.SetParent(fog.transform, false);
            }

            var zone = new GameObject($"Fog Zone - {room.name}").AddComponent<FogDensityZone>();
            zone.transform.SetParent(zones, false);
            zone.transform.position = room.transform.position;
            zone.size = room.size;
        }

        /// <summary>Points the kept systems at the new room: room list, player spawn and weapons, camera start.</summary>
        static void WireSystems(Scene scene, Room room, IList<WeaponData> weapons, List<string> warnings)
        {
            var manager = FindFirst<RoomManager>(scene);
            if (manager != null)
            {
                manager.rooms = new List<Room> { room };
                EditorUtility.SetDirty(manager);
            }
            else warnings.Add("the template has no RoomManager, so Room 1 isn't tracked (respawning and room prompts won't work).");

            var player = FindFirst<PlayerController>(scene);
            if (player != null)
            {
                player.transform.position = room.spawnPoint.position;

                var playerWeapons = player.GetComponent<PlayerWeapons>();
                if (playerWeapons != null && weapons != null)
                {
                    playerWeapons.startingWeapons = new List<WeaponData>();
                    foreach (var weapon in weapons)
                        if (weapon != null) playerWeapons.startingWeapons.Add(weapon);
                    EditorUtility.SetDirty(playerWeapons);

                    // Add the hook component up front (PlayerWeapons would add it at runtime anyway) so its settings show in the Inspector.
                    bool hasHook = playerWeapons.startingWeapons.Exists(w => w is GrapplingHookData);
                    if (hasHook && player.GetComponent<GrapplingHook>() == null) player.gameObject.AddComponent<GrapplingHook>();
                }
            }
            else warnings.Add("the template has no player.");

            var camera = FindFirst<RoomCamera>(scene);
            if (camera != null)
            {
                Vector2 center = room.transform.position;
                camera.transform.position = new Vector3(center.x, center.y, CameraZ);
                // These levels are built by painting tiles, often past the rooms, so let the camera follow onto them.
                camera.includePaintedTiles = true;
                EditorUtility.SetDirty(camera);
            }
        }

        static void AddToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == scenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // --- Scene search helpers (scoped to one scene, including inactive objects) ---

        static List<T> FindAll<T>(Scene scene) where T : Component
        {
            var found = new List<T>();
            foreach (var root in scene.GetRootGameObjects()) found.AddRange(root.GetComponentsInChildren<T>(true));
            return found;
        }

        static T FindFirst<T>(Scene scene) where T : Component
        {
            var all = FindAll<T>(scene);
            return all.Count > 0 ? all[0] : null;
        }

        static Transform FindOrCreateRoot(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == name) return root.transform;
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go.transform;
        }

        /// <summary>The template's tilemap Grid (kept for its cell size), or a new one under Level.</summary>
        static Transform FindOrCreateGrid(Scene scene, Transform level)
        {
            var grid = FindFirst<Grid>(scene);
            if (grid != null) return grid.transform;
            var go = new GameObject("Grid", typeof(Grid));
            go.transform.SetParent(level, false);
            return go.transform;
        }
    }
}
