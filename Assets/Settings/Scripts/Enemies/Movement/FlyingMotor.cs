using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Flight for flying enemies (gravity off). FlyToward goes straight at the target when the way is clear, and
    /// otherwise plans a route around walls with FlightPathfinder, replanning as the target moves.
    /// Accelerates toward a velocity instead of setting it, so knockback and recoil carry.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class FlyingMotor : MonoBehaviour
    {
        // How many path points ahead are checked for a straight shortcut each step.
        const int ShortcutLookahead = 6;

        public float speed = 5f;
        public float acceleration = 20f;
        [Tooltip("Slows down within this distance of the final target instead of overshooting.")]
        public float arriveRadius = 1.5f;

        [Header("Pathfinding")]
        [Tooltip("What it flies around. Usually just Ground.")]
        public LayerMask obstacleMask;
        [Tooltip("Size of the pathfinding grid cells, in world units. Smaller = fits through tighter gaps but costs more.")]
        [Min(0.1f)] public float cellSize = 0.5f;
        [Tooltip("Seconds between route replans while the target moves.")]
        [Min(0.05f)] public float repathInterval = 0.5f;
        [Tooltip("Most grid cells explored per plan. If the target isn't found, it heads for the closest cell reached.")]
        [Min(50)] public int maxSearchNodes = 2500;

        public Rigidbody2D Body { get; private set; }
        public bool HasRoute => route != null && routeIndex < route.Count;

        Collider2D col;
        List<Vector2> route;
        int routeIndex;
        float nextRepath;
        Vector2 routeGoal;

        // Radius of a circle around the enemy, used for clearance checks.
        float Radius => Mathf.Max(col.bounds.extents.x, col.bounds.extents.y) * 0.9f;

        void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
            if (obstacleMask == 0) obstacleMask = LayerMask.GetMask("Ground");
        }

        /// <summary>Flies toward <paramref name="target"/>, around walls if needed, stopping within <paramref name="stopDistance"/>.</summary>
        public void FlyToward(Vector2 target, float dt, float stopDistance = 0f)
        {
            Vector2 position = Body.position;
            if (ClearLine(position, target))
            {
                route = null;
                Steer(target, dt, true, stopDistance);
                return;
            }

            bool goalMoved = (target - routeGoal).sqrMagnitude > cellSize * cellSize * 4f;
            if (route == null || Time.time >= nextRepath || (goalMoved && Time.time >= nextRepath - repathInterval * 0.5f))
                Replan(position, target);

            if (!HasRoute)
            {
                Steer(target, dt, true, stopDistance); // No route at all: push toward it anyway.
                return;
            }
            Vector2 next = NextRoutePoint(position);
            Steer(next, dt, routeIndex >= route.Count - 1, stopDistance);
        }

        /// <summary>Brakes to a hover.</summary>
        public void Hover(float dt) => Body.linearVelocity = Vector2.MoveTowards(Body.linearVelocity, Vector2.zero, acceleration * dt);

        /// <summary>Flies straight away from a point (no pathfinding), e.g. to keep distance.</summary>
        /// <param name="speedScale">Fraction of Speed to flee at (1 = full speed).</param>
        public void FleeFrom(Vector2 point, float dt, float speedScale = 1f)
        {
            Vector2 away = Body.position - point;
            if (away.sqrMagnitude < 0.0001f) away = Vector2.up;
            Vector2 desired = away.normalized * speed * speedScale;
            // Slide along walls rather than pushing into them.
            if (!ClearLine(Body.position, Body.position + away.normalized * 1f)) desired = Vector2.Perpendicular(desired);
            Body.linearVelocity = Vector2.MoveTowards(Body.linearVelocity, desired, acceleration * dt);
        }

        /// <summary>Drops the current route so the next move plans a fresh one (after being knocked around).</summary>
        public void Invalidate()
        {
            route = null;
            nextRepath = 0f;
        }

        /// <summary>True if the enemy's body could fly in a straight line between the points.</summary>
        public bool ClearLine(Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.0001f) return true;
            return !Physics2D.CircleCast(from, Radius, delta / distance, distance, obstacleMask);
        }

        void Replan(Vector2 position, Vector2 target)
        {
            float radius = Radius;
            route = FlightPathfinder.FindPath(position, target, cellSize,
                p => Physics2D.OverlapCircle(p, radius, obstacleMask) != null, maxSearchNodes);
            routeIndex = 0;
            routeGoal = target;
            nextRepath = Time.time + repathInterval;
        }

        Vector2 NextRoutePoint(Vector2 position)
        {
            // Skip ahead to the furthest point we can already fly straight to (smooths the grid's zig-zags).
            int last = Mathf.Min(route.Count - 1, routeIndex + ShortcutLookahead);
            for (int i = last; i > routeIndex; i--)
            {
                if (!ClearLine(position, route[i])) continue;
                routeIndex = i;
                break;
            }
            if ((route[routeIndex] - position).sqrMagnitude < cellSize * cellSize * 0.5f && routeIndex < route.Count - 1)
                routeIndex++;
            return route[routeIndex];
        }

        void Steer(Vector2 point, float dt, bool isFinal, float stopDistance)
        {
            Vector2 toPoint = point - Body.position;
            float distance = toPoint.magnitude;
            float targetSpeed = speed;
            if (isFinal)
            {
                if (distance <= stopDistance) targetSpeed = 0f;
                else if (distance - stopDistance < arriveRadius) targetSpeed = speed * (distance - stopDistance) / arriveRadius;
            }
            Vector2 desired = distance > 0.0001f ? toPoint / distance * targetSpeed : Vector2.zero;
            Body.linearVelocity = Vector2.MoveTowards(Body.linearVelocity, desired, acceleration * dt);
        }

        void OnDrawGizmosSelected()
        {
            if (route == null) return;
            Gizmos.color = Color.cyan;
            for (int i = routeIndex; i < route.Count - 1; i++) Gizmos.DrawLine(route[i], route[i + 1]);
        }
    }
}
