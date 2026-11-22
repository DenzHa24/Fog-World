using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// One point of a WaypointPath (an invisible child object). Shape decides how the path travels from here to the
    /// next waypoint. Bezier handles are offsets in world units; drag them in the Scene view with the path selected.
    /// </summary>
    public class Waypoint : MonoBehaviour
    {
        [Tooltip("Shape of the segment from this waypoint to the next one.")]
        public SegmentShape shape = SegmentShape.Linear;
        [Tooltip("Bezier only: pulls the curve leaving this waypoint (offset from it).")]
        public Vector2 handleOut = new Vector2(1.5f, 0f);
        [Tooltip("Bezier only: pulls the curve arriving at this waypoint (offset from it). Used when the previous waypoint is Bezier.")]
        public Vector2 handleIn = new Vector2(-1.5f, 0f);
    }
}
