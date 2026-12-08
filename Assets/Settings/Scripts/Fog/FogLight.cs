using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FogWorld.Fog
{
    /// <summary>
    /// Keeps a circle of fog clear for as long as it's enabled (lamps, torches, lit rooms).
    /// Unlike shots it doesn't clear permanently: move it and the fog comes back; disable it and the fog regrows like a shot's clearing.
    /// - Angle below 360 makes a cone (spot light) pointing along the object's up, like a Light2D.
    /// - Blocked By Walls stops the light at walls (rays cast each frame, so moving boxes cast shadows too).
    /// - Strength below 1 only thins the fog to a haze (fog thinners).
    /// If a Light2D is on the same object, its outer radius and cone angle can be kept in sync.
    ///
    /// [ExecuteAlways] makes OnEnable/Update/OnValidate run in the editor too (not just in Play mode),
    /// so the Light2D radius updates live while you drag the Radius field. Code that should only
    /// happen in Play mode is guarded with Application.isPlaying.
    /// </summary>
    [ExecuteAlways]
    public class FogLight : MonoBehaviour
    {
        // Registry of active lights, read by FogOfWar (same pattern as Room.All).
        internal static readonly List<FogLight> All = new List<FogLight>();

        [Tooltip("Radius of fog kept clear, in world units (includes the dithered edge).")]
        public float radius = 8f;
        [Tooltip("Divide the radius by the fog weight at this light, like shots and the player's circle.")]
        public bool affectedByDensity = false;
        [Tooltip("If a Light2D is on this object, keep its outer radius (and cone angle) equal to this light's.")]
        public bool syncLight2D = true;
        [Tooltip("Width of the lit cone in degrees, pointing along this object's up. 360 = full circle.")]
        [Range(1f, 360f)] public float angle = 360f;
        [Tooltip("1 clears fog fully; lower values only thin it (0.5 = a half-see-through haze).")]
        [Range(0f, 1f)] public float strength = 1f;
        [Tooltip("Stop the light at walls instead of shining through them.")]
        public bool blockedByWalls;
        [Tooltip("What counts as a wall. Empty = the Ground layer.")]
        public LayerMask wallMask;

        // Degrees between wall rays.
        const float RaySpacing = 2f;

        // Tracked by FogOfWar so it only redraws chunks when the light changes.
        // These are written by FogOfWar, not by this class: they remember where/how big the light was
        // last time the fog was drawn, so FogOfWar can tell when it moved or resized.
        internal bool tracked;
        internal Vector2 trackedPos;
        internal float trackedRadius;
        internal float trackedAngle;  // Direction the cone points, in degrees (0 = right).
        internal Vector2 trackedDir;  // The same direction as a unit vector, so FogAt needs no trig per pixel.
        internal float[] reach;       // Walled lights: distance to the wall along each ray, spread evenly across the cone.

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

            // Leave what it lit as a regular clearing, so the fog creeps back in instead of snapping back.
            if (tracked && FogOfWar.Instance != null) FogOfWar.Instance.LeaveCleared(this);
            tracked = false;
        }

        /// <summary>Casts the wall rays from pos. Returns true if any reach changed by more than minChange.</summary>
        internal bool CastRays(Vector2 pos, float radius, float pointing, float minChange)
        {
            if (!blockedByWalls)
            {
                bool hadRays = reach != null;
                reach = null;
                return hadRays;
            }
            if (wallMask == 0) wallMask = LayerMask.GetMask("Ground");

            int count = Mathf.CeilToInt(angle / RaySpacing) + 1;
            bool changed = reach == null || reach.Length != count;
            if (changed) reach = new float[count];

            // A lamp mounted on a wall would otherwise hit that wall at distance 0 and light nothing.
            bool startInColliders = Physics2D.queriesStartInColliders;
            Physics2D.queriesStartInColliders = false;
            for (int i = 0; i < count; i++)
            {
                float a = (pointing - angle * 0.5f + angle * i / (count - 1)) * Mathf.Deg2Rad;
                RaycastHit2D hit = Physics2D.Raycast(pos, new Vector2(Mathf.Cos(a), Mathf.Sin(a)), radius, wallMask);
                float distance = hit.collider != null ? hit.distance : radius;
                // Only store real changes, so slow drift adds up against the drawn value instead of hiding frame to frame.
                if (Mathf.Abs(distance - reach[i]) > minChange)
                {
                    changed = true;
                    reach[i] = distance;
                }
            }
            Physics2D.queriesStartInColliders = startInColliders;
            return changed;
        }

        /// <summary>Fog this light leaves at a world point (0 = clear, 1 = untouched), from its last tracked state.</summary>
        internal float FogAt(Vector2 world, float edge)
        {
            Vector2 offset = world - trackedPos;
            if (offset.sqrMagnitude > trackedRadius * trackedRadius) return 1f; // Cheap early out before the rotation.
            // Rotate so the cone points along +x.
            Vector2 local = new Vector2(offset.x * trackedDir.x + offset.y * trackedDir.y, offset.y * trackedDir.x - offset.x * trackedDir.y);
            return ShapeFog(local, trackedRadius, edge, angle, strength, reach);
        }

        /// <summary>
        /// The light's shape on its own, for a point at 'local' relative to the light with the cone pointing along +x:
        /// clear inside, ramping to fog across an 'edge'-wide band at the rim, the cone's sides and any wall it hits.
        /// 'reach' holds wall distances spread evenly across the cone (null = no walls). Never below 1 - strength.
        /// </summary>
        public static float ShapeFog(Vector2 local, float radius, float edge, float coneAngle, float strength, float[] reach)
        {
            float distance = local.magnitude;
            if (distance > radius) return 1f;

            // Edge is capped at half the radius so tiny lights still have a clear middle.
            float band = Mathf.Max(0.01f, Mathf.Min(edge, radius * 0.5f));
            float fog = Mathf.Clamp01((distance - (radius - band)) / band);

            float offAxis = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg; // -180..180
            if (coneAngle < 360f)
            {
                // Distance outside the cone's side, measured along the arc, ramped over the same band. The ramp sits
                // outside the side line: inside it, the cone narrows below the band near its tip and would never be clear.
                float outside = (Mathf.Abs(offAxis) - coneAngle * 0.5f) * Mathf.Deg2Rad * distance;
                fog = Mathf.Max(fog, Mathf.Clamp01(outside / band));
            }

            if (reach != null && reach.Length > 1)
            {
                // Which ray this point sits between, interpolating the wall distance.
                float t = Mathf.Clamp01((offAxis + coneAngle * 0.5f) / coneAngle) * (reach.Length - 1);
                int i = Mathf.Min(reach.Length - 2, (int)t);
                float wall = Mathf.Lerp(reach[i], reach[i + 1], t - i);
                fog = Mathf.Max(fog, Mathf.Clamp01((distance - (wall - band)) / band));
            }

            return Mathf.Max(1f - Mathf.Clamp01(strength), fog);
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
            if (light2D == null) return;
            if (!Mathf.Approximately(light2D.pointLightOuterRadius, radius)) light2D.pointLightOuterRadius = radius;
            if (!Mathf.Approximately(light2D.pointLightOuterAngle, angle))
            {
                light2D.pointLightOuterAngle = angle;
                light2D.pointLightInnerAngle = Mathf.Min(light2D.pointLightInnerAngle, angle);
            }
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.4f, 0.6f);
            if (angle >= 360f)
            {
                Gizmos.DrawWireSphere(transform.position, radius);
                return;
            }
            Vector3 up = transform.up * radius;
            Gizmos.DrawLine(transform.position, transform.position + Quaternion.Euler(0f, 0f, angle * 0.5f) * up);
            Gizmos.DrawLine(transform.position, transform.position + Quaternion.Euler(0f, 0f, -angle * 0.5f) * up);
        }
    }
}
