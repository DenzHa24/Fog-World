using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Walks a looping WaypointPath forever, jumping wherever the next point is higher or across a gap.
    /// Ignores the player; only hurts by contact. Knocked off the path (or stuck), it heads back to the closest point.
    /// Gravity means it can't follow the exact shape of curves in the air: it walks/jumps from point to point.
    /// </summary>
    [RequireComponent(typeof(GroundMotor))]
    public class GroundPathWalker : Enemy
    {
        // How far along the path the target is pushed each time the walker reaches it.
        const float ProgressStep = 0.25f;
        // Seconds without reaching the next point before it gives up on it and rejoins the path elsewhere.
        const float StuckTime = 3f;
        // How far along the path it skips when stuck.
        const float SkipWhenStuck = 1f;

        [Header("Path")]
        [Tooltip("The loop to walk. Empty = a WaypointPath among this object's children.")]
        public WaypointPath path;
        [Tooltip("Counts as having reached a path point within this horizontal distance.")]
        public float reachDistance = 0.5f;
        [Tooltip("Further than this from its current path point = knocked off: head back to the closest point.")]
        public float offPathDistance = 3f;

        protected override bool ReactsToPlayer => false;

        GroundMotor motor;
        float progress;      // Distance along the path of the point being walked to.
        float lastProgressTime;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<GroundMotor>();
            if (path == null) path = GetComponentInChildren<WaypointPath>();
            if (path != null) path.Bake();
            Rejoin();
        }

        protected override void Tick(float dt)
        {
            if (path == null || path.Length <= 0f)
            {
                motor.Stop(dt);
                return;
            }

            Vector2 position = Position;
            Vector2 target = path.Evaluate(progress);
            if (Vector2.Distance(position, target) > offPathDistance)
            {
                Rejoin();
                target = path.Evaluate(progress);
            }
            else if (Time.time - lastProgressTime > StuckTime)
            {
                // Can't reach this point (blocked, or too high): skip past it rather than retrying it forever.
                progress = path.Wrap(progress + SkipWhenStuck);
                lastProgressTime = Time.time;
                target = path.Evaluate(progress);
            }

            // Reached: advance to the next point (several steps if the path doubles back nearby).
            for (int i = 0; i < 40 && Reached(target, position); i++)
            {
                progress = path.Wrap(progress + ProgressStep);
                target = path.Evaluate(progress);
                lastProgressTime = Time.time;
            }

            motor.MoveToward(target, dt, reachDistance * 0.5f);
        }

        bool Reached(Vector2 target, Vector2 position)
        {
            float dy = target.y - position.y;
            // Points high in the air can't be touched, only passed under, and points below (it's standing on
            // something above the path) can't be reached either, so only the horizontal position really counts.
            return Mathf.Abs(target.x - position.x) <= reachDistance && dy <= motor.jumpHeight + 0.5f;
        }

        /// <summary>Picks up the path again from the point closest to where it is now.</summary>
        void Rejoin()
        {
            if (path != null) progress = path.ClosestDistance(Position);
            lastProgressTime = Time.time;
        }

        protected override void OnResumed() => lastProgressTime = Time.time;
        protected override void OnReset() => Rejoin();
    }
}
