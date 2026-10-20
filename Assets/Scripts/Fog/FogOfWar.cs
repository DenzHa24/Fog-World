using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.Fog
{
    /// <summary>
    /// Placeholder fog of war for one room: a low-res texture over the room.
    /// - A circle around the player is always visible.
    /// - Shots permanently clear fog (see ClearCircleEverywhere / ClearLineEverywhere).
    /// - Reveal() fades the whole room's fog out (room cleared).
    /// Fog Weight scales every clear radius down: higher weight = thicker fog.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class FogOfWar : MonoBehaviour
    {
        static readonly List<FogOfWar> Active = new List<FogOfWar>();

        public Vector2 size = new Vector2(32f, 18f);
        public int pixelsPerUnit = 4;
        public Color fogColor = new Color(0.07f, 0.07f, 0.09f, 1f);
        [Tooltip("Keep at 1: in linear color space even a few percent of see-through is very visible.")]
        [Range(0f, 1f)] public float maxAlpha = 1f;
        [Tooltip("Higher = thicker fog. All clear radii are divided by this. 0 disables fog for the room.")]
        public float fogWeight = 1f;
        public float playerClearRadius = 3.5f;
        [Tooltip("Width of the soft edge around cleared areas, in world units.")]
        public float edgeSoftness = 1f;
        public float revealFadeTime = 0.8f;
        public Transform player;

        Texture2D texture;
        SpriteRenderer spriteRenderer;
        byte[] permanent;   // 255 = full fog, 0 = cleared
        Color32[] pixels;
        int width, height;
        bool dirty = true;
        bool revealing;
        float fade = 1f;
        Vector2 lastPlayerPos = new Vector2(float.MaxValue, float.MaxValue);

        public bool IsRevealed => revealing;

        void Awake()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            width = Mathf.CeilToInt(size.x * pixelsPerUnit);
            height = Mathf.CeilToInt(size.y * pixelsPerUnit);

            texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = name + " Fog"
            };
            permanent = new byte[width * height];
            for (int i = 0; i < permanent.Length; i++) permanent[i] = 255;
            pixels = new Color32[width * height];

            spriteRenderer.sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
            spriteRenderer.color = Color.white;
            spriteRenderer.enabled = fogWeight > 0f;
        }

        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);

        void OnDestroy()
        {
            if (texture != null) Destroy(texture);
        }

        public static void ClearCircleEverywhere(Vector2 worldPos, float radius)
        {
            foreach (var fog in Active) fog.ClearCircle(worldPos, radius);
        }

        public static void ClearLineEverywhere(Vector2 from, Vector2 to, float radius)
        {
            float length = Vector2.Distance(from, to);
            float step = Mathf.Max(0.1f, radius * 0.5f);
            int count = Mathf.CeilToInt(length / step);
            for (int i = 0; i <= count; i++)
                ClearCircleEverywhere(Vector2.Lerp(from, to, count == 0 ? 0f : (float)i / count), radius);
        }

        Rect WorldRect => new Rect((Vector2)transform.position - size * 0.5f, size);

        public void ClearCircle(Vector2 worldPos, float radius)
        {
            if (fogWeight <= 0f || revealing) return;
            float r = radius / fogWeight;
            Rect rect = WorldRect;
            if (worldPos.x + r < rect.xMin || worldPos.x - r > rect.xMax || worldPos.y + r < rect.yMin || worldPos.y - r > rect.yMax)
                return;

            Stamp(worldPos, r, permanent);
            dirty = true;
        }

        /// <summary>Fades out all fog in this room.</summary>
        public void Reveal() => revealing = true;

        // Lowers fog values inside a soft circle. Writes into 'target' (permanent mask or the pixel buffer).
        void Stamp(Vector2 worldPos, float radius, byte[] target)
        {
            Vector2 local = (worldPos - WorldRect.min) * pixelsPerUnit;
            float rPx = radius * pixelsPerUnit;
            float softPx = Mathf.Max(0.01f, edgeSoftness * pixelsPerUnit);
            int xMin = Mathf.Max(0, Mathf.FloorToInt(local.x - rPx));
            int xMax = Mathf.Min(width - 1, Mathf.CeilToInt(local.x + rPx));
            int yMin = Mathf.Max(0, Mathf.FloorToInt(local.y - rPx));
            int yMax = Mathf.Min(height - 1, Mathf.CeilToInt(local.y + rPx));

            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), local);
                    if (d > rPx) continue;
                    byte value = (byte)(Mathf.Clamp01((d - (rPx - softPx)) / softPx) * 255f);
                    int i = y * width + x;
                    if (value < target[i]) target[i] = value;
                }
            }
        }

        byte[] scratch;

        void LateUpdate()
        {
            if (fogWeight <= 0f) return;

            if (revealing)
            {
                fade = Mathf.MoveTowards(fade, 0f, Time.deltaTime / Mathf.Max(0.01f, revealFadeTime));
                if (fade <= 0f)
                {
                    spriteRenderer.enabled = false;
                    enabled = false;
                    return;
                }
                dirty = true;
            }

            Vector2 playerPos = player != null ? (Vector2)player.position : lastPlayerPos;
            if ((playerPos - lastPlayerPos).sqrMagnitude > 0.0025f) dirty = true;
            if (!dirty) return;
            lastPlayerPos = playerPos;
            dirty = false;

            if (scratch == null) scratch = new byte[permanent.Length];
            System.Array.Copy(permanent, scratch, permanent.Length);
            if (player != null) Stamp(playerPos, playerClearRadius / fogWeight, scratch);

            Color32 c = fogColor;
            float alphaScale = maxAlpha * fade;
            for (int i = 0; i < scratch.Length; i++)
            {
                c.a = (byte)(scratch[i] * alphaScale);
                pixels[i] = c;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 0.5f, 0.6f, 0.5f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
