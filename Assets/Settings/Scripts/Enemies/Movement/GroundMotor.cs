using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Walking and jumping for grounded enemies (shared by chasers, shooters, path walkers, the recoil hunter...).
    /// MoveToward walks at a target and decides on its own when to jump: over walls it can clear, across gaps with
    /// ground on the other side, and up to targets on a higher ledge. It stops at walls too tall and at drops too deep,
    /// unless the target is down there. Accelerates toward a speed instead of setting it, so knockback and recoil carry.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class GroundMotor : MonoBehaviour
    {
        // Height differences smaller than this are walkable without jumping.
        const float StepHeight = 0.35f;
        // Seconds after a jump before another can start (stops double-jumping off the same ground check).
        const float JumpCooldown = 0.25f;
        // How far ahead of the collider walls and gaps are looked for.
        const float LookAhead = 0.35f;
        // Spacing between the landing checks across a gap.
        const float LandingCheckSpacing = 0.5f;

        [Header("Walk")]
        public float moveSpeed = 4f;
        public float groundAcceleration = 40f;
        [Tooltip("Steering in the air. Low = jumps and recoil carry the enemy.")]
        public float airAcceleration = 12f;

        [Header("Jump")]
        [Tooltip("Peak jump height in world units.")]
        public float jumpHeight = 2.6f;
        [Tooltip("Walk off ledges at most this deep, and only when the target is below.")]
        public float maxDropHeight = 5f;

        [Header("Ground")]
        public LayerMask groundMask;
        public float groundCheckDistance = 0.08f;

        public bool IsGrounded { get; private set; }
        public Rigidbody2D Body { get; private set; }
        public Collider2D Collider { get; private set; }

        float lastJumpTime = float.NegativeInfinity;

        float Gravity => Mathf.Abs(Physics2D.gravity.y * Body.gravityScale);
        /// <summary>Upward speed needed to reach Jump Height.</summary>
        public float JumpSpeed => JumpSpeedFor(jumpHeight, Gravity);
        /// <summary>Roughly how far a running jump carries before landing at the same height.</summary>
        public float JumpReach => Gravity > 0f ? moveSpeed * 2f * JumpSpeed / Gravity * 0.85f : 0f;
        float FeetY => Collider.bounds.min.y;

        void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            Collider = GetComponent<Collider2D>();
            if (groundMask == 0) groundMask = LayerMask.GetMask("Ground");
        }

        void FixedUpdate() => RefreshGrounded();

        /// <summary>v = sqrt(2 g h): the launch speed that peaks at height h under gravity g.</summary>
        public static float JumpSpeedFor(float height, float gravity) => Mathf.Sqrt(2f * Mathf.Max(0f, gravity) * Mathf.Max(0f, height));

        public void RefreshGrounded()
        {
            if (Body.linearVelocity.y > 0.1f)
            {
                IsGrounded = false;
                return;
            }
            Bounds b = Collider.bounds;
            var size = new Vector2(b.size.x * 0.9f, 0.05f);
            var origin = new Vector2(b.center.x, b.min.y + 0.03f);
            IsGrounded = Physics2D.BoxCast(origin, size, 0f, Vector2.down, groundCheckDistance + 0.03f, groundMask);
        }

        /// <summary>Walks toward <paramref name="target"/>, jumping when needed. Stops within <paramref name="arriveDistance"/> horizontally.</summary>
        public void MoveToward(Vector2 target, float dt, float arriveDistance = 0.3f)
        {
            float dx = target.x - Body.position.x;
            int dir = Mathf.Abs(dx) > arriveDistance ? (int)Mathf.Sign(dx) : 0;
            float desired = dir * moveSpeed;

            if (IsGrounded && dir != 0)
            {
                float heightNeeded = target.y - FeetY;
                if (WallAhead(dir))
                {
                    if (WallJumpable(dir)) Jump();
                    else desired = 0f;
                }
                else if (GapAhead(dir))
                {
                    bool targetBelow = target.y < FeetY - StepHeight;
                    if (targetBelow && DropDepth(dir) <= maxDropHeight) { } // Drop down to it.
                    else if (LandingAcross(dir)) Jump();
                    else desired = 0f;
                }
                else if (heightNeeded > StepHeight && heightNeeded <= jumpHeight + StepHeight && Mathf.Abs(dx) < JumpReach)
                {
                    Jump(); // Target is on a ledge above.
                }
            }
            else if (IsGrounded && dir == 0)
            {
                // Target straight above (within a jump): hop up to it.
                float heightNeeded = target.y - FeetY;
                if (heightNeeded > StepHeight && heightNeeded <= jumpHeight + StepHeight) Jump();
            }

            Steer(desired, dt);
        }

        /// <summary>Walks away from a point (backing off), but never off a ledge.</summary>
        public void MoveAwayFrom(Vector2 point, float dt)
        {
            int dir = Body.position.x >= point.x ? 1 : -1;
            bool blocked = IsGrounded && (GapAhead(dir) || WallAhead(dir));
            Steer(blocked ? 0f : dir * moveSpeed, dt);
        }

        /// <summary>Brakes to a stop.</summary>
        public void Stop(float dt) => Steer(0f, dt);

        public void Jump()
        {
            if (!IsGrounded || Time.time - lastJumpTime < JumpCooldown) return;
            lastJumpTime = Time.time;
            Vector2 v = Body.linearVelocity;
            v.y = JumpSpeed;
            Body.linearVelocity = v;
            IsGrounded = false;
        }

        void Steer(float desiredX, float dt)
        {
            Vector2 v = Body.linearVelocity;
            float accel = IsGrounded ? groundAcceleration : airAcceleration;
            v.x = Mathf.MoveTowards(v.x, desiredX, accel * dt);
            Body.linearVelocity = v;
        }

        // Front edge of the collider in the walking direction.
        float FrontX(int dir) => dir > 0 ? Collider.bounds.max.x : Collider.bounds.min.x;

        bool WallAhead(int dir)
        {
            Bounds b = Collider.bounds;
            // A thin box from just above step height to the top of the collider, so small steps aren't walls.
            float bottom = b.min.y + StepHeight;
            float height = Mathf.Max(0.05f, b.max.y - bottom);
            var origin = new Vector2(b.center.x, bottom + height * 0.5f);
            var size = new Vector2(b.size.x * 0.5f, height * 0.9f);
            return Physics2D.BoxCast(origin, size, 0f, new Vector2(dir, 0f), b.extents.x * 0.5f + LookAhead, groundMask);
        }

        /// <summary>True if the wall ahead is low enough to jump over.</summary>
        bool WallJumpable(int dir)
        {
            float x = FrontX(dir) + dir * LookAhead;
            float top = FeetY + jumpHeight + 0.1f;
            // Look down from jump height: hitting from inside means the wall is taller than a jump.
            RaycastHit2D hit = Physics2D.Raycast(new Vector2(x, top), Vector2.down, jumpHeight + 0.1f, groundMask);
            return !hit || hit.distance > 0.01f;
        }

        bool GapAhead(int dir)
        {
            var origin = new Vector2(FrontX(dir) + dir * LookAhead * 0.5f, FeetY + 0.1f);
            return !Physics2D.Raycast(origin, Vector2.down, StepHeight + 0.3f, groundMask);
        }

        float DropDepth(int dir)
        {
            var origin = new Vector2(FrontX(dir) + dir * LookAhead, FeetY + 0.1f);
            RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, maxDropHeight + 1f, groundMask);
            return hit ? hit.distance - 0.1f : float.PositiveInfinity;
        }

        /// <summary>True if there's ground to land on across the gap, within jump reach.</summary>
        bool LandingAcross(int dir)
        {
            float front = FrontX(dir);
            for (float d = LandingCheckSpacing; d <= JumpReach; d += LandingCheckSpacing)
            {
                // From a little above feet height down: accepts landings slightly higher or a bit lower.
                var origin = new Vector2(front + dir * d, FeetY + jumpHeight * 0.5f);
                RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, jumpHeight * 0.5f + 1.5f, groundMask);
                if (hit && hit.distance > 0.01f) return true;
            }
            return false;
        }
    }
}
