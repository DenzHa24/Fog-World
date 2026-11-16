using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace FogWorld.Player
{
    /// <summary>
    /// Platformer movement (run, jump with coyote time / buffering / variable height) plus gun recoil.
    ///
    /// Design note: movement is velocity-based. Every physics step we build the Rigidbody2D's velocity
    /// ourselves and write it back. Gravity and collisions are still handled by Unity's physics engine.
    ///
    /// Recoil is kept INDEPENDENT of running. Horizontal speed is the sum of two separate channels:
    ///   runVelocityX    - what the player's input controls. Accelerates toward the stick, capped at maxRunSpeed.
    ///   recoilVelocityX - what gunshots add. Ignores input entirely and fades out on its own.
    /// Because input only ever steers runVelocityX, holding a direction never "eats" recoil, and recoil never
    /// stops you from running. A shot is just a push that gets added on top of whatever you're doing.
    /// Vertical recoil is simply added to vertical velocity as an impulse; gravity takes it from there.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(PlayerInputReader))]
    public class PlayerController : MonoBehaviour
    {
        // While moving upward faster than this, the player is never considered grounded
        // (prevents a jump's first frame from re-detecting the floor it's leaving).
        const float MaxUpwardSpeedWhenGrounded = 0.1f;
        // Recoil with more upward push than this launches the player off the ground.
        const float RecoilLaunchThreshold = 0.5f;
        // Movement stick values below this count as "no input".
        const float MoveInputDeadzone = 0.01f;
        // Horizontal speed lost to a collision beyond this is treated as "hit something" (see AbsorbCollisions).
        const float CollisionSpeedTolerance = 0.01f;

        [Header("Run")]
        public float maxRunSpeed = 8f;
        public float groundAcceleration = 90f;
        public float groundDeceleration = 80f;
        public float airAcceleration = 45f;
        public float airDeceleration = 15f;

        [Header("Jump")]
        [Tooltip("Peak jump height in world units (when jump is held).")]
        public float jumpHeight = 3.5f;
        [Tooltip("Seconds after leaving a ledge during which a jump is still allowed.")]
        public float coyoteTime = 0.1f;
        [Tooltip("Seconds a jump press is remembered before landing.")]
        public float jumpBufferTime = 0.12f;
        [Tooltip("Upward velocity is multiplied by this when jump is released early.")]
        [Range(0f, 1f)] public float jumpCutMultiplier = 0.5f;
        public float maxFallSpeed = 24f;

        [Header("Recoil")]
        // FormerlySerializedAs keeps the values already tuned under the old field names.
        [Tooltip("How fast horizontal recoil fades while grounded (units/s per second). High = ground acts like friction.")]
        [FormerlySerializedAs("overspeedDecelerationGround")]
        public float recoilDecelerationGround = 40f;
        [Tooltip("How fast horizontal recoil fades while airborne (units/s per second). Low = long, floaty recoil drifts.")]
        [FormerlySerializedAs("overspeedDecelerationAir")]
        public float recoilDecelerationAir = 6f;

        [Header("Ground Check")]
        [Tooltip("Layers that count as ground. Default ~0 = every layer (all bits set).")]
        public LayerMask groundMask = ~0;
        [Tooltip("How far below the collider to look for ground.")]
        public float groundCheckDistance = 0.08f;

        [Header("Grapple Swing")]
        [Tooltip("How hard left/right pushes the swing while hanging from the grappling hook (units/s per second).")]
        public float swingAcceleration = 20f;
        [Tooltip("Left/right can speed a swing up to this horizontal speed. Faster swings keep their speed; input can only slow them.")]
        public float swingInputMaxSpeed = 10f;

        public bool IsGrounded { get; private set; }
        /// <summary>
        /// Set by GrapplingHook while the rope is pulling the player. Called at the end of every physics step with the
        /// velocity the controller wants, and returns it with the rope's length limit applied. Null = no rope.
        /// </summary>
        public Func<Vector2, Vector2> RopeConstraint { get; set; }
        /// <summary>
        /// True while hanging from the rope in the air. Run acceleration and air drag are switched off then,
        /// so the swing keeps its momentum; left/right only nudges it.
        /// </summary>
        public bool IsSwinging { get; private set; }
        public Vector2 Velocity => rb.linearVelocity;
        /// <summary>Horizontal speed currently coming from recoil (separate from running).</summary>
        public float RecoilVelocityX => recoilVelocityX;
        /// <summary>Horizontal speed currently coming from the player's run input.</summary>
        public float RunVelocityX => runVelocityX;
        /// <summary>
        /// Seconds since the player was last standing on the ground (0 while grounded).
        /// Unlike the jump coyote timer this is not cleared by jumping or recoil,
        /// so other systems (e.g. reloading) can give their own grace period.
        /// </summary>
        public float TimeSinceGrounded => IsGrounded ? 0f : Time.time - lastTouchedGroundTime;
        public event Action Landed;
        /// <summary>Raised after TeleportTo moves the player (respawns, checkpoint returns).</summary>
        public event Action Teleported;

        Rigidbody2D rb;
        BoxCollider2D col;
        PlayerInputReader input;

        // The two horizontal channels (see class summary). The Rigidbody's x velocity is their sum.
        float runVelocityX;
        float recoilVelocityX;
        // The x velocity we handed to physics last step, used to detect walls (see AbsorbCollisions).
        float lastAppliedVelocityX;

        // Timestamps instead of countdown timers: "time since X" is just Time.time - lastXTime.
        // NegativeInfinity means "never", so any "time since" check against it fails.
        float lastGroundedTime = float.NegativeInfinity;      // jump coyote timer (cleared on jump/recoil)
        float lastTouchedGroundTime = float.NegativeInfinity; // real ground contact (never cleared)
        float lastJumpPressedTime = float.NegativeInfinity;   // jump buffer timer

        bool jumpRising;        // In the upward part of a jump that can still be cut short.
        bool jumpCutRequested;  // Jump was released this step while rising.
        // Frame on which a jump was performed early by ApplyRecoil, so Update doesn't buffer the same press again.
        int jumpConsumedFrame = -1;

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<BoxCollider2D>();
            input = GetComponent<PlayerInputReader>();
        }

        // Update runs once per rendered frame; FixedUpdate runs at a fixed physics rate (50 Hz by default).
        // They're NOT in sync: a frame can have 0, 1 or several FixedUpdates.
        // "Pressed this frame" input is only true for one Update, so a FixedUpdate could miss it entirely.
        // Fix: catch the input here in Update and store it; FixedUpdate consumes it later.
        void Update()
        {
            if (input.JumpPressed && Time.frameCount != jumpConsumedFrame) lastJumpPressedTime = Time.time;
            if (jumpRising && !input.JumpHeld) jumpCutRequested = true;
        }

        // All velocity changes happen here, in step with the physics engine.
        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector2 v = rb.linearVelocity;

            // --- 0. Walls: if physics stopped us since last step, stop both channels by the same amount ---
            AbsorbCollisions(v.x);

            // --- 1. Ground check ---
            bool wasGrounded = IsGrounded;
            IsGrounded = v.y <= MaxUpwardSpeedWhenGrounded && CheckGround();
            if (IsGrounded)
            {
                lastGroundedTime = Time.time;
                lastTouchedGroundTime = Time.time;
                jumpRising = false;
                if (!wasGrounded) Landed?.Invoke(); // Only on the step we touch down.
            }

            // --- 2. Horizontal ---
            bool wasSwinging = IsSwinging;
            IsSwinging = RopeConstraint != null && !IsGrounded;
            if (IsSwinging)
            {
                // Hanging from the hook: keep the speed physics left us with (no air drag); input just nudges the swing.
                v.x = SwingVelocityX(v.x, input.Move.x, dt);
            }
            else
            {
                // Just let go or landed: hand the swing's speed back to the channels so it carries on instead of resetting.
                if (wasSwinging) ReleaseSwingMomentum(v.x);

                // Update each channel on its own, then add them.
                runVelocityX = RunVelocity(runVelocityX, input.Move.x, dt);
                recoilVelocityX = FadeRecoil(recoilVelocityX, dt);
                v.x = runVelocityX + recoilVelocityX;
            }

            // --- 3. Jump ---
            // Coyote time + jump buffer: jump if the press was recent AND we were grounded recently.
            // Checking both windows means a press slightly before landing (buffer) and a press slightly
            // after walking off a ledge (coyote) both still work.
            if (JumpReady(includeThisFramePress: false)) PerformJump(ref v);

            // --- 4. Variable jump height ---
            // Releasing jump early cuts upward speed once, giving short hops for taps and full jumps for holds.
            if (jumpRising)
            {
                if (v.y <= 0f) jumpRising = false; // Reached the peak; nothing left to cut.
                else if (jumpCutRequested)
                {
                    v.y *= jumpCutMultiplier;
                    jumpRising = false;
                }
            }
            jumpCutRequested = false;

            // --- 5. Terminal velocity, then hand the result back to physics ---
            v.y = Mathf.Max(v.y, -maxFallSpeed); // y is negative when falling, so Max caps the fall speed.
            if (RopeConstraint != null) v = RopeConstraint(v); // The rope has the final say on how far we can go.
            rb.linearVelocity = v;
            lastAppliedVelocityX = v.x;
        }

        /// <summary>
        /// True if a jump press is waiting (buffered) and the player is allowed to jump (coyote time).
        /// <paramref name="includeThisFramePress"/> also counts a press from this very frame that Update may not
        /// have recorded yet (script order between PlayerWeapons and this script isn't guaranteed).
        /// </summary>
        bool JumpReady(bool includeThisFramePress)
        {
            bool jumpBuffered = Time.time - lastJumpPressedTime <= jumpBufferTime ||
                                (includeThisFramePress && input.JumpPressed);
            bool withinCoyoteTime = Time.time - lastGroundedTime <= coyoteTime;
            return jumpBuffered && withinCoyoteTime;
        }

        /// <summary>Launches the jump and consumes the buffered press and coyote time.</summary>
        void PerformJump(ref Vector2 v)
        {
            // Kinematics: to reach height h under gravity g, the launch speed is v = sqrt(2 * g * h).
            // Tuning by height instead of raw velocity keeps jumpHeight meaningful if gravity changes.
            v.y = Mathf.Sqrt(2f * Gravity * jumpHeight);

            lastJumpPressedTime = float.NegativeInfinity; // consume the buffered press
            lastGroundedTime = float.NegativeInfinity;    // consume coyote time so it can't double jump
            IsGrounded = false;
            jumpRising = true;
            jumpCutRequested = false;
        }

        /// <summary>
        /// The run channel: accelerates toward the stick direction, capped at maxRunSpeed.
        /// Knows nothing about recoil.
        /// </summary>
        float RunVelocity(float runX, float moveX, float dt)
        {
            bool hasInput = Mathf.Abs(moveX) > MoveInputDeadzone;
            float target = moveX * maxRunSpeed; // Analog stick: partial tilt = partial speed.

            float accel;
            if (hasInput) accel = IsGrounded ? groundAcceleration : airAcceleration;
            else accel = IsGrounded ? groundDeceleration : airDeceleration;

            // MoveTowards changes runX by at most accel * dt and never overshoots the target.
            return Mathf.MoveTowards(runX, target, accel * dt);
        }

        /// <summary>
        /// Swing input: pushes toward the stick but can't push the swing past swingInputMaxSpeed.
        /// With no input the speed is left alone, so a swing doesn't die out on its own.
        /// </summary>
        float SwingVelocityX(float vx, float moveX, float dt)
        {
            if (Mathf.Abs(moveX) <= MoveInputDeadzone) return vx;

            float pushed = vx + moveX * swingAcceleration * dt;
            bool speedingUp = Mathf.Abs(pushed) > Mathf.Abs(vx);
            if (!speedingUp || Mathf.Abs(pushed) <= swingInputMaxSpeed) return pushed;

            // Already at or over the cap: input can't add more. Just under it: stop exactly at the cap.
            return Mathf.Abs(vx) >= swingInputMaxSpeed ? vx : Mathf.Sign(pushed) * swingInputMaxSpeed;
        }

        /// <summary>
        /// Leaving a swing: its horizontal speed becomes recoil-channel speed, exactly like a gunshot push.
        /// That way it fades slowly in the air (a long fling) and quickly on the ground, and running adds on top,
        /// following the same rules as recoil.
        /// </summary>
        void ReleaseSwingMomentum(float vx)
        {
            runVelocityX = 0f;
            recoilVelocityX = vx;
        }

        /// <summary>
        /// The recoil channel: fades toward zero at a constant rate (fast on the ground, slow in the air).
        /// Input never affects it.
        /// </summary>
        float FadeRecoil(float recoilX, float dt)
        {
            float decel = IsGrounded ? recoilDecelerationGround : recoilDecelerationAir;
            return Mathf.MoveTowards(recoilX, 0f, decel * dt);
        }

        /// <summary>
        /// Our two channels are our own bookkeeping; the physics engine only knows their sum.
        /// When the player hits a wall, physics reduces the real x velocity, but our channels would keep
        /// their old values and push into the wall forever. So we compare what physics actually left us
        /// with against what we applied last step, and scale both channels down by the same ratio.
        /// (Hitting a wall head-on gives ratio 0, which zeroes both.)
        /// </summary>
        void AbsorbCollisions(float actualVelocityX)
        {
            if (Mathf.Abs(lastAppliedVelocityX) <= CollisionSpeedTolerance) return; // Weren't moving sideways.
            if (Mathf.Abs(actualVelocityX) >= Mathf.Abs(lastAppliedVelocityX) - CollisionSpeedTolerance) return; // Nothing absorbed.

            // Fraction of our horizontal speed that survived the collision, clamped to 0..1
            // (negative would mean a bounce; we treat that as a full stop).
            float survived = Mathf.Clamp01(actualVelocityX / lastAppliedVelocityX);
            runVelocityX *= survived;
            recoilVelocityX *= survived;
        }

        /// <summary>
        /// Sweeps a thin box just below the feet. A box (rather than a single ray from the center)
        /// still finds ground when the player is standing on a ledge with only one foot.
        /// </summary>
        bool CheckGround()
        {
            Bounds bounds = col.bounds;
            // 90% of the player's width so touching a wall from the side doesn't count as ground.
            var probeSize = new Vector2(bounds.size.x * 0.9f, 0.05f);
            var probeOrigin = new Vector2(bounds.center.x, bounds.min.y + 0.025f); // Sits right at the feet.
            return Physics2D.BoxCast(probeOrigin, probeSize, 0f, Vector2.down, groundCheckDistance, groundMask);
        }

        /// <summary>Gravity actually acting on the player, as a positive number.</summary>
        float Gravity => -Physics2D.gravity.y * rb.gravityScale;

        /// <summary>
        /// Applies a recoil push along <paramref name="direction"/> (usually opposite the aim).
        /// Horizontal push goes into the recoil channel; vertical push is added straight to vertical velocity.
        /// The player's run speed is never touched.
        /// <paramref name="cancelOpposingVelocity"/> first removes recoil and vertical motion that fight the push
        /// (e.g. a fall when shooting down), which makes the push feel like a dash (shotgun). Run speed is
        /// still left alone.
        /// </summary>
        public void ApplyRecoil(Vector2 direction, float strength, bool cancelOpposingVelocity)
        {
            Vector2 impulse = direction.normalized * strength;
            Vector2 v = rb.linearVelocity;

            // Jump has priority over shooting: if a jump is waiting, perform it BEFORE the recoil lands.
            // Otherwise an upward recoil (e.g. shooting down) would consume coyote time below and the jump
            // would be silently lost. The recoil then stacks on top of the jump.
            if (JumpReady(includeThisFramePress: true))
            {
                PerformJump(ref v);
                jumpConsumedFrame = Time.frameCount;
            }

            // The part of the motion recoil is allowed to interact with: recoil sideways + everything vertical.
            Vector2 recoilMotion = new Vector2(recoilVelocityX, v.y);

            if (cancelOpposingVelocity && impulse.sqrMagnitude > 0.0001f)
            {
                // Vector projection: 'along' is how much of recoilMotion points along the push direction n.
                // If negative, part of it opposes the push, so subtract exactly that component.
                Vector2 n = impulse.normalized;
                float along = Vector2.Dot(recoilMotion, n);
                if (along < 0f) recoilMotion -= n * along;
            }

            recoilMotion += impulse;
            recoilVelocityX = recoilMotion.x;
            v.y = recoilMotion.y;

            // Apply immediately so the push is felt this step (FixedUpdate will keep the sum going from here).
            v.x = runVelocityX + recoilVelocityX;
            rb.linearVelocity = v;
            lastAppliedVelocityX = v.x;

            jumpRising = false; // Recoil owns the vertical motion now; releasing jump shouldn't cut it.

            // A real upward launch leaves the ground and must not grant a coyote-time jump afterwards.
            if (impulse.y > RecoilLaunchThreshold)
            {
                IsGrounded = false;
                lastGroundedTime = float.NegativeInfinity;
            }
        }

        /// <summary>Sets velocity directly (used for damage knockback).</summary>
        public void Knockback(Vector2 velocity)
        {
            // Knockback replaces all motion: it becomes the run channel (so input can steer out of it
            // at normal acceleration), and any recoil in progress is cancelled.
            runVelocityX = velocity.x;
            recoilVelocityX = 0f;
            lastAppliedVelocityX = velocity.x;

            rb.linearVelocity = velocity;
            jumpRising = false;
            IsGrounded = false;
            lastGroundedTime = float.NegativeInfinity; // No coyote jump out of being hit.
        }

        public void TeleportTo(Vector2 position)
        {
            // Set both: rb.position moves the physics body, transform.position updates it visually this frame.
            rb.position = position;
            transform.position = position;
            rb.linearVelocity = Vector2.zero;
            runVelocityX = 0f;
            recoilVelocityX = 0f;
            lastAppliedVelocityX = 0f;
            jumpRising = false;
            Teleported?.Invoke();
        }
    }
}
