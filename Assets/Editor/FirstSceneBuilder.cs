using System;
using System.Collections.Generic;
using System.IO;
using FogWorld.Core;
using FogWorld.Fog;
using FogWorld.Player;
using FogWorld.UI;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace FogWorld.EditorTools
{
    /// <summary>
    /// Generates the tutorial in Assets/FirstScene.unity with placeholder sprites:
    /// player, pistol + shotgun, five rooms (movement, pistol + fog, recoil, shotgun dash, fog combat).
    ///
    /// Running it again REBUILDS the scene and the Player / Target Dummy prefabs from scratch, so once
    /// you start hand-editing the scene, edit it directly instead of re-running this.
    /// Placeholder sprites, the ground tile and weapon assets are only created if missing, so tuning them is safe.
    /// </summary>
    public static class FirstSceneBuilder
    {
        const string ScenePath = "Assets/FirstScene.unity";
        const string ArtDir = "Assets/Art/Placeholder";
        const string WeaponDir = "Assets/Data/Weapons";
        const string PrefabDir = "Assets/Prefabs";

        const int GroundLayer = 6, PlayerLayer = 7, EnemyLayer = 8;
        const int RoomWidth = 32, RoomHeight = 18, RoomCount = 5;

        static Sprite square, circle, spike;
        static Tilemap ground;
        static GameObject dummyPrefab;
        static Transform levelRoot;
        static Transform player;
        static Transform fogZones;

        [MenuItem("Fog World/Rebuild FirstScene Tutorial")]
        static void BuildFromMenu()
        {
            if (EditorUtility.DisplayDialog("Rebuild FirstScene?",
                    "This regenerates Assets/FirstScene.unity and the Player / Target Dummy prefabs from scratch. Hand edits to them will be lost.",
                    "Rebuild", "Cancel"))
                Build();
        }

        public static void Build()
        {
            EnsureLayers();
            EnsureFolder(ArtDir);
            EnsureFolder(WeaponDir);
            EnsureFolder(PrefabDir);

            square = MakeSprite("Square", 32, 32, (x, y, s) => 1f, FilterMode.Point);
            circle = MakeSprite("Circle", 128, 128, (x, y, s) =>
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * s * 0.5f);
                return Mathf.Clamp01(s * 0.5f - d + 0.5f);
            }, FilterMode.Bilinear);
            spike = MakeSprite("Spike", 32, 32, (x, y, s) =>
            {
                float halfWidth = (1f - (y + 0.5f) / s) * s * 0.5f;
                return Mathf.Abs(x + 0.5f - s * 0.5f) <= halfWidth ? 1f : 0f;
            }, FilterMode.Bilinear);

            var tile = LoadOrCreate($"{ArtDir}/GroundTile.asset", () =>
            {
                var t = ScriptableObject.CreateInstance<Tile>();
                t.sprite = square;
                t.colliderType = Tile.ColliderType.Grid;
                return t;
            });
            var pistol = LoadOrCreate($"{WeaponDir}/Pistol.asset", CreatePistol);
            var shotgun = LoadOrCreate($"{WeaponDir}/Shotgun.asset", CreateShotgun);
            var tracerMaterial = LoadOrCreate($"{ArtDir}/Tracer.mat", () =>
                new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default")));
            var noFriction = LoadOrCreate($"{ArtDir}/PlayerNoFriction.physicsMaterial2D", () =>
                new PhysicsMaterial2D("PlayerNoFriction") { friction = 0f, bounciness = 0f });

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera cam = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (cam == null && root.TryGetComponent(out Camera c)) cam = c;
                else UnityEngine.Object.DestroyImmediate(root);
            }
            if (cam == null) cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
            SetupCamera(cam);

            var light = new GameObject("Global Light 2D").AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;

            levelRoot = new GameObject("Level").transform;
            BuildGround(tile);
            dummyPrefab = BuildDummyPrefab();

            player = BuildPlayer(pistol, tracerMaterial, noFriction).transform;
            BuildFog(cam);
            var rooms = BuildRooms(shotgun);

            var manager = new GameObject("Room Manager").AddComponent<RoomManager>();
            manager.player = player;
            manager.rooms = rooms;

            var killZone = new GameObject("Kill Zone", typeof(BoxCollider2D), typeof(KillZone));
            killZone.transform.SetParent(levelRoot);
            killZone.transform.position = new Vector3(RoomWidth * RoomCount * 0.5f, -4f, 0f);
            var killCollider = killZone.GetComponent<BoxCollider2D>();
            killCollider.isTrigger = true;
            killCollider.size = new Vector2(RoomWidth * RoomCount + 20f, 2f);

            BuildCanvas();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[Fog World] FirstScene tutorial built.");
        }

        // ---------------------------------------------------------------- Level layout

        static List<Room> BuildRooms(WeaponData shotgun)
        {
            var rooms = new List<Room>();

            // Room 1: movement. Fogged like everywhere else, but lit so it starts clear.
            var r = MakeRoom(0, "1 - Movement", 1f,
                "Move with A / D (or the arrow keys). Jump with SPACE or W, hold it to jump higher.\nHead right.");
            Fill(8, 2, 2, 1);
            Fill(14, 2, 3, 2);
            Fill(20, 2, 5, 3);
            FogLightAt(r, new Vector2(5f, 7f), 9f);
            FogLightAt(r, new Vector2(16f, 7f), 9f);
            FogLightAt(r, new Vector2(26f, 7f), 9f);
            rooms.Add(r);

            // Room 2: pistol, fog, targets, gate.
            int ox = RoomWidth;
            r = MakeRoom(1, "2 - Pistol", 1f,
                "Aim with the MOUSE and LEFT CLICK to fire your pistol. Shots clear the fog.\nDestroy every target to open the gate. Ammo reloads while you're on the ground.");
            r.clearedPrompt = "Gate open! Keep going right.";
            r.clearedMessage = "ROOM CLEARED";
            Fill(ox + 21, 6, 5, 1);
            r.enemies.Add(Dummy(r, ox + 11, 2));
            r.enemies.Add(Dummy(r, ox + 17, 2));
            r.enemies.Add(Dummy(r, ox + 23, 7));
            r.openOnClear.Add(Gate(r, ox + 30, 2, 2, 15));
            rooms.Add(r);

            // Room 3: recoil climb, then spikes.
            ox = RoomWidth * 2;
            r = MakeRoom(2, "3 - Recoil", 0.6f,
                "Recoil pushes you AWAY from where you shoot, and it's much stronger in the air.\nJump, then shoot DOWN to boost over the wall. Watch out for spikes!");
            Fill(ox + 12, 2, 4, 5);
            Spikes(r, ox + 20, 2, 6);
            rooms.Add(r);

            // Room 4: shotgun pickup, spike pit that needs a dash.
            ox = RoomWidth * 3;
            r = MakeRoom(3, "4 - Shotgun", 0.6f, "Grab the SHOTGUN.");
            Pickup(r, shotgun, new Vector2(ox + 6f, 3.2f),
                "SHOTGUN: wide spread and a huge kick that works like a DASH. Jump, then fire it behind you to dash over the spikes.\n" +
                "Hold RIGHT CLICK for the weapon wheel (time slows). Keys 1 / 2 or the scroll wheel also switch.");
            Spikes(r, ox + 10, 2, 12);
            rooms.Add(r);

            // Room 5: heavy fog, targets everywhere.
            ox = RoomWidth * 4;
            r = MakeRoom(4, "5 - Into The Fog", 1.5f,
                "The fog is thick here: you can only see what you shoot.\nFind and destroy every target.");
            r.clearedPrompt = "Tutorial complete! Keep practicing as long as you like.";
            r.clearedMessage = "TUTORIAL COMPLETE";
            Fill(ox + 10, 5, 5, 1);
            Fill(ox + 17, 9, 5, 1);
            Fill(ox + 24, 6, 4, 1);
            r.enemies.Add(Dummy(r, ox + 7, 2));
            r.enemies.Add(Dummy(r, ox + 12, 6));
            r.enemies.Add(Dummy(r, ox + 19, 10));
            r.enemies.Add(Dummy(r, ox + 25, 7));
            r.enemies.Add(Dummy(r, ox + 29, 2));
            rooms.Add(r);

            // Start in room 1.
            player.position = rooms[0].spawnPoint.position;
            return rooms;
        }

        static void BuildGround(Tile tile)
        {
            var grid = new GameObject("Grid", typeof(Grid));
            grid.transform.SetParent(levelRoot);

            // Plain TilemapCollider2D: a CompositeCollider2D merged from it came out empty at runtime
            // in Unity 6.6. The player's rounded collider edges keep it from snagging on tile seams.
            var go = new GameObject("Ground", typeof(Tilemap), typeof(TilemapRenderer), typeof(TilemapCollider2D));
            go.transform.SetParent(grid.transform);
            go.layer = GroundLayer;

            ground = go.GetComponent<Tilemap>();
            ground.color = new Color(0.42f, 0.45f, 0.5f);
            go.GetComponent<TilemapRenderer>().sortingOrder = 0;

            groundTile = tile;
            int totalWidth = RoomWidth * RoomCount;
            Fill(0, 0, totalWidth, 2);                  // floor
            Fill(0, RoomHeight - 1, totalWidth, 1);     // ceiling
            Fill(0, 0, 1, RoomHeight);                  // left wall
            Fill(totalWidth - 1, 0, 1, RoomHeight);     // right wall
        }

        static Tile groundTile;

        static void Fill(int x, int y, int w, int h)
        {
            for (int ix = x; ix < x + w; ix++)
                for (int iy = y; iy < y + h; iy++)
                    ground.SetTile(new Vector3Int(ix, iy, 0), groundTile);
        }

        static Room MakeRoom(int index, string name, float fogWeight, string prompt)
        {
            var go = new GameObject("Room " + name);
            go.transform.SetParent(levelRoot);
            go.transform.position = new Vector3(index * RoomWidth + RoomWidth * 0.5f, RoomHeight * 0.5f, 0f);

            var room = go.AddComponent<Room>();
            room.size = new Vector2(RoomWidth, RoomHeight);
            room.prompt = prompt;

            var spawn = new GameObject("Spawn Point").transform;
            spawn.SetParent(go.transform);
            spawn.position = new Vector3(index * RoomWidth + 3.5f, 2.75f, 0f);
            room.spawnPoint = spawn;

            // Fog density is a separate zone (not part of the room) that happens to match the room's area.
            FogZone("Room " + name, go.transform.position, room.size, fogWeight);
            return room;
        }

        // ---------------------------------------------------------------- Fog

        static void BuildFog(Camera cam)
        {
            var fogGo = new GameObject("Fog");
            var fog = fogGo.AddComponent<FogOfWar>();
            fog.worldOrigin = Vector2.zero;
            fog.worldSize = new Vector2(RoomWidth * RoomCount, RoomHeight);
            fog.chunkSize = new Vector2(16f, 9f);
            fog.viewCamera = cam;
            fog.player = player;
            fog.sortingOrder = 100;
            fog.pixelSize = 1f;
            fog.ditherEdge = 2f;
            fog.fogMaterial = LoadOrCreate($"{ArtDir}/FogUnlit.mat", () =>
                new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default")));

            fogZones = new GameObject("Density Zones").transform;
            fogZones.SetParent(fogGo.transform, false);
        }

        static FogDensityZone FogZone(string name, Vector2 center, Vector2 size, float weight)
        {
            var go = new GameObject("Fog Zone - " + name);
            go.transform.SetParent(fogZones, false);
            go.transform.position = center;
            var zone = go.AddComponent<FogDensityZone>();
            zone.size = size;
            zone.weight = weight;
            return zone;
        }

        // A lamp that keeps fog clear around it, with a matching 2D point light.
        static FogLight FogLightAt(Room room, Vector2 position, float radius)
        {
            var go = new GameObject("Fog Light");
            go.transform.SetParent(room.transform);
            go.transform.position = position;
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = new Color(1f, 0.85f, 0.6f);
            light.intensity = 0.3f;
            light.pointLightInnerRadius = 0f;
            light.pointLightOuterRadius = radius;
            var fogLight = go.AddComponent<FogLight>();
            fogLight.radius = radius;
            return fogLight;
        }

        static Health Dummy(Room room, int tileX, int footY)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
            go.transform.SetParent(room.transform);
            go.transform.position = new Vector3(tileX + 0.5f, footY + 0.8f, 0f);
            return go.GetComponent<Health>();
        }

        static GameObject Gate(Room room, int x, int y, int w, int h)
        {
            var go = new GameObject("Gate (opens on clear)", typeof(SpriteRenderer), typeof(BoxCollider2D));
            go.transform.SetParent(room.transform);
            go.layer = GroundLayer;
            go.transform.position = new Vector3(x + w * 0.5f, y + h * 0.5f, 0f);
            go.transform.localScale = new Vector3(w, h, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = square;
            sr.color = new Color(0.3f, 0.55f, 0.6f);
            sr.sortingOrder = 1;
            // Colliders added before the sprite auto-size to zero, so size them explicitly.
            go.GetComponent<BoxCollider2D>().size = Vector2.one;
            return go;
        }

        static void Spikes(Room room, int x, int y, int w)
        {
            var go = new GameObject($"Spikes ({w})", typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(Hazard));
            go.transform.SetParent(room.transform);
            go.transform.position = new Vector3(x + w * 0.5f, y + 0.5f, 0f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = spike;
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.size = new Vector2(w, 1f);
            sr.color = new Color(0.85f, 0.85f, 0.9f);
            sr.sortingOrder = 2;
            var col = go.GetComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(w - 0.2f, 0.5f);
            col.offset = new Vector2(0f, -0.2f);
        }

        static void Pickup(Room room, WeaponData weapon, Vector2 position, string message)
        {
            var go = new GameObject(weapon.displayName + " Pickup", typeof(CircleCollider2D), typeof(WeaponPickup));
            go.transform.SetParent(room.transform);
            go.transform.position = position;
            var col = go.GetComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.75f;
            var pickup = go.GetComponent<WeaponPickup>();
            pickup.weapon = weapon;
            pickup.pickupMessage = message;

            var glowColor = weapon.color;
            glowColor.a = 0.3f;
            Visual(go.transform, "Glow", circle, glowColor, Vector2.zero, new Vector2(1.4f, 1.4f), 3);
            Visual(go.transform, "Gun", square, weapon.color, Vector2.zero, weapon.gunSize * 1.3f, 4);
        }

        // ---------------------------------------------------------------- Player and prefabs

        static GameObject BuildPlayer(WeaponData pistol, Material tracerMaterial, PhysicsMaterial2D noFriction)
        {
            var go = new GameObject("Player");
            go.layer = PlayerLayer;

            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 3.2f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            var col = go.AddComponent<BoxCollider2D>();
            // 0.8 x 1.4 overall; the edge radius rounds the corners so it slides over tile seams.
            col.size = new Vector2(0.7f, 1.3f);
            col.edgeRadius = 0.05f;
            col.sharedMaterial = noFriction;

            go.AddComponent<PlayerInputReader>();
            var controller = go.AddComponent<PlayerController>();
            controller.groundMask = (1 << GroundLayer) | (1 << EnemyLayer);

            var health = go.AddComponent<Health>();
            health.maxHealth = 5;
            health.invulnerabilityTime = 1f;
            go.AddComponent<PlayerLife>();

            var body = Visual(go.transform, "Body", square, new Color(0.35f, 0.6f, 1f), Vector2.zero, new Vector2(0.8f, 1.4f), 10);
            var flash = go.AddComponent<DamageFlash>();
            flash.target = body;
            flash.blinkWhileInvulnerable = true;

            var pivot = new GameObject("Gun Pivot").transform;
            pivot.SetParent(go.transform, false);
            pivot.localPosition = new Vector3(0f, 0.15f, 0f);
            var gun = Visual(pivot, "Gun", square, pistol.color, new Vector2(0.45f, 0f), pistol.gunSize, 11);

            var weapons = go.AddComponent<PlayerWeapons>();
            weapons.startingWeapons = new List<WeaponData> { pistol };
            weapons.hitMask = (1 << GroundLayer) | (1 << EnemyLayer);
            weapons.gunPivot = pivot;
            weapons.gunRenderer = gun;
            weapons.tracerMaterial = tracerMaterial;

            PrefabUtility.SaveAsPrefabAssetAndConnect(go, $"{PrefabDir}/Player.prefab", InteractionMode.AutomatedAction);
            return go;
        }

        static GameObject BuildDummyPrefab()
        {
            var go = new GameObject("Target Dummy", typeof(SpriteRenderer), typeof(BoxCollider2D));
            go.layer = EnemyLayer;
            go.transform.localScale = new Vector3(0.9f, 1.6f, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = square;
            sr.color = new Color(0.95f, 0.55f, 0.2f);
            sr.sortingOrder = 5;
            go.GetComponent<BoxCollider2D>().size = Vector2.one;
            var health = go.AddComponent<Health>();
            health.maxHealth = 3;
            go.AddComponent<DamageFlash>();
            go.AddComponent<TargetDummy>();

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/Target Dummy.prefab");
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        static SpriteRenderer Visual(Transform parent, string name, Sprite sprite, Color color, Vector2 localPos, Vector2 scale, int order)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(scale.x, scale.y, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }

        // ---------------------------------------------------------------- Camera and UI

        static void SetupCamera(Camera cam)
        {
            cam.gameObject.name = "Main Camera";
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.orthographicSize = RoomHeight * 0.5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.17f, 0.2f);
            cam.transform.position = new Vector3(RoomWidth * 0.5f, RoomHeight * 0.5f, -10f);
            if (!cam.TryGetComponent(out RoomCamera _)) cam.gameObject.AddComponent<RoomCamera>();
        }

        static void BuildCanvas()
        {
            var go = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler));
            go.layer = 5; // UI
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            go.AddComponent<HUD>().squareSprite = square;
            go.AddComponent<WeaponWheel>().circleSprite = circle;
        }

        // ---------------------------------------------------------------- Assets

        static WeaponData CreatePistol()
        {
            var w = ScriptableObject.CreateInstance<WeaponData>();
            w.displayName = "Pistol";
            w.color = new Color(1f, 0.85f, 0.3f);
            w.magazineSize = 6;
            w.reloadTime = 1f;
            w.reloadOneAtATime = false;
            w.fireCooldown = 0.2f;
            w.pellets = 1;
            w.spreadJitter = 1f;
            w.projectile = LoadOrCreate($"{WeaponDir}/Pistol Bullet.asset", CreatePistolBullet);
            w.recoilStrength = 7f;
            w.cancelOpposingVelocity = false;
            w.gunSize = new Vector2(0.6f, 0.16f);
            return w;
        }

        static WeaponData CreateShotgun()
        {
            var w = ScriptableObject.CreateInstance<WeaponData>();
            w.displayName = "Shotgun";
            w.color = new Color(1f, 0.45f, 0.2f);
            w.magazineSize = 2;
            w.reloadTime = 0.55f;
            w.reloadOneAtATime = true;
            w.fireCooldown = 0.35f;
            w.pellets = 7;
            w.spreadAngle = 28f;
            w.spreadJitter = 3f;
            w.projectile = LoadOrCreate($"{WeaponDir}/Buckshot.asset", CreateBuckshot);
            w.recoilStrength = 16f;
            w.cancelOpposingVelocity = true;
            w.gunSize = new Vector2(0.85f, 0.24f);
            return w;
        }

        static ProjectileData CreatePistolBullet()
        {
            var p = ScriptableObject.CreateInstance<ProjectileData>();
            p.speed = 40f;
            p.range = 22f;
            p.damage = 1;
            p.knockback = 2f;
            p.size = 0.12f;
            p.fogLightRadius = 1.5f;
            p.fogImpactRadius = 1.8f;
            p.fogClearStrength = 1f;
            p.sprite = circle;
            p.trailTime = 0.06f;
            return p;
        }

        static ProjectileData CreateBuckshot()
        {
            var p = ScriptableObject.CreateInstance<ProjectileData>();
            p.speed = 32f;
            p.range = 8f;
            p.damage = 1;
            p.knockback = 3f;
            p.size = 0.08f;
            p.fogLightRadius = 1.2f;
            p.fogImpactRadius = 2.2f;
            p.fogClearStrength = 1f;
            p.sprite = circle;
            p.trailTime = 0.04f;
            return p;
        }

        static Sprite MakeSprite(string name, int size, int pixelsPerUnit, Func<int, int, int, float> alpha, FilterMode filter)
        {
            string path = $"{ArtDir}/{name}.png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha(x, y, size) * 255f));
                tex.SetPixels32(pixels);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);

                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = pixelsPerUnit;
                importer.filterMode = filter;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static T LoadOrCreate<T>(string path, Func<T> create) where T : UnityEngine.Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var asset = create();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void EnsureLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            SetLayer(layers, GroundLayer, "Ground");
            SetLayer(layers, PlayerLayer, "Player");
            SetLayer(layers, EnemyLayer, "Enemy");
            tagManager.ApplyModifiedProperties();
        }

        static void SetLayer(SerializedProperty layers, int index, string name)
        {
            var element = layers.GetArrayElementAtIndex(index);
            if (string.IsNullOrEmpty(element.stringValue)) element.stringValue = name;
            else if (element.stringValue != name)
                Debug.LogWarning($"[Fog World] Layer {index} is '{element.stringValue}', expected '{name}'. The tutorial uses layer {index} for {name}.");
        }

        static void AddToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == ScenePath)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
