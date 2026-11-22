using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>How the path travels from one waypoint to the next.</summary>
    public enum SegmentShape
    {
        /// <summary>Straight line.</summary>
        Linear,
        /// <summary>Cubic Bezier bent by this waypoint's Handle Out and the next waypoint's Handle In.</summary>
        Bezier,
        /// <summary>Smooth curve through the waypoints (Catmull-Rom), shaped automatically by the neighbours.</summary>
        Curved,
    }

    /// <summary>
    /// A closed loop of waypoints for path walkers. Each waypoint is an invisible child object with a Waypoint
    /// component, in hierarchy order. Each segment can be straight, Bezier or curved (set on the waypoint it starts
    /// from), mirroring the Linear / Bezier / Auto knot modes of Unity's Splines package.
    ///
    /// The path is "baked" into world-space samples when the game starts, so it can be a child of the enemy that
    /// walks it without moving along with it. Positions along the path are given as a distance travelled from the
    /// first waypoint, wrapping around the loop.
    /// </summary>
    public class WaypointPath : MonoBehaviour
    {
        // Samples per segment; enough for smooth curves and accurate distances.
        const int SamplesPerSegment = 24;

        public Color gizmoColor = new Color(0.4f, 1f, 0.6f, 0.9f);
        [Tooltip("Editor only: the path is drawn red wherever a body this wide (radius) would touch Ground. Walkers get stuck there.")]
        [Min(0f)] public float gizmoClearance = 0.45f;

        readonly List<Vector2> samples = new List<Vector2>();
        readonly List<float> distances = new List<float>(); // Distance along the path at each sample.

        public bool IsBaked { get; private set; }
        public float Length { get; private set; }

        void Awake() => Bake();

        /// <summary>Waypoints in order: direct children with a Waypoint component.</summary>
        public List<Waypoint> GetWaypoints()
        {
            var list = new List<Waypoint>();
            foreach (Transform child in transform)
                if (child.TryGetComponent(out Waypoint waypoint)) list.Add(waypoint);
            return list;
        }

        /// <summary>Freezes the current waypoint positions into world-space samples.</summary>
        public void Bake()
        {
            var waypoints = GetWaypoints();
            var points = new List<Vector2>(waypoints.Count);
            var shapes = new List<SegmentShape>(waypoints.Count);
            var handlesOut = new List<Vector2>(waypoints.Count);
            var handlesIn = new List<Vector2>(waypoints.Count);
            foreach (var w in waypoints)
            {
                points.Add(w.transform.position);
                shapes.Add(w.shape);
                handlesOut.Add(w.handleOut);
                handlesIn.Add(w.handleIn);
            }
            Bake(points, shapes, handlesOut, handlesIn);
        }

        /// <summary>Bakes from plain data (used by Bake and by tests).</summary>
        public void Bake(IList<Vector2> points, IList<SegmentShape> shapes, IList<Vector2> handlesOut, IList<Vector2> handlesIn)
        {
            samples.Clear();
            distances.Clear();
            Length = 0f;
            IsBaked = true;
            int n = points.Count;
            if (n == 0) return;
            if (n == 1)
            {
                samples.Add(points[0]);
                distances.Add(0f);
                return;
            }

            for (int i = 0; i < n; i++)
            {
                int start = i, end = (i + 1) % n;
                for (int s = 0; s < SamplesPerSegment; s++)
                {
                    float t = (float)s / SamplesPerSegment;
                    AddSample(SegmentPoint(points, shapes, handlesOut, handlesIn, start, end, t));
                }
            }
            AddSample(points[0]); // Close the loop.
        }

        void AddSample(Vector2 point)
        {
            if (samples.Count > 0) Length += Vector2.Distance(samples[samples.Count - 1], point);
            samples.Add(point);
            distances.Add(Length);
        }

        /// <summary>Point at parameter t (0..1) of the segment from waypoint <paramref name="a"/> to <paramref name="b"/>.</summary>
        static Vector2 SegmentPoint(IList<Vector2> p, IList<SegmentShape> shapes, IList<Vector2> handlesOut, IList<Vector2> handlesIn,
                                    int a, int b, float t)
        {
            int n = p.Count;
            switch (shapes[a])
            {
                case SegmentShape.Bezier:
                    return Bezier(p[a], p[a] + handlesOut[a], p[b] + handlesIn[b], p[b], t);
                case SegmentShape.Curved:
                    return CatmullRom(p[(a - 1 + n) % n], p[a], p[b], p[(b + 1) % n], t);
                default:
                    return Vector2.Lerp(p[a], p[b], t);
            }
        }

        public static Vector2 Bezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
        }

        /// <summary>Uniform Catmull-Rom between p1 and p2, using p0 and p3 to shape the tangents.</summary>
        public static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }

        /// <summary>Wraps a distance into 0..Length.</summary>
        public float Wrap(float distance) => Length > 0f ? Mathf.Repeat(distance, Length) : 0f;

        /// <summary>World point at a distance along the loop.</summary>
        public Vector2 Evaluate(float distance)
        {
            if (!IsBaked) Bake();
            if (samples.Count == 0) return transform.position;
            if (samples.Count == 1 || Length <= 0f) return samples[0];
            distance = Wrap(distance);

            // Binary search for the sample span containing this distance.
            int lo = 0, hi = distances.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (distances[mid] <= distance) lo = mid;
                else hi = mid;
            }
            float span = distances[hi] - distances[lo];
            float t = span > 0f ? (distance - distances[lo]) / span : 0f;
            return Vector2.Lerp(samples[lo], samples[hi], t);
        }

        /// <summary>Distance along the loop of the path point closest to <paramref name="point"/>.</summary>
        public float ClosestDistance(Vector2 point)
        {
            if (!IsBaked) Bake();
            if (samples.Count < 2) return 0f;
            float bestDistance = 0f, bestSqr = float.PositiveInfinity;
            for (int i = 0; i < samples.Count - 1; i++)
            {
                Vector2 a = samples[i], b = samples[i + 1];
                Vector2 ab = b - a;
                float lengthSqr = ab.sqrMagnitude;
                float t = lengthSqr > 0f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSqr) : 0f;
                float sqr = (a + ab * t - point).sqrMagnitude;
                if (sqr >= bestSqr) continue;
                bestSqr = sqr;
                bestDistance = Mathf.Lerp(distances[i], distances[i + 1], t);
            }
            return bestDistance;
        }

        void OnDrawGizmos()
        {
            // In the editor, draw the live (unbaked) shape so dragging waypoints updates it.
            if (!Application.isPlaying) Bake();
            int groundMask = LayerMask.GetMask("Ground");
            for (int i = 0; i < samples.Count - 1; i++)
            {
                bool blocked = gizmoClearance > 0f && Physics2D.OverlapCircle(samples[i], gizmoClearance, groundMask) != null;
                Gizmos.color = blocked ? Color.red : gizmoColor;
                Gizmos.DrawLine(samples[i], samples[i + 1]);
            }
            Gizmos.color = gizmoColor;
            foreach (var w in GetWaypoints()) Gizmos.DrawWireSphere(w.transform.position, 0.2f);
        }
    }
}
