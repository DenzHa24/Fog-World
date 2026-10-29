using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Short-lived placeholder line showing a hitscan shot. Fades out, then destroys itself.</summary>
    [RequireComponent(typeof(LineRenderer))]
    public class Tracer : MonoBehaviour
    {
        const float Lifetime = 0.09f;
        const int SortingOrder = 110; // above the fog
        const float EndWidthScale = 0.5f; // Line tapers to half width at the far end.

        LineRenderer line;
        Color color;
        float age; // Seconds since spawned.

        /// <summary>Creates a tracer line from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public static void Spawn(Material material, Vector2 from, Vector2 to, Color color, float width)
        {
            var tracerObject = new GameObject("Tracer");

            var line = tracerObject.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = width;
            line.endWidth = width * EndWidthScale;
            line.sortingOrder = SortingOrder;
            line.useWorldSpace = true;

            var tracer = tracerObject.AddComponent<Tracer>();
            tracer.line = line;
            tracer.color = color;
            tracer.SetAlpha(1f);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }
            // Fade linearly from fully visible to invisible over the lifetime.
            SetAlpha(1f - age / Lifetime);
        }

        /// <summary>Applies the base color with its alpha multiplied by <paramref name="alpha"/>.</summary>
        void SetAlpha(float alpha)
        {
            Color faded = color;
            faded.a *= alpha;
            line.startColor = faded;
            line.endColor = faded;
        }
    }
}
