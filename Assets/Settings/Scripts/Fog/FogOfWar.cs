using System.Collections.Generic;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Fog
{
    /// <summary>
    /// One pixelated fog of war layer with no edges, independent of rooms (so it also covers rooms streamed in later).
    /// - Fog pixels are pixelSize world units wide, on a grid anchored at worldOrigin (line it up with your art there).
    /// - Every fog pixel is either fully fog or fully clear. Soft edges are drawn with an ordered dither instead of
    ///   transparency, so edges and room-clear fades all share the same dither pattern.
    /// - A stepped noise tint varies the fog color without changing how much it hides.
    /// - The world is split into chunks, in every direction. Only chunks the camera can see (plus loadMargin) get a texture and renderer;
    ///   off-screen chunks keep just their cleared mask, and only once something has cleared fog in them.
    /// - The player and shots clear fog (ClearCircleEverywhere / ClearLineEverywhere). Both follow the same rules:
    ///   cleared fog creeps back after regrowDelay unless regrow is off. FogLights keep circles (or cones) clear while enabled.
    /// - FogMachines refill cleared fog around them (like a fast local regrowth, so shots still punch holes briefly),
    ///   and push extra fog into the edges of the player's circle and lights (which still win).
    /// - RevealEllipse() / RevealArea() grow an oval clearing out from a center (rooms call it when cleared).
    /// - Each Room's fogWeight sets how thick the fog is inside it, which only scales clear radii (radius / weight).
    ///
    /// ===================================================================== READ THIS FIRST
    ///
    /// TWO COORDINATE SPACES. Most bugs here come from mixing them up.
    ///   World space: Unity units, what transforms use.
    ///   Fog-pixel space ("Px" suffix): integer grid where (0,0) is the bottom-left fog pixel at worldOrigin.
    ///   Convert with ToPx(world) = (world - worldOrigin) * ppu, where ppu = fog pixels per world unit.
    ///
    /// THE "CLEARED" MASK IS INVERTED. Despite the name, a value in chunk.cleared is the AMOUNT OF FOG:
    ///   1 = full fog, 0 = completely clear, in between = partly thinned (an edge, or a weak shot).
    ///   Every clearing source LOWERS values (min-composite), and regrowth RAISES them back toward 1.
    ///
    /// ONE FRAME, IN ORDER (see LateUpdate):
    ///   1. Load/unload chunks around the camera.
    ///   2. Advance room reveal animations.
    ///   3. Fog machines refill the mask around them (before the player, so the player's circle wins).
    ///   3b. The player stamps a clear circle into the mask.
    ///   4. Lights that moved mark their area for redraw.
    ///   5. Noise drift marks everything visible for redraw (a few times per second).
    ///   6. Regrowth raises old cleared values back toward fog.
    ///   7. Every loaded chunk marked "dirty" is redrawn into its texture.
    ///
    /// WHY CHUNKS: one texture for the whole level would need re-uploading to the GPU every time anything
    /// changed. Small chunks mean only the changed, visible pieces are redrawn.
    /// </summary>
    public class FogOfWar : MonoBehaviour
    {
        public static FogOfWar Instance { get; private set; }

        // Weight floor, so dividing a radius by weight can never blow up.
        const float MinWeight = 0.05f;

        // 4x4 Bayer matrix: the order pixels switch off in as fog thins.
        // Ordered dithering: each pixel in a repeating 4x4 tile gets a threshold 0..15 (normalized to 0..1 in Redraw).
        // A pixel shows fog only if its fog value is above its threshold. So at value 0.5 roughly half the pixels in
        // every tile are fog, in an evenly spread checker-like pattern rather than random noise. This is how the
        // fog fakes soft edges while every individual pixel stays fully opaque or fully transparent.
        static readonly float[] Bayer =
        {
             0f,  8f,  2f, 10f,
            12f,  4f, 14f,  6f,
             3f, 11f,  1f,  9f,
            15f,  7f, 13f,  5f
        };

        [Header("Area")]
        [Tooltip("Bottom-left corner of the fogged area, in world units. The fog pixel grid starts here.")]
        public Vector2 worldOrigin = Vector2.zero;
        [Tooltip("Size of each streamed chunk, in world units.")]
        public Vector2 chunkSize = new Vector2(16f, 9f);
        [Tooltip("Extra distance around the camera view to keep loaded, in world units.")]
        public float loadMargin = 2f;
        [Tooltip("Camera whose view decides which chunks are loaded. Defaults to Camera.main.")]
        public Camera viewCamera;

        [Header("Pixels")]
        [Tooltip("Width of one fog pixel in world units. 1 = one fog pixel per tile. Change it to match your art (applied on play).")]
        [Min(0.01f)] public float pixelSize = 1f;
        [Tooltip("Width of the dithered edge around everything that clears fog, in world units. Same everywhere, but never more than half a clear's radius so thin shots stay readable.")]
        [Min(0f)] public float ditherEdge = 2f;

        [Header("Look")]
        public Color fogColor = new Color(0.07f, 0.07f, 0.09f, 1f);
        [Tooltip("Keep at 1: in linear color space even a few percent of see-through is very visible.")]
        [Range(0f, 1f)] public float maxAlpha = 1f;
        [Tooltip("Unlit sprite material so 2D lights don't tint the fog. Falls back to the URP unlit sprite shader.")]
        public Material fogMaterial;
        public int sortingOrder = 100;

        [Header("Noise")]
        [Tooltip("Color the noise blends the fog toward. Only color changes; opacity doesn't. Keep it darker than the camera background so noisy fog never looks like a cleared area.")]
        public Color noiseColor = new Color(0.11f, 0.11f, 0.14f, 1f);
        [Range(0f, 1f)] public float noiseStrength = 0.5f;
        [Tooltip("Noise features per world unit. Lower = bigger blotches.")]
        public float noiseScale = 0.15f;
        [Tooltip("Number of flat color bands. 0 or 1 = smooth.")]
        public int noiseSteps = 4;
        [Tooltip("Drift of the noise in world units per second.")]
        public Vector2 noiseDrift = new Vector2(0.4f, 0.15f);
        [Tooltip("How often drifting noise updates. Low values keep it pixel-art choppy.")]
        public float noiseFrameRate = 6f;

        [Header("Thickness")]
        [Tooltip("Fog weight anywhere outside every room.")]
        [Min(MinWeight)] public float defaultWeight = 1f;

        [Header("Clearing")]
        public Transform player;
        public float playerClearRadius = 3.5f;
        [Tooltip("Seconds for a cleared room's oval clearing to grow to full size.")]
        public float revealFadeTime = 1.5f;
        [Tooltip("Width of the dithered edge on room-clear ovals, in world units. Wider than ditherEdge so big clearings fade out softly.")]
        [Min(0f)] public float revealEdge = 5f;

        [Header("Regrowth")]
        [Tooltip("Shot-cleared fog slowly comes back. Off = shots clear permanently. Cleared rooms always stay clear.")]
        public bool regrow = true;
        [Tooltip("Seconds after a spot was last cleared before fog starts returning there. Shooting it again resets this.")]
        [Min(0f)] public float regrowDelay = 4f;
        [Tooltip("Seconds for a fully cleared spot to fill back in. Edges return first.")]
        [Min(0.1f)] public float regrowTime = 15f;
        [Tooltip("How often regrowth updates. Low values keep it choppy and cheap.")]
        [Min(1f)] public float regrowTickRate = 10f;

        /// <summary>
        /// Data for one rectangular piece of the fog. Exists for any chunk that has ever been touched,
        /// whether or not it's on screen. Its arrays are flat, row-major: index = y * width + x.
        /// </summary>
        class Chunk
        {
            public Vector2Int coord;
            public RectInt rect;      // in fog pixels
            public float[] cleared;   // 1 = fog, 0 = cleared. Null until something clears this chunk (and again once fully regrown).
            public float[] clearedAt; // Time.time each pixel was last cleared, for the regrow delay
            public bool regrowing;    // True while this chunk is in regrowingChunks.
            public ChunkView view;    // null while unloaded
            public bool dirty;        // Texture is out of date and needs Redraw this frame.
        }

        /// <summary>
        /// The visible half of a chunk: a GameObject + texture + sprite. Only on-screen chunks have one.
        /// Views are POOLED: when a chunk scrolls off screen its view goes back into 'pool' and is reused
        /// by the next chunk that loads, instead of creating and destroying textures constantly.
        /// </summary>
        class ChunkView
        {
            public GameObject go;
            public SpriteRenderer renderer;
            public Texture2D texture;
            public Sprite sprite;
            public Color32[] pixels;  // CPU-side copy of the texture, written by Redraw then uploaded.
            public Vector2Int size;
        }

        /// <summary>A room-clear oval growing over time. Never removed: cleared rooms stay clear.</summary>
        class Reveal
        {
            public Vector2 center;
            public Vector2 radii;     // full-size radii, in world units
            public float progress;    // 0 = just started, 1 = fully grown
            public Rect Bounds => new Rect(center - radii, radii * 2f);
        }

        // Every chunk ever created, looked up by its grid coordinate (sparse; untouched off-screen chunks don't exist).
        readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
        readonly List<Chunk> loaded = new List<Chunk>();             // Chunks with a view (on screen).
        readonly List<ChunkView> pool = new List<ChunkView>();       // Spare views waiting to be reused.
        readonly HashSet<Vector2Int> wanted = new HashSet<Vector2Int>(); // Chunks that should be loaded this frame.
        readonly List<Reveal> reveals = new List<Reveal>();
        // Reused per-Redraw lists (kept as fields so Redraw doesn't allocate garbage every call).
        readonly List<Reveal> chunkReveals = new List<Reveal>();
        readonly List<FogLight> chunkLights = new List<FogLight>();
        readonly List<FogMachine> chunkMachines = new List<FogMachine>();
        readonly List<Chunk> regrowingChunks = new List<Chunk>();    // Chunks with any cleared pixels left.
        float regrowTimer;

        float ppu;   // fog pixels per world unit
        int chunkW, chunkH; // In fog pixels.
        float[] scratch; // Reused working buffer for Redraw.
        Material runtimeMaterial;
        Vector2 noiseOffset;
        float noiseTimer;
        float machineTime; // Machine churn time, stepped at noiseFrameRate for a pixel-art look.

        // ---------------------------------------------------------------- Public API

        /// <summary>Clears fog in a circle. strength 1 = fully clear, lower = only thins it (fewer dither pixels).</summary>
        public static void ClearCircleEverywhere(Vector2 worldPos, float radius, float strength = 1f)
        {
            if (Instance != null) Instance.ClearCircle(worldPos, radius, strength);
        }

        /// <summary>
        /// Clears a capsule from 'from' to 'to' by stamping overlapping circles along the line,
        /// spaced half a radius apart so there are no gaps between them.
        /// </summary>
        public static void ClearLineEverywhere(Vector2 from, Vector2 to, float radius, float strength = 1f)
        {
            float length = Vector2.Distance(from, to);
            float step = Mathf.Max(0.1f, radius * 0.5f);
            int count = Mathf.CeilToInt(length / step);

            // <= count (not < count) so both endpoints are included. count == 0 means from == to: one circle.
            for (int i = 0; i <= count; i++)
                ClearCircleEverywhere(Vector2.Lerp(from, to, count == 0 ? 0f : (float)i / count), radius, strength);
        }

        /// <summary>Grows an oval clearing out from center until it reaches radii (world units). Permanent.</summary>
        public static void RevealEllipse(Vector2 center, Vector2 radii)
        {
            if (Instance == null || radii.x <= 0f || radii.y <= 0f) return;
            Instance.reveals.Add(new Reveal { center = center, radii = radii });
        }

        /// <summary>Oval clearing centered on a rectangle. scale 1 fits the rectangle's edges; above 1 reaches past them.</summary>
        public static void RevealArea(Rect worldRect, float scale = 1.25f) =>
            RevealEllipse(worldRect.center, worldRect.size * 0.5f * scale);

        /// <summary>Fog weight at a point: the fogWeight of the smallest room containing it, else defaultWeight.</summary>
        public float SampleWeight(Vector2 point)
        {
            // Linear scan for the smallest-area room containing the point (so a nested room wins). Fine for a handful of rooms.
            Room best = null;
            float bestArea = float.MaxValue;
            foreach (var room in Room.All)
            {
                if (!room.Bounds.Contains(point)) continue;
                float area = room.size.x * room.size.y;
                if (area < bestArea)
                {
                    best = room;
                    bestArea = area;
                }
            }
            return Mathf.Max(MinWeight, best != null ? best.fogWeight : defaultWeight);
        }

        /// <summary>
        /// How foggy a point is right now: 0 = clear, 1 = full fog. Combines shot clearings, lights, room reveals and fog machines,
        /// the same sources the fog is drawn from (before dithering). Used by enemies whose view the fog blocks.
        /// </summary>
        public float FogAt(Vector2 world)
        {
            Vector2 px = ToPx(world);
            int gx = Mathf.FloorToInt(px.x), gy = Mathf.FloorToInt(px.y);
            float fog = 1f;

            // 1. The persistent mask (shots, the player's own circle). Chunks never cleared are full fog.
            var coord = new Vector2Int(Mathf.FloorToInt((float)gx / chunkW), Mathf.FloorToInt((float)gy / chunkH));
            if (chunks.TryGetValue(coord, out var chunk) && chunk.cleared != null)
            {
                int x = gx - chunk.rect.x, y = gy - chunk.rect.y;
                if (x >= 0 && y >= 0 && x < chunk.rect.width && y < chunk.rect.height)
                    fog = chunk.cleared[y * chunk.rect.width + x];
            }

            // 2. Lights: the same shape Redraw draws (circle or cone, stopped by walls).
            foreach (var light in FogLight.All)
            {
                if (fog <= 0f) break;
                if (light.tracked) fog = Mathf.Min(fog, light.FogAt(world, ditherEdge));
            }

            // 3. Room reveals.
            foreach (var reveal in reveals)
            {
                if (fog <= 0f) break;
                if (reveal.progress > 0f) fog = Mathf.Min(fog, RevealFog(reveal, world));
            }

            // 4. Fog machines push fog back into partly clear edges, as Redraw does.
            foreach (var machine in FogMachine.All)
                fog = FogMachine.Push(fog, machine.PushAt(world, machineTime, ditherEdge));
            return fog;
        }

        /// <summary>FogAt on the scene's fog, or 0 (clear) when there is no fog.</summary>
        public static float FogAtEverywhere(Vector2 world) => Instance != null ? Instance.FogAt(world) : 0f;

        public void ClearCircle(Vector2 worldPos, float radius, float strength = 1f) =>
            StampCleared(worldPos, radius / SampleWeight(worldPos), strength);

        // Clears fog into the shared cleared mask (radius already density-adjusted). Regrows like everything else.
        void StampCleared(Vector2 worldPos, float radius, float strength = 1f)
        {
            // Work in fog pixels from here on.
            float rPx = radius * ppu;
            Vector2 center = ToPx(worldPos);

            // Find which chunks the circle's bounding box overlaps.
            if (!ChunkRange(center - Vector2.one * rPx, center + Vector2.one * rPx, out int cx0, out int cy0, out int cx1, out int cy1))
                return;

            float edgePx = EdgePx;
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    var chunk = ClearableChunk(new Vector2Int(cx, cy));

                    // floor = 1 - strength: a half-strength shot can only bring fog down to 0.5, not to 0.
                    bool lowered = Stamp(chunk.cleared, chunk.rect, center, rPx, edgePx, chunk.clearedAt, Time.time, 1f - Mathf.Clamp01(strength));

                    // Off-screen chunks just update their mask; they'll be drawn when they load.
                    if (lowered && chunk.view != null) chunk.dirty = true;
                }
        }

        /// <summary>
        /// Writes a light's last drawn shape into the cleared mask, so when it switches off (a lantern bearer dies)
        /// its area fades back in through regrowth like a shot's clearing, instead of snapping back to fog.
        /// </summary>
        internal void LeaveCleared(FogLight light)
        {
            Vector2 center = ToPx(light.trackedPos);
            float rPx = light.trackedRadius * ppu;
            if (!ChunkRange(center - Vector2.one * rPx, center + Vector2.one * rPx, out int cx0, out int cy0, out int cx1, out int cy1))
                return;

            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    var chunk = ClearableChunk(new Vector2Int(cx, cy));
                    var r = chunk.rect;
                    for (int y = 0; y < r.height; y++)
                        for (int x = 0; x < r.width; x++)
                        {
                            // Same pixel-center sample Redraw uses, so the baked shape matches what was on screen.
                            float v = light.FogAt(worldOrigin + new Vector2(r.x + x + 0.5f, r.y + y + 0.5f) * pixelSize, ditherEdge);
                            int i = y * r.width + x;
                            if (v > chunk.cleared[i]) continue;
                            chunk.cleared[i] = v;
                            chunk.clearedAt[i] = Time.time;
                        }
                    if (chunk.view != null) chunk.dirty = true;
                }
        }

        // The chunk, with its mask allocated (1 = full fog) and registered for regrowth, ready to be cleared into.
        Chunk ClearableChunk(Vector2Int coord)
        {
            var chunk = GetChunk(coord);
            if (chunk.cleared == null)
            {
                int n = chunk.rect.width * chunk.rect.height;
                chunk.cleared = new float[n];
                chunk.clearedAt = new float[n];
                for (int i = 0; i < n; i++) chunk.cleared[i] = 1f;
            }
            // Register for regrowth (once; the flag prevents duplicates in the list).
            if (!chunk.regrowing)
            {
                chunk.regrowing = true;
                regrowingChunks.Add(chunk);
            }
            return chunk;
        }

        /// <summary>Marks loaded chunks under a world-space circle for redraw.</summary>
        public void MarkDirtyCircle(Vector2 worldPos, float radius)
        {
            Vector2 c = ToPx(worldPos);
            float r = radius * ppu;
            MarkDirty(c - Vector2.one * r, c + Vector2.one * r);
        }

        // ---------------------------------------------------------------- Lifecycle

        void Awake()
        {
            if (Instance != null && Instance != this)
                Debug.LogWarning("[Fog World] More than one FogOfWar in the scene; the newest one is used.", this);
            Instance = this;

            // Convert the world-unit settings into fog-pixel grid dimensions.
            // The "- 0.001f" guards against float error: 18 / 1 might compute as 18.0000001,
            // which CeilToInt would round up to 19 and add a phantom row of pixels.
            ppu = 1f / Mathf.Max(0.01f, pixelSize);
            chunkW = Mathf.Max(1, Mathf.CeilToInt(chunkSize.x * ppu - 0.001f));
            chunkH = Mathf.Max(1, Mathf.CeilToInt(chunkSize.y * ppu - 0.001f));

            if (fogMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader != null) runtimeMaterial = new Material(shader) { name = "Fog (runtime)" };
            }
        }

        // Textures, sprites and materials created from code are NOT garbage collected by Unity;
        // they must be destroyed explicitly or they leak GPU memory.
        void OnDestroy()
        {
            foreach (var chunk in loaded) DestroyView(chunk.view);
            foreach (var view in pool) DestroyView(view);
            loaded.Clear();
            pool.Clear();
            if (runtimeMaterial != null) Destroy(runtimeMaterial);
            if (Instance == this) Instance = null;
        }

        // LateUpdate runs after every Update, and after the camera's LateUpdate has typically moved it,
        // so the chunks we load match where the camera actually ended up this frame.
        void LateUpdate()
        {
            UpdateLoadedChunks();
            UpdateReveals();
            UpdateMachines();
            UpdatePlayerClear();
            UpdateLights();
            UpdateNoise();
            UpdateRegrowth();

            // All the steps above only mark chunks dirty; the expensive redraw happens once per chunk here.
            foreach (var chunk in loaded)
                if (chunk.dirty) Redraw(chunk);
        }

        // ---------------------------------------------------------------- Streaming

        void UpdateLoadedChunks()
        {
            // 1. Work out which chunk coordinates the camera can currently see.
            wanted.Clear();
            Camera cam = viewCamera != null ? viewCamera : Camera.main;
            if (cam != null)
            {
                // Half the visible height in world units. Orthographic: orthographicSize IS that value.
                // Perspective: use trigonometry with the camera's distance from the z = 0 plane.
                float halfH = cam.orthographic
                    ? cam.orthographicSize
                    : Mathf.Abs(cam.transform.position.z) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                Vector2 half = new Vector2(halfH * cam.aspect, halfH) + Vector2.one * loadMargin;
                Vector2 c = cam.transform.position;
                if (ChunkRange(ToPx(c - half), ToPx(c + half), out int cx0, out int cy0, out int cx1, out int cy1))
                    for (int cy = cy0; cy <= cy1; cy++)
                        for (int cx = cx0; cx <= cx1; cx++)
                            wanted.Add(new Vector2Int(cx, cy));
            }

            // 2. Unload chunks that left the view. Loop backwards because Unload removes from 'loaded'
            //    (removing while iterating forwards would skip the next element).
            for (int i = loaded.Count - 1; i >= 0; i--)
                if (!wanted.Contains(loaded[i].coord)) Unload(loaded[i], i);

            // 3. Load chunks that entered the view.
            foreach (var coord in wanted)
            {
                var chunk = GetChunk(coord);
                if (chunk.view == null) Load(chunk);
            }
        }

        /// <summary>Returns the chunk at a grid coordinate, creating its (empty) data on first access.</summary>
        Chunk GetChunk(Vector2Int coord)
        {
            if (chunks.TryGetValue(coord, out var chunk)) return chunk;

            int x = coord.x * chunkW, y = coord.y * chunkH;
            chunk = new Chunk
            {
                coord = coord,
                rect = new RectInt(x, y, chunkW, chunkH)
            };
            chunks.Add(coord, chunk);
            return chunk;
        }

        void Load(Chunk chunk)
        {
            // Reuse a pooled view of the same pixel size if there is one (edge chunks can be smaller,
            // so sizes must match exactly). Otherwise create a new one.
            var size = chunk.rect.size;
            ChunkView view = null;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].size != size) continue;
                view = pool[i];
                pool.RemoveAt(i);
                break;
            }
            if (view == null) view = CreateView(size);

            view.go.name = $"Fog Chunk {chunk.coord.x},{chunk.coord.y}";
            // Fog-pixel position back to world position. The sprite's pivot is its bottom-left corner (see CreateView).
            view.go.transform.position = (Vector3)(worldOrigin + (Vector2)chunk.rect.position * pixelSize) + Vector3.forward * transform.position.z;
            view.renderer.sortingOrder = sortingOrder;
            view.go.SetActive(true);

            chunk.view = view;
            chunk.dirty = true; // A reused view still shows the previous chunk's pixels, so always redraw.
            loaded.Add(chunk);
        }

        void Unload(Chunk chunk, int loadedIndex)
        {
            chunk.view.go.SetActive(false);
            pool.Add(chunk.view);
            chunk.view = null;
            chunk.dirty = false;
            loaded.RemoveAt(loadedIndex);
        }

        ChunkView CreateView(Vector2Int size)
        {
            var go = new GameObject("Fog Chunk", typeof(SpriteRenderer));
            go.transform.SetParent(transform, true);

            // Point filtering = hard, blocky pixels (no blur between them), essential for the pixel-art look.
            // Last constructor argument 'false' = no mipmaps.
            var texture = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Fog Chunk"
            };

            // Pivot Vector2.zero = bottom-left corner. pixelsPerUnit = ppu makes one texture pixel exactly one fog
            // pixel in the world. FullRect skips Unity's tight-mesh generation (which wastes time on a plain rectangle).
            var sprite = Sprite.Create(texture, new Rect(0, 0, size.x, size.y), Vector2.zero, ppu, 0, SpriteMeshType.FullRect);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = Color.white;
            var material = fogMaterial != null ? fogMaterial : runtimeMaterial;
            if (material != null) sr.sharedMaterial = material;

            return new ChunkView
            {
                go = go,
                renderer = sr,
                texture = texture,
                sprite = sprite,
                pixels = new Color32[size.x * size.y],
                size = size
            };
        }

        static void DestroyView(ChunkView view)
        {
            if (view == null) return;
            if (view.sprite != null) Destroy(view.sprite);
            if (view.texture != null) Destroy(view.texture);
            if (view.go != null) Destroy(view.go);
        }

        // ---------------------------------------------------------------- Dirty tracking
        // These methods decide WHAT needs redrawing; Redraw (below) does the drawing.

        void UpdateReveals()
        {
            float step = Time.deltaTime / Mathf.Max(0.01f, revealFadeTime);
            foreach (var reveal in reveals)
            {
                if (reveal.progress >= 1f) continue; // Finished growing; its area no longer changes.
                reveal.progress = Mathf.Min(1f, reveal.progress + step);
                Rect b = reveal.Bounds;
                MarkDirty(ToPx(b.min), ToPx(b.max));
            }
        }

        // The player clears fog exactly like a shot does, every frame. Standing still keeps refreshing the regrow
        // delay under them; everywhere they've left fills back in after regrowDelay.
        void UpdatePlayerClear()
        {
            if (player == null) return;
            Vector2 pos = player.position;
            StampCleared(pos, playerClearRadius / SampleWeight(pos));
        }

        // Fog machines refill the mask around them, like fast regrowth. Only chunks with cleared fog can need it.
        void UpdateMachines()
        {
            if (FogMachine.All.Count == 0) return;

            // The churn only moves at noiseFrameRate; redraw the machines' areas when it steps.
            float rate = noiseFrameRate > 0f ? noiseFrameRate : 6f;
            float stepped = Mathf.Floor(Time.time * rate) / rate;
            bool churnStepped = stepped != machineTime;
            machineTime = stepped;

            float edgePx = EdgePx;
            foreach (var machine in FogMachine.All)
            {
                Vector2 pos = machine.transform.position;
                if (churnStepped) MarkDirtyCircle(pos, machine.radius);

                float rPx = machine.radius * ppu;
                float step = Time.deltaTime / Mathf.Max(0.01f, machine.refillTime);
                float clearedBefore = Time.time - machine.refillDelay;
                Vector2 center = ToPx(pos);
                if (!ChunkRange(center - Vector2.one * rPx, center + Vector2.one * rPx, out int cx0, out int cy0, out int cx1, out int cy1))
                    continue;
                for (int cy = cy0; cy <= cy1; cy++)
                    for (int cx = cx0; cx <= cx1; cx++)
                        if (chunks.TryGetValue(new Vector2Int(cx, cy), out var chunk) && chunk.cleared != null
                            && Refill(chunk.cleared, chunk.clearedAt, chunk.rect, center, rPx, edgePx, step, clearedBefore) && chunk.view != null)
                            chunk.dirty = true;
            }
        }

        // Lights aren't written into the mask (they'd then regrow); they're re-applied fresh in every Redraw.
        // So here we only need to notice when a light moved, resized, turned or its wall shadows changed, and redraw
        // both its old and new areas.
        void UpdateLights()
        {
            foreach (var light in FogLight.All)
            {
                Vector2 pos = light.transform.position;
                float radius = Mathf.Max(0f, light.radius);
                if (light.affectedByDensity) radius /= SampleWeight(pos);
                Vector2 up = light.transform.up;
                float pointing = Mathf.Atan2(up.y, up.x) * Mathf.Rad2Deg;

                // Rays are recast every frame (walls can move, like boxes); a change of over half a fog pixel counts.
                bool shadowsChanged = light.CastRays(pos, radius, pointing, pixelSize * 0.5f);

                // Unchanged since last time (within 0.05 units of movement, 0.01 of radius, 0.5 degrees of turn): skip.
                // 0.0025 is 0.05 squared; comparing squared distances avoids a square root.
                if (light.tracked && !shadowsChanged && (pos - light.trackedPos).sqrMagnitude <= 0.0025f && Mathf.Abs(radius - light.trackedRadius) <= 0.01f
                    && Mathf.Abs(Mathf.DeltaAngle(pointing, light.trackedAngle)) <= 0.5f)
                    continue;

                if (light.tracked) MarkDirtyCircle(light.trackedPos, light.trackedRadius); // Old area: fog returns.
                light.trackedPos = pos;
                light.trackedRadius = radius;
                light.trackedAngle = pointing;
                light.trackedDir = up;
                light.tracked = true;
                MarkDirtyCircle(pos, radius);                                               // New area: cleared.
            }
        }

        void UpdateNoise()
        {
            if (noiseStrength <= 0f || noiseDrift == Vector2.zero || noiseFrameRate <= 0f) return;

            // Fixed-rate "ticks" decoupled from frame rate: accumulate time and act once per interval.
            noiseTimer += Time.deltaTime;
            float interval = 1f / noiseFrameRate;
            if (noiseTimer < interval) return;

            // Advance by a whole number of intervals (handles long frames that skip several ticks),
            // and keep the remainder for next time.
            noiseOffset += noiseDrift * (Mathf.Floor(noiseTimer / interval) * interval);
            noiseTimer %= interval;

            // Noise covers everything, so every visible chunk needs redrawing.
            foreach (var chunk in loaded) chunk.dirty = true;
        }

        // Raises shot-cleared fog back toward full. Runs on every chunk with cleared fog, loaded or not.
        void UpdateRegrowth()
        {
            if (!regrow || regrowingChunks.Count == 0) return;

            // Same fixed-rate tick idea as UpdateNoise, but at regrowTickRate.
            regrowTimer += Time.deltaTime;
            if (regrowTimer < 1f / Mathf.Max(1f, regrowTickRate)) return;
            float step = regrowTimer / Mathf.Max(0.1f, regrowTime); // How much fog to add back this tick.
            regrowTimer = 0f;

            // Pixels cleared AFTER this moment are still in their regrow delay and must not grow yet.
            float clearedBefore = Time.time - regrowDelay;

            // Backwards loop because finished chunks are removed from the list mid-loop.
            for (int c = regrowingChunks.Count - 1; c >= 0; c--)
            {
                var chunk = regrowingChunks[c];
                var values = chunk.cleared;
                var times = chunk.clearedAt;
                bool changed = false, done = true;

                for (int i = 0; i < values.Length; i++)
                {
                    if (values[i] >= 1f) continue;   // Already full fog.
                    if (times[i] > clearedBefore)    // Still waiting out its delay.
                    {
                        done = false;
                        continue;
                    }
                    // Edges start closer to 1 than the center, so they finish first: "edges return first".
                    values[i] = Mathf.Min(1f, values[i] + step);
                    changed = true;
                    if (values[i] < 1f) done = false;
                }

                if (done)
                {
                    // Fully fogged again: drop the mask so the chunk costs nothing until it's cleared again.
                    chunk.cleared = null;
                    chunk.clearedAt = null;
                    chunk.regrowing = false;
                    regrowingChunks.RemoveAt(c);
                }
                if ((changed || done) && chunk.view != null) chunk.dirty = true;
            }
        }

        /// <summary>Marks every LOADED chunk overlapping a fog-pixel rectangle for redraw.</summary>
        void MarkDirty(Vector2 minPx, Vector2 maxPx)
        {
            if (!ChunkRange(minPx, maxPx, out int cx0, out int cy0, out int cx1, out int cy1)) return;
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                    if (chunks.TryGetValue(new Vector2Int(cx, cy), out var chunk) && chunk.view != null)
                        chunk.dirty = true;
        }

        // ---------------------------------------------------------------- Drawing

        /// <summary>
        /// Rebuilds a chunk's texture from scratch:
        ///   1. Start from the persistent mask (or all-fog if the chunk was never cleared).
        ///   2. Find the lights and fog machines overlapping the chunk.
        ///   3. Per pixel: subtract lights and room reveals, add machine churn, dither to on/off, tint with noise.
        ///   4. Upload to the GPU.
        /// </summary>
        void Redraw(Chunk chunk)
        {
            chunk.dirty = false;
            var view = chunk.view;
            var r = chunk.rect;
            int n = r.width * r.height;

            // 1. Copy the mask into the scratch buffer (all fog if the chunk was never cleared).
            if (scratch == null || scratch.Length < n) scratch = new float[n];
            if (chunk.cleared != null) System.Array.Copy(chunk.cleared, scratch, n);
            else for (int i = 0; i < n; i++) scratch[i] = 1f;

            // 2. Pre-filter lights and machines to the ones overlapping this chunk; they're applied per pixel below.
            chunkLights.Clear();
            foreach (var light in FogLight.All)
                if (light.tracked && CircleTouches(r, light.trackedPos, light.trackedRadius)) chunkLights.Add(light);
            chunkMachines.Clear();
            foreach (var machine in FogMachine.All)
                if (CircleTouches(r, machine.transform.position, machine.radius)) chunkMachines.Add(machine);

            // Pre-filter reveals to the ones overlapping this chunk (AABB test), so the per-pixel loop stays short.
            chunkReveals.Clear();
            foreach (var reveal in reveals)
            {
                if (reveal.progress <= 0f) continue;
                Rect b = reveal.Bounds;
                Vector2 min = ToPx(b.min), max = ToPx(b.max);
                if (max.x > r.xMin && min.x < r.xMax && max.y > r.yMin && min.y < r.yMax) chunkReveals.Add(reveal);
            }

            // 3. Per-pixel pass. x, y are local to the chunk; gx, gy are global fog-pixel coordinates.
            Color baseColor = fogColor;
            byte alpha = (byte)(Mathf.Clamp01(maxAlpha) * 255f);
            int steps = noiseSteps;
            for (int y = 0; y < r.height; y++)
            {
                int gy = r.y + y;
                for (int x = 0; x < r.width; x++)
                {
                    int gx = r.x + x;
                    int i = y * r.width + x;
                    // World position of this pixel's CENTER (+0.5), used for reveals and noise.
                    Vector2 world = worldOrigin + new Vector2(gx + 0.5f, gy + 0.5f) * pixelSize;

                    // Combine all fog sources by taking the minimum (any one of them clearing = cleared).
                    float v = scratch[i];
                    foreach (var light in chunkLights)
                    {
                        if (v <= 0f) break;
                        v = Mathf.Min(v, light.FogAt(world, ditherEdge));
                    }
                    if (v > 0f)
                        foreach (var reveal in chunkReveals)
                            v = Mathf.Min(v, RevealFog(reveal, world));
                    // Machines push into whatever is only partly clear (edges), never into fully clear pixels.
                    foreach (var machine in chunkMachines)
                        v = FogMachine.Push(v, machine.PushAt(world, machineTime, ditherEdge));

                    // Ordered dither: fog stays only where its value beats this pixel's threshold.
                    // (n & 3) picks this pixel's cell in the repeating 4x4 tile; unlike n % 4 it stays 0..3 for negative n.
                    // Using GLOBAL coordinates keeps the pattern continuous across chunk borders.
                    // (+0.5) / 16 maps thresholds 0..15 to the middle of 16 equal bands in 0..1.
                    float threshold = (Bayer[(gy & 3) * 4 + (gx & 3)] + 0.5f) / 16f;
                    if (v <= threshold)
                    {
                        view.pixels[i] = new Color32(0, 0, 0, 0); // Clear: fully transparent.
                        continue;
                    }

                    // Fog pixel: base color, optionally blended toward noiseColor.
                    Color c = baseColor;
                    if (noiseStrength > 0f)
                    {
                        // +1000 moves the sample far from (0,0): Unity's Perlin noise behaves poorly at
                        // negative inputs and repeats near the origin.
                        float noise = Mathf.PerlinNoise(world.x * noiseScale + noiseOffset.x * noiseScale + 1000f,
                                                        world.y * noiseScale + noiseOffset.y * noiseScale + 1000f);

                        // Quantize 0..1 into 'steps' flat bands for a posterized, pixel-art look.
                        // Min(steps - 1, ...) catches noise == 1.0, which would otherwise make one band too many.
                        if (steps > 1) noise = Mathf.Min(steps - 1, Mathf.Floor(noise * steps)) / (steps - 1);
                        c = Color.Lerp(baseColor, noiseColor, noise * noiseStrength);
                    }
                    Color32 c32 = c; // Implicit conversion from 0..1 floats to 0..255 bytes.
                    c32.a = alpha;
                    view.pixels[i] = c32;
                }
            }

            // 4. Copy the CPU pixel array into the texture, then Apply() uploads it to the GPU (false = no mipmaps).
            view.texture.SetPixels32(view.pixels);
            view.texture.Apply(false);
        }

        // Lowers fog values inside a circle; the outer edgePx is a 0-1 ramp that the dither turns into a pattern.
        // 'area' is the pixel rect that 'target' covers. If stampTimes is given, touched pixels record 'now'.
        // Returns true if any fog value actually went down (so the chunk needs redrawing).
        // 'floor' is the lowest fog value this stamp can leave (1 - strength).
        //
        // Radial profile of one stamp, as a function of distance d from the center:
        //   d <= inner          -> 0 (fully clear)
        //   inner < d <= rPx    -> ramps linearly 0..1 across the edge band
        //   d > rPx             -> untouched
        static bool Stamp(float[] target, RectInt area, Vector2 centerPx, float rPx, float edgePx, float[] stampTimes = null, float now = 0f, float floor = 0f)
        {
            // Only loop over pixels inside both the circle's bounding box AND this array's rect.
            int xMin = Mathf.Max(area.xMin, Mathf.FloorToInt(centerPx.x - rPx));
            int xMax = Mathf.Min(area.xMax - 1, Mathf.CeilToInt(centerPx.x + rPx));
            int yMin = Mathf.Max(area.yMin, Mathf.FloorToInt(centerPx.y - rPx));
            int yMax = Mathf.Min(area.yMax - 1, Mathf.CeilToInt(centerPx.y + rPx));

            // Edge is capped at half the radius so tiny circles still have a clear middle.
            edgePx = Mathf.Max(0.01f, Mathf.Min(edgePx, rPx * 0.5f));
            float inner = rPx - edgePx;
            bool lowered = false;

            for (int y = yMin; y <= yMax; y++)
            {
                float dy = y + 0.5f - centerPx.y;
                for (int x = xMin; x <= xMax; x++)
                {
                    float dx = x + 0.5f - centerPx.x;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > rPx) continue;

                    float value = Mathf.Max(floor, Mathf.Clamp01((d - inner) / edgePx));

                    // Global pixel (x, y) -> index into this array's flat, row-major layout.
                    int i = (y - area.yMin) * area.width + (x - area.xMin);

                    // Only ever lower fog (min-composite), never raise it: overlapping clears don't undo each other.
                    // '<=' rather than '<' so re-clearing an already-clear pixel still refreshes its timestamp,
                    // which restarts the regrow delay.
                    if (value <= target[i])
                    {
                        if (value < target[i]) lowered = true;
                        target[i] = value;
                        if (stampTimes != null) stampTimes[i] = now;
                    }
                }
            }
            return lowered;
        }

        // Raises fog values inside a circle back toward full by 'step', fading across the outer edgePx (the inverse of
        // Stamp's profile). Pixels cleared after 'clearedBefore' are skipped: a shot's hole, or the player's circle,
        // which is re-cleared every frame and so never refills. Returns true if any value went up.
        static bool Refill(float[] target, float[] stampTimes, RectInt area, Vector2 centerPx, float rPx, float edgePx, float step, float clearedBefore)
        {
            int xMin = Mathf.Max(area.xMin, Mathf.FloorToInt(centerPx.x - rPx));
            int xMax = Mathf.Min(area.xMax - 1, Mathf.CeilToInt(centerPx.x + rPx));
            int yMin = Mathf.Max(area.yMin, Mathf.FloorToInt(centerPx.y - rPx));
            int yMax = Mathf.Min(area.yMax - 1, Mathf.CeilToInt(centerPx.y + rPx));
            edgePx = Mathf.Max(0.01f, Mathf.Min(edgePx, rPx * 0.5f));
            float inner = rPx - edgePx;
            bool raised = false;

            for (int y = yMin; y <= yMax; y++)
            {
                float dy = y + 0.5f - centerPx.y;
                for (int x = xMin; x <= xMax; x++)
                {
                    float dx = x + 0.5f - centerPx.x;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > rPx) continue;

                    int i = (y - area.yMin) * area.width + (x - area.xMin);
                    if (stampTimes[i] > clearedBefore) continue;
                    float full = 1f - Mathf.Clamp01((d - inner) / edgePx);
                    float value = FogMachine.Refilled(target[i], full, step);
                    if (value > target[i])
                    {
                        target[i] = value;
                        raised = true;
                    }
                }
            }
            return raised;
        }

        // Fog left by an oval clearing at a point: 0 inside, ramping to 1 across a dithered edge at its rim.
        float RevealFog(Reveal reveal, Vector2 world)
        {
            // SmoothStep eases the growth: slow start, fast middle, slow finish.
            float t = Mathf.SmoothStep(0f, 1f, reveal.progress);
            Vector2 r = reveal.radii * t;
            float minR = Mathf.Min(r.x, r.y);
            if (minR <= 0.0001f) return 1f; // Hasn't grown yet.

            // Normalized ellipse distance: q = sqrt((dx/rx)^2 + (dy/ry)^2).
            // q < 1 inside the ellipse, q = 1 on its rim, q > 1 outside (the ellipse version of d / radius).
            Vector2 d = world - reveal.center;
            float q = Mathf.Sqrt(d.x * d.x / (r.x * r.x) + d.y * d.y / (r.y * r.y));

            // Edge width expressed in the same normalized units as q, capped at 60% of the radius.
            float edge = Mathf.Clamp(revealEdge / minR, 0.0001f, 0.6f);
            return Mathf.Clamp01((q - (1f - edge)) / edge);
        }

        // ---------------------------------------------------------------- Helpers

        /// <summary>The dither edge width converted from world units to fog pixels.</summary>
        float EdgePx => Mathf.Max(0.01f, ditherEdge * ppu);

        /// <summary>World position to fog-pixel coordinates (see the coordinate notes at the top).</summary>
        Vector2 ToPx(Vector2 world) => (world - worldOrigin) * ppu;

        /// <summary>Cheap overlap test between a pixel rect and a circle's bounding box (not the exact circle).</summary>
        bool CircleTouches(RectInt rectPx, Vector2 worldPos, float radius)
        {
            Vector2 c = ToPx(worldPos);
            float r = radius * ppu;
            return c.x + r > rectPx.xMin && c.x - r < rectPx.xMax && c.y + r > rectPx.yMin && c.y - r < rectPx.yMax;
        }

        /// <summary>
        /// Converts a fog-pixel rectangle into an inclusive range of chunk coordinates (negative below/left of worldOrigin).
        /// Returns false if the rectangle is empty.
        /// </summary>
        bool ChunkRange(Vector2 minPx, Vector2 maxPx, out int cx0, out int cy0, out int cx1, out int cy1)
        {
            cx0 = Mathf.FloorToInt(minPx.x / chunkW);
            cy0 = Mathf.FloorToInt(minPx.y / chunkH);
            cx1 = Mathf.FloorToInt(maxPx.x / chunkW);
            cy1 = Mathf.FloorToInt(maxPx.y / chunkH);
            return cx0 <= cx1 && cy0 <= cy1;
        }
    }
}
