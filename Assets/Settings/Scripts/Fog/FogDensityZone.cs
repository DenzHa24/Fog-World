using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.Fog
{
    /// <summary>
    /// Sets how thick the fog is inside a rectangle. Independent of rooms: place and size it anywhere.
    /// Weight only changes how much fog gets cleared (every clear radius is divided by it), never how the fog looks.
    /// Zones have hard edges. Where zones overlap, the smallest one wins, so you can nest a zone inside another.
    /// Anywhere outside every zone uses FogOfWar.defaultWeight.
    /// </summary>
    public class FogDensityZone : MonoBehaviour
    {
        // Self-registering list of active zones (a simple "registry" pattern): each zone adds itself when
        // enabled and removes itself when disabled, so FogOfWar can loop over them without FindObjectsOfType.
        // 'internal' = visible to other scripts in this assembly only.
        internal static readonly List<FogDensityZone> All = new List<FogDensityZone>();

        public Vector2 size = new Vector2(32f, 18f);
        [Tooltip("Higher = thicker fog: shots, the player and density-affected lights clear less. 1 = normal.")]
        [Min(0.05f)] public float weight = 1f;

        /// <summary>World-space rectangle, centered on this object's position.</summary>
        public Rect Bounds => new Rect((Vector2)transform.position - size * 0.5f, size);

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        // Editor-only outline. Color shifts from blue (thin fog) to purple (thick fog, weight 2 or more).
        void OnDrawGizmos()
        {
            float thickness = Mathf.Clamp01(weight / 2f);
            Gizmos.color = new Color(0.4f + 0.4f * thickness, 0.4f, 0.9f - 0.5f * thickness, 0.5f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
