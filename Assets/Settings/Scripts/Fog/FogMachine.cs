using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.Fog
{
    /// <summary>
    /// Sprays fog: cleared fog within Radius (shot holes, the player's trail) comes back after a short delay, much
    /// faster than normal regrowth. The player's own circle and FogLights still win, but the machine keeps pushing at their edges,
    /// so those edges churn wherever they meet its spray. FogOfWar does the work; this just holds the settings.
    /// </summary>
    public class FogMachine : MonoBehaviour
    {
        // Registry of active machines, read by FogOfWar (same pattern as FogLight.All).
        internal static readonly List<FogMachine> All = new List<FogMachine>();

        [Tooltip("Radius of the spray, in world units (includes its soft rim).")]
        [Min(0f)] public float radius = 5f;
        [Tooltip("Seconds freshly cleared fog (a shot) stays clear before the machine starts filling it back in.")]
        [Min(0f)] public float refillDelay = 0.5f;
        [Tooltip("Seconds to fill a fully cleared spot back to full fog.")]
        [Min(0.01f)] public float refillTime = 1f;
        [Tooltip("How hard it pushes fog into the edges of the player's circle and lights (0 = no churn).")]
        [Range(0f, 1f)] public float edgePush = 0.6f;
        [Tooltip("Size of the churning blobs: lower = bigger blobs.")]
        public float churnScale = 0.8f;
        [Tooltip("How fast the churn moves.")]
        public float churnSpeed = 1.5f;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>
        /// Fog to add at a world point that's already partly fogged, at a given (stepped) time. Strongest at the
        /// center, fading out across 'edge' at the rim.
        /// </summary>
        internal float PushAt(Vector2 world, float time, float edge)
        {
            float distance = Vector2.Distance(world, transform.position);
            if (distance > radius) return 0f;
            float band = Mathf.Max(0.01f, Mathf.Min(edge, radius * 0.5f));
            float falloff = 1f - Mathf.Clamp01((distance - (radius - band)) / band);
            // +1000 keeps Perlin away from its poorly behaved origin.
            float churn = Mathf.PerlinNoise(world.x * churnScale + time * churnSpeed + 1000f, world.y * churnScale - time * churnSpeed * 0.7f + 1000f);
            return edgePush * falloff * churn;
        }

        /// <summary>One refill step for a pixel: up by 'step', but never past 'full' (the spray's strength there).</summary>
        public static float Refilled(float fog, float full, float step) => fog >= full ? fog : Mathf.Min(full, fog + step);

        /// <summary>Adds machine fog to a pixel. Fully clear pixels (the middle of the player's circle or a light) never change.</summary>
        public static float Push(float fog, float push) => fog <= 0f ? 0f : Mathf.Min(1f, fog + push);

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.6f, 0.6f, 0.75f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
