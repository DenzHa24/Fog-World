using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.Fog
{
    /// <summary>
    /// One pixelated fog of war layer over the whole level, independent of rooms.
    /// - Fog pixels are pixelSize world units wide, on a grid anchored at worldOrigin (line it up with your art there).
    /// - Every fog pixel is either fully fog or fully clear. Soft edges are drawn with an ordered dither instead of
    ///   transparency, so edges and room-clear fades all share the same dither pattern.
    /// - A stepped noise tint varies the fog color without changing how much it hides.
    /// - The level is split into chunks. Only chunks the camera can see (plus loadMargin) get a texture and renderer;
    ///   off-screen chunks keep just their cleared mask, and only once something has cleared fog in them.
    /// - The player and shots clear fog (ClearCircleEverywhere / ClearLineEverywhere). Both follow the same rules:
    ///   cleared fog creeps back after regrowDelay unless regrow is off. FogLights keep circles clear while enabled.
    /// - RevealEllipse() / RevealArea() grow an oval clearing out from a center (rooms call it when cleared).
    /// - FogDensityZones set weight, which only scales clear radii (radius / weight).
    /// </summary>
    public class FogOfWar : MonoBehaviour
    {
        public static FogOfWar Instance { get; private set; }

        const float MinWeight = 0.05f;

        // 4x4 Bayer matrix: the order pixels switch off in as fog thins.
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
        public Vector2 worldSize = new Vector2(160f, 18f);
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
        [Tooltip("Fog weight anywhere outside every FogDensityZone.")]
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

        class Chunk
        {
            public Vector2Int coord;
            public RectInt rect;      // in fog pixels
            public float[] cleared;   // 1 = fog, 0 = cleared. Null until something clears this chunk (and again once fully regrown).
            public float[] clearedAt; // Time.time each pixel was last cleared, for the regrow delay
            public bool regrowing;
            public ChunkView view;    // null while unloaded
            public bool dirty;
        }

        class ChunkView
        {
            public GameObject go;
            public SpriteRenderer renderer;
            public Texture2D texture;
            public Sprite sprite;
            public Color32[] pixels;
            public Vector2Int size;
        }

        class Reveal
        {
            public Vector2 center;
            public Vector2 radii;     // full-size radii, in world units
            public float progress;    // 0 = just started, 1 = fully grown
            public Rect Bounds => new Rect(center - radii, radii * 2f);
        }

        readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
        readonly List<Chunk> loaded = new List<Chunk>();
        readonly List<ChunkView> pool = new List<ChunkView>();
        readonly HashSet<Vector2Int> wanted = new HashSet<Vector2Int>();
        readonly List<Reveal> reveals = new List<Reveal>();
        readonly List<Reveal> chunkReveals = new List<Reveal>();
        readonly List<FogLight> chunkLights = new List<FogLight>();
        readonly List<Chunk> regrowingChunks = new List<Chunk>();
        float regrowTimer;

        float ppu;   // fog pixels per world unit
        int worldW, worldH, chunkW, chunkH, chunksX, chunksY;
        float[] scratch;
        Material runtimeMaterial;
        Vector2 noiseOffset;
        float noiseTimer;

        public int LoadedChunkCount => loaded.Count;

        // ---------------------------------------------------------------- Public API

        /// <summary>Clears fog in a circle. strength 1 = fully clear, lower = only thins it (fewer dither pixels).</summary>
        public static void ClearCircleEverywhere(Vector2 worldPos, float radius, float strength = 1f)
        {
            if (Instance != null) Instance.ClearCircle(worldPos, radius, strength);
        }

        public static void ClearLineEverywhere(Vector2 from, Vector2 to, float radius, float strength = 1f)
        {
            float length = Vector2.Distance(from, to);
            float step = Mathf.Max(0.1f, radius * 0.5f);
            int count = Mathf.CeilToInt(length / step);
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

        /// <summary>Fog weight at a point: the smallest zone containing it, else defaultWeight.</summary>
        public float SampleWeight(Vector2 point)
        {
            FogDensityZone best = null;
            float bestArea = float.MaxValue;
            foreach (var zone in FogDensityZone.All)
            {
                if (!zone.Bounds.Contains(point)) continue;
                float area = zone.size.x * zone.size.y;
                if (area < bestArea)
                {
                    best = zone;
                    bestArea = area;
                }
            }
            return Mathf.Max(MinWeight, best != null ? best.weight : defaultWeight);
        }

        public void ClearCircle(Vector2 worldPos, float radius, float strength = 1f) =>
            StampCleared(worldPos, radius / SampleWeight(worldPos), strength);

        // Clears fog into the shared cleared mask (radius already density-adjusted). Regrows like everything else.
        void StampCleared(Vector2 worldPos, float radius, float strength = 1f)
        {
            float rPx = radius * ppu;
            Vector2 center = ToPx(worldPos);
            if (!ChunkRange(center - Vector2.one * rPx, center + Vector2.one * rPx, out int cx0, out int cy0, out int cx1, out int cy1))
                return;

            float edgePx = EdgePx;
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    var chunk = GetChunk(new Vector2Int(cx, cy));
                    if (chunk.cleared == null)
                    {
                        int n = chunk.rect.width * chunk.rect.height;
                        chunk.cleared = new float[n];
                        chunk.clearedAt = new float[n];
                        for (int i = 0; i < n; i++) chunk.cleared[i] = 1f;
                    }
                    bool lowered = Stamp(chunk.cleared, chunk.rect, center, rPx, edgePx, chunk.clearedAt, Time.time, 1f - Mathf.Clamp01(strength));
                    if (!chunk.regrowing)
                    {
                        chunk.regrowing = true;
                        regrowingChunks.Add(chunk);
                    }
                    if (lowered && chunk.view != null) chunk.dirty = true;
                }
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

            ppu = 1f / Mathf.Max(0.01f, pixelSize);
            worldW = Mathf.CeilToInt(worldSize.x * ppu - 0.001f);
            worldH = Mathf.CeilToInt(worldSize.y * ppu - 0.001f);
            chunkW = Mathf.Max(1, Mathf.CeilToInt(chunkSize.x * ppu - 0.001f));
            chunkH = Mathf.Max(1, Mathf.CeilToInt(chunkSize.y * ppu - 0.001f));
            chunksX = Mathf.CeilToInt((float)worldW / chunkW);
            chunksY = Mathf.CeilToInt((float)worldH / chunkH);

            if (fogMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader != null) runtimeMaterial = new Material(shader) { name = "Fog (runtime)" };
            }
        }

        void OnDestroy()
        {
            foreach (var chunk in loaded) DestroyView(chunk.view);
            foreach (var view in pool) DestroyView(view);
            loaded.Clear();
            pool.Clear();
            if (runtimeMaterial != null) Destroy(runtimeMaterial);
            if (Instance == this) Instance = null;
        }

        void LateUpdate()
        {
            UpdateLoadedChunks();
            UpdateReveals();
            UpdatePlayerClear();
            UpdateLights();
            UpdateNoise();
            UpdateRegrowth();

            foreach (var chunk in loaded)
                if (chunk.dirty) Redraw(chunk);
        }

        // ---------------------------------------------------------------- Streaming

        void UpdateLoadedChunks()
        {
            wanted.Clear();
            Camera cam = viewCamera != null ? viewCamera : Camera.main;
            if (cam != null)
            {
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

            for (int i = loaded.Count - 1; i >= 0; i--)
                if (!wanted.Contains(loaded[i].coord)) Unload(loaded[i], i);

            foreach (var coord in wanted)
            {
                var chunk = GetChunk(coord);
                if (chunk.view == null) Load(chunk);
            }
        }

        Chunk GetChunk(Vector2Int coord)
        {
            if (chunks.TryGetValue(coord, out var chunk)) return chunk;
            int x = coord.x * chunkW, y = coord.y * chunkH;
            chunk = new Chunk
            {
                coord = coord,
                rect = new RectInt(x, y, Mathf.Min(chunkW, worldW - x), Mathf.Min(chunkH, worldH - y))
            };
            chunks.Add(coord, chunk);
            return chunk;
        }

        void Load(Chunk chunk)
        {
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
            view.go.transform.position = (Vector3)(worldOrigin + (Vector2)chunk.rect.position * pixelSize) + Vector3.forward * transform.position.z;
            view.renderer.sortingOrder = sortingOrder;
            view.go.SetActive(true);

            chunk.view = view;
            chunk.dirty = true;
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
            var texture = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Fog Chunk"
            };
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

        void UpdateReveals()
        {
            float step = Time.deltaTime / Mathf.Max(0.01f, revealFadeTime);
            foreach (var reveal in reveals)
            {
                if (reveal.progress >= 1f) continue;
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

        void UpdateLights()
        {
            foreach (var light in FogLight.All)
            {
                Vector2 pos = light.transform.position;
                float radius = Mathf.Max(0f, light.radius);
                if (light.affectedByDensity) radius /= SampleWeight(pos);
                if (light.tracked && (pos - light.trackedPos).sqrMagnitude <= 0.0025f && Mathf.Abs(radius - light.trackedRadius) <= 0.01f)
                    continue;

                if (light.tracked) MarkDirtyCircle(light.trackedPos, light.trackedRadius);
                light.trackedPos = pos;
                light.trackedRadius = radius;
                light.tracked = true;
                MarkDirtyCircle(pos, radius);
            }
        }

        void UpdateNoise()
        {
            if (noiseStrength <= 0f || noiseDrift == Vector2.zero || noiseFrameRate <= 0f) return;
            noiseTimer += Time.deltaTime;
            float interval = 1f / noiseFrameRate;
            if (noiseTimer < interval) return;
            noiseOffset += noiseDrift * (Mathf.Floor(noiseTimer / interval) * interval);
            noiseTimer %= interval;
            foreach (var chunk in loaded) chunk.dirty = true;
        }

        // Raises shot-cleared fog back toward full. Runs on every chunk with cleared fog, loaded or not.
        void UpdateRegrowth()
        {
            if (!regrow || regrowingChunks.Count == 0) return;
            regrowTimer += Time.deltaTime;
            if (regrowTimer < 1f / Mathf.Max(1f, regrowTickRate)) return;
            float step = regrowTimer / Mathf.Max(0.1f, regrowTime);
            regrowTimer = 0f;
            float clearedBefore = Time.time - regrowDelay;

            for (int c = regrowingChunks.Count - 1; c >= 0; c--)
            {
                var chunk = regrowingChunks[c];
                var values = chunk.cleared;
                var times = chunk.clearedAt;
                bool changed = false, done = true;
                for (int i = 0; i < values.Length; i++)
                {
                    if (values[i] >= 1f) continue;
                    if (times[i] > clearedBefore)
                    {
                        done = false;
                        continue;
                    }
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

        void MarkDirty(Vector2 minPx, Vector2 maxPx)
        {
            if (!ChunkRange(minPx, maxPx, out int cx0, out int cy0, out int cx1, out int cy1)) return;
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                    if (chunks.TryGetValue(new Vector2Int(cx, cy), out var chunk) && chunk.view != null)
                        chunk.dirty = true;
        }

        // ---------------------------------------------------------------- Drawing

        void Redraw(Chunk chunk)
        {
            chunk.dirty = false;
            var view = chunk.view;
            var r = chunk.rect;
            int n = r.width * r.height;
            float edgePx = EdgePx;

            if (scratch == null || scratch.Length < n) scratch = new float[n];
            if (chunk.cleared != null) System.Array.Copy(chunk.cleared, scratch, n);
            else for (int i = 0; i < n; i++) scratch[i] = 1f;

            foreach (var light in FogLight.All)
                if (light.tracked && CircleTouches(r, light.trackedPos, light.trackedRadius))
                    Stamp(scratch, r, ToPx(light.trackedPos), light.trackedRadius * ppu, edgePx);

            chunkReveals.Clear();
            foreach (var reveal in reveals)
            {
                if (reveal.progress <= 0f) continue;
                Rect b = reveal.Bounds;
                Vector2 min = ToPx(b.min), max = ToPx(b.max);
                if (max.x > r.xMin && min.x < r.xMax && max.y > r.yMin && min.y < r.yMax) chunkReveals.Add(reveal);
            }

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
                    Vector2 world = worldOrigin + new Vector2(gx + 0.5f, gy + 0.5f) * pixelSize;

                    float v = scratch[i];
                    if (v > 0f)
                        foreach (var reveal in chunkReveals)
                            v = Mathf.Min(v, RevealFog(reveal, world));

                    // Ordered dither: fog stays only where its value beats this pixel's threshold.
                    float threshold = (Bayer[(gy & 3) * 4 + (gx & 3)] + 0.5f) / 16f;
                    if (v <= threshold)
                    {
                        view.pixels[i] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color c = baseColor;
                    if (noiseStrength > 0f)
                    {
                        float noise = Mathf.PerlinNoise(world.x * noiseScale + noiseOffset.x * noiseScale + 1000f,
                                                        world.y * noiseScale + noiseOffset.y * noiseScale + 1000f);
                        if (steps > 1) noise = Mathf.Min(steps - 1, Mathf.Floor(noise * steps)) / (steps - 1);
                        c = Color.Lerp(baseColor, noiseColor, noise * noiseStrength);
                    }
                    Color32 c32 = c;
                    c32.a = alpha;
                    view.pixels[i] = c32;
                }
            }
            view.texture.SetPixels32(view.pixels);
            view.texture.Apply(false);
        }

        // Lowers fog values inside a circle; the outer edgePx is a 0-1 ramp that the dither turns into a pattern.
        // 'area' is the pixel rect that 'target' covers. If stampTimes is given, touched pixels record 'now'.
        // Returns true if any fog value actually went down (so the chunk needs redrawing).
        // 'floor' is the lowest fog value this stamp can leave (1 - strength).
        static bool Stamp(float[] target, RectInt area, Vector2 centerPx, float rPx, float edgePx, float[] stampTimes = null, float now = 0f, float floor = 0f)
        {
            int xMin = Mathf.Max(area.xMin, Mathf.FloorToInt(centerPx.x - rPx));
            int xMax = Mathf.Min(area.xMax - 1, Mathf.CeilToInt(centerPx.x + rPx));
            int yMin = Mathf.Max(area.yMin, Mathf.FloorToInt(centerPx.y - rPx));
            int yMax = Mathf.Min(area.yMax - 1, Mathf.CeilToInt(centerPx.y + rPx));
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
                    int i = (y - area.yMin) * area.width + (x - area.xMin);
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

        // Fog left by an oval clearing at a point: 0 inside, ramping to 1 across a dithered edge at its rim.
        float RevealFog(Reveal reveal, Vector2 world)
        {
            float t = Mathf.SmoothStep(0f, 1f, reveal.progress);
            Vector2 r = reveal.radii * t;
            float minR = Mathf.Min(r.x, r.y);
            if (minR <= 0.0001f) return 1f;
            Vector2 d = world - reveal.center;
            float q = Mathf.Sqrt(d.x * d.x / (r.x * r.x) + d.y * d.y / (r.y * r.y));
            float edge = Mathf.Clamp(revealEdge / minR, 0.0001f, 0.6f);
            return Mathf.Clamp01((q - (1f - edge)) / edge);
        }

        // ---------------------------------------------------------------- Helpers

        float EdgePx => Mathf.Max(0.01f, ditherEdge * ppu);

        Vector2 ToPx(Vector2 world) => (world - worldOrigin) * ppu;

        bool CircleTouches(RectInt rectPx, Vector2 worldPos, float radius)
        {
            Vector2 c = ToPx(worldPos);
            float r = radius * ppu;
            return c.x + r > rectPx.xMin && c.x - r < rectPx.xMax && c.y + r > rectPx.yMin && c.y - r < rectPx.yMax;
        }

        bool ChunkRange(Vector2 minPx, Vector2 maxPx, out int cx0, out int cy0, out int cx1, out int cy1)
        {
            cx0 = Mathf.Max(0, Mathf.FloorToInt(minPx.x / chunkW));
            cy0 = Mathf.Max(0, Mathf.FloorToInt(minPx.y / chunkH));
            cx1 = Mathf.Min(chunksX - 1, Mathf.FloorToInt(maxPx.x / chunkW));
            cy1 = Mathf.Min(chunksY - 1, Mathf.FloorToInt(maxPx.y / chunkH));
            return cx0 <= cx1 && cy0 <= cy1;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 0.5f, 0.6f, 0.6f);
            Gizmos.DrawWireCube(worldOrigin + worldSize * 0.5f, worldSize);
            if (chunkSize.x <= 0f || chunkSize.y <= 0f) return;
            Gizmos.color = new Color(0.5f, 0.5f, 0.6f, 0.2f);
            for (float x = chunkSize.x; x < worldSize.x; x += chunkSize.x)
                Gizmos.DrawLine(worldOrigin + new Vector2(x, 0f), worldOrigin + new Vector2(x, worldSize.y));
            for (float y = chunkSize.y; y < worldSize.y; y += chunkSize.y)
                Gizmos.DrawLine(worldOrigin + new Vector2(0f, y), worldOrigin + new Vector2(worldSize.x, y));
        }
    }
}
