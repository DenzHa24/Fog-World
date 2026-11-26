using FogWorld.Enemies;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Moves a prop (sawblade) around a looping WaypointPath at a steady speed. With no path it stays put.
    /// While the grappling hook holds it, it stops; once let go it heads straight back to where it left the path.
    /// Keep the path OUTSIDE this object (a sibling), or the path would move with it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PathMover : MonoBehaviour
    {
        // Closer than this to its path point counts as back on the path.
        const float OnPathDistance = 0.05f;

        [Tooltip("The loop to follow. Empty = stay in place.")]
        public WaypointPath path;
        [Tooltip("Speed along the path (and back to it), in world units per second.")]
        public float speed = 3f;

        Rigidbody2D body;
        Grappleable grapple; // Optional.
        float progress;      // Distance along the path.

        void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            grapple = GetComponent<Grappleable>();
            if (path == null) return;
            path.Bake();
            progress = path.ClosestDistance(body.position);
        }

        void FixedUpdate()
        {
            if (path == null || path.Length <= 0f) return;
            if (grapple != null && grapple.IsHooked) return;

            float step = speed * Time.fixedDeltaTime;
            Vector2 onPath = path.Evaluate(progress);
            if (Vector2.Distance(body.position, onPath) > OnPathDistance)
            {
                body.MovePosition(Vector2.MoveTowards(body.position, onPath, step)); // Knocked off: return first.
                return;
            }
            progress = path.Wrap(progress + step);
            body.MovePosition(path.Evaluate(progress));
        }
    }
}
