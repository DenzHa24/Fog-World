using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// Placeholder blast effect: a circle that swells to the explosion's size and fades out, drawn above the fog.
    /// Spawned by explosive Projectiles.
    /// </summary>
    public class ExplosionFlash : MonoBehaviour
    {
        const float Duration = 0.3f;
        const float StartScale = 0.5f;   // Fraction of the full size it starts at.
        const int SortingOrder = 109;     // Above the fog (100), just below bullets (110).

        SpriteRenderer spriteRenderer;
        Color color;
        float fullScale;
        float age;

        /// <summary>Creates a flash covering a circle of <paramref name="radius"/> at <paramref name="position"/>.</summary>
        public static void Spawn(Vector2 position, float radius, Color color, Sprite sprite)
        {
            if (sprite == null || radius <= 0f) return;
            var go = new GameObject("Explosion");
            go.transform.position = position;
            var flash = go.AddComponent<ExplosionFlash>();
            flash.spriteRenderer = go.AddComponent<SpriteRenderer>();
            flash.spriteRenderer.sprite = sprite;
            flash.spriteRenderer.sortingOrder = SortingOrder;
            flash.color = color;
            float spriteSize = Mathf.Max(0.0001f, Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y));
            flash.fullScale = radius * 2f / spriteSize;
            flash.Apply(0f);
        }

        void Update()
        {
            age += Time.deltaTime;
            float t = age / Duration;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            Apply(t);
        }

        void Apply(float t)
        {
            // Swell quickly (ease out), fade steadily.
            float grow = 1f - (1f - t) * (1f - t);
            transform.localScale = Vector3.one * fullScale * Mathf.Lerp(StartScale, 1f, grow);
            Color c = color;
            c.a *= 1f - t;
            spriteRenderer.color = c;
        }
    }
}
