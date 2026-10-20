using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Short-lived placeholder line showing a hitscan shot.</summary>
    [RequireComponent(typeof(LineRenderer))]
    public class Tracer : MonoBehaviour
    {
        const float Lifetime = 0.09f;
        const int SortingOrder = 110; // above the fog

        LineRenderer line;
        Color color;
        float age;

        public static void Spawn(Material material, Vector2 from, Vector2 to, Color color, float width)
        {
            var go = new GameObject("Tracer");
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = width;
            line.endWidth = width * 0.5f;
            line.sortingOrder = SortingOrder;
            line.useWorldSpace = true;
            var tracer = go.AddComponent<Tracer>();
            tracer.line = line;
            tracer.color = color;
            tracer.Apply(1f);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }
            Apply(1f - age / Lifetime);
        }

        void Apply(float alpha)
        {
            Color c = color;
            c.a *= alpha;
            line.startColor = c;
            line.endColor = c;
        }
    }
}
