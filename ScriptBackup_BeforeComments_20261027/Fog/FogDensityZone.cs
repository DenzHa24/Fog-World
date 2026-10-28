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
        internal static readonly List<FogDensityZone> All = new List<FogDensityZone>();

        public Vector2 size = new Vector2(32f, 18f);
        [Tooltip("Higher = thicker fog: shots, the player and density-affected lights clear less. 1 = normal.")]
        [Min(0.05f)] public float weight = 1f;

        public Rect Bounds => new Rect((Vector2)transform.position - size * 0.5f, size);

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void OnDrawGizmos()
        {
            float t = Mathf.Clamp01(weight / 2f);
            Gizmos.color = new Color(0.4f + 0.4f * t, 0.4f, 0.9f - 0.5f * t, 0.5f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
