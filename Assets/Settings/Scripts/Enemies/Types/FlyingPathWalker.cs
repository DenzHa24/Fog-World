using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Flies a looping WaypointPath forever at a steady speed, following its exact shape (straight, Bezier or curved).
    /// Ignores the player; only hurts by contact. Knocked off the path, it flies back to the closest point (around
    /// walls if needed) and carries on from there. Where the path itself runs through a wall, it detours around it to
    /// the next clear point. If a point still can't be reached, it skips further along the path.
    /// </summary>
    [RequireComponent(typeof(FlyingMotor))]
    public class FlyingPathWalker : Enemy
    {
        [Header("Path")]
        [Tooltip("The loop to fly. Empty = a WaypointPath among this object's children.")]
        public WaypointPath path;
        [Tooltip("Speed along the path, in world units per second.")]
        public float pathSpeed = 3f;
        [Tooltip("Further than this from its path point = knocked off: fly back before continuing.")]
        public float offPathDistance = 0.75f;

        protected override bool ReactsToPlayer => false;

        // Returning to the path without getting this much closer for Stuck Time = stuck: skip ahead along the path.
        const float ReturnProgressMargin = 0.1f;
        const float StuckTime = 1.5f;
        const float SkipWhenStuck = 1f;
        // Spacing of the checks when looking along the path for the next point clear of walls.
        const float ClearScanStep = 0.25f;
        // Extra room around the body when deciding whether a path point is clear of walls.
        const float ClearanceMargin = 0.1f;

        FlyingMotor motor;
        float progress;
        bool returning;
        float bestReturnDistance;
        float lastReturnProgressTime;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<FlyingMotor>();
            if (path == null) path = GetComponentInChildren<WaypointPath>();
            if (path != null)
            {
                path.Bake();
                progress = path.ClosestDistance(Position);
            }
        }

        protected override void Tick(float dt)
        {
            if (path == null || path.Length <= 0f)
            {
                motor.Hover(dt);
                return;
            }

            Vector2 position = Position;
            Vector2 onPath = path.Evaluate(progress);
            if (!returning && Vector2.Distance(position, onPath) > offPathDistance) StartReturning();

            if (returning)
            {
                // Never aim for a point inside a wall: jump ahead to where the path comes back out.
                if (Blocked(path.Evaluate(progress))) progress = NextClearProgress(progress);
                onPath = path.Evaluate(progress);
                motor.FlyToward(onPath, dt);
                float distance = Vector2.Distance(position, onPath);
                if (distance <= offPathDistance * 0.5f)
                {
                    returning = false;
                    return;
                }

                // Not getting any closer (the point is inside a wall, or out of reach): rejoin further along instead.
                if (distance < bestReturnDistance - ReturnProgressMargin)
                {
                    bestReturnDistance = distance;
                    lastReturnProgressTime = Time.time;
                }
                else if (Time.time - lastReturnProgressTime > StuckTime)
                {
                    progress = NextClearProgress(progress + SkipWhenStuck);
                    bestReturnDistance = float.PositiveInfinity;
                    lastReturnProgressTime = Time.time;
                    motor.Invalidate();
                }
                return;
            }

            // On the path: move exactly along it, unless the next stretch runs into a wall; then detour around it
            // to the next clear point (StartReturning picks it and flies there with pathfinding).
            float next = path.Wrap(progress + pathSpeed * dt);
            if (Blocked(path.Evaluate(next)))
            {
                StartReturning();
                return;
            }
            progress = next;
            Body.linearVelocity = (path.Evaluate(progress) - position) / dt;
        }

        void StartReturning()
        {
            returning = true;
            progress = NextClearProgress(path.ClosestDistance(Position));
            bestReturnDistance = float.PositiveInfinity;
            lastReturnProgressTime = Time.time;
            motor.Invalidate();
        }

        /// <summary>True if the walker's body wouldn't fit at this point (it's inside or touching a wall).</summary>
        bool Blocked(Vector2 point) => Physics2D.OverlapCircle(point, BodyRadius, motor.obstacleMask) != null;

        /// <summary>The first distance at or after <paramref name="from"/> where the path is clear of walls.</summary>
        float NextClearProgress(float from)
        {
            for (float d = 0f; d < path.Length; d += ClearScanStep)
                if (!Blocked(path.Evaluate(from + d))) return path.Wrap(from + d);
            return from; // The whole path is blocked; nothing better to aim for.
        }

        // Full body radius plus a margin: a point the body only just touches a wall at can't actually be reached.
        float BodyRadius => (MainCollider != null ? Mathf.Max(MainCollider.bounds.extents.x, MainCollider.bounds.extents.y) : 0.3f) + ClearanceMargin;

        protected override void OnResumed()
        {
            if (path != null && Vector2.Distance(Position, path.Evaluate(progress)) > offPathDistance) StartReturning();
        }

        protected override void OnReset()
        {
            returning = false;
            if (path != null) progress = path.ClosestDistance(Position);
        }
    }
}
