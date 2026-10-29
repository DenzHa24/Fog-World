using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FogWorld.Fog
{
    /// <summary>
    /// Keeps a circle of fog clear for as long as it's enabled (lamps, torches, lit rooms).
    /// Unlike shots it doesn't clear permanently: move or disable it and the fog comes back.
    /// If a Light2D is on the same object, its outer radius can be kept in sync with the fog radius.
    ///
    /// [ExecuteAlways] makes OnEnable/Update/OnValidate run in the editor too (not just in Play mode),
    /// so the Light2D radius updates live while you drag the Radius field. Code that should only
    /// happen in Play mode is guarded with Application.isPlaying.
    /// </summary>
    [ExecuteAlways]
    public class FogLight : MonoBehaviour
    {
        // Registry of active lights, read by FogOfWar (same pattern as FogDensityZone.All).
        internal static readonly List<FogLight> All = new List<FogLight>();

        [Tooltip("Radius of fog kept clear, in world units (includes the dithered edge).")]
        public float radius = 8f;
        [Tooltip("Divide the radius by the fog weight at this light, like shots and the player's circle.")]
        public bool affectedByDensity = false;
        [Tooltip("If a Light2D is on this object, keep its outer radius equal to the fog radius.")]
        public bool syncLight2D = true;

        // Tracked by FogOfWar so it only redraws chunks when the light changes.
        // These are written by FogOfWar, not by this class: they remember where/how big the light was
        // last time the fog was drawn, so FogOfWar can tell when it moved or resized.
        internal bool tracked;
        internal Vector2 trackedPos;
        internal float trackedRadius;

        Light2D light2D;

        void OnEnable()
        {
            if (Application.isPlaying) All.Add(this);
            SyncLight();
        }

        void OnDisable()
        {
            if (!Application.isPlaying) return;
            All.Remove(this);

            // The circle this light was keeping clear must be redrawn as fog again.
            if (tracked && FogOfWar.Instance != null) FogOfWar.Instance.MarkDirtyCircle(trackedPos, trackedRadius);
            tracked = false;
        }

        // Called by the editor whenever a value is changed in the Inspector.
        void OnValidate() => SyncLight();

        void Update()
        {
            if (syncLight2D) SyncLight();
        }

        void SyncLight()
        {
            if (!syncLight2D) return;
            if (light2D == null) light2D = GetComponent<Light2D>();

            // Approximately: never compare floats with == (rounding error). Only assigning when it actually
            // differs also avoids marking the scene as modified every frame in the editor.
            if (light2D != null && !Mathf.Approximately(light2D.pointLightOuterRadius, radius))
                light2D.pointLightOuterRadius = radius;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.4f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
