using System;
using UnityEngine;

namespace FogWorld.Player
{
    /// <summary>
    /// Platformer movement (run, jump with coyote time / buffering / variable height) plus gun recoil.
    /// Speed gained from recoil is allowed to exceed the run speed and bleeds off slowly in the air,
    /// so recoil works as a real movement tool.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(PlayerInputReader))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Run")]
        public float maxRunSpeed = 8f;
        public float groundAcceleration = 90f;
        public float groundDeceleration = 80f;
        public float airAcceleration = 45f;
        public float airDeceleration = 15f;
        [Tooltip("How fast speed above Max Run Speed (from recoil) bleeds off while grounded.")]
        public float overspeedDecelerationGround = 40f;
        [Tooltip("How fast speed above Max Run Speed (from recoil) bleeds off while airborne.")]
        public float overspeedDecelerationAir = 6f;

        [Header("Jump")]
        public float jumpHeight = 3.5f;
        [Tooltip("Seconds after leaving a ledge during which a jump is still allowed.")]
        public float coyoteTime = 0.1f;
        [Tooltip("Seconds a jump press is remembered before landing.")]
        public float jumpBufferTime = 0.12f;
        [Tooltip("Upward velocity is multiplied by this when jump is released early.")]
        [Range(0f, 1f)] public float jumpCutMultiplier = 0.5f;
        public float maxFallSpeed = 24f;

        [Header("Recoil")]
        [Tooltip("Horizontal recoil is scaled by this while grounded (the doc: recoil affects you more in the air).")]
        [Range(0f, 1f)] public float groundRecoilMultiplier = 0.35f;
        [Tooltip("Upward recoil (from shooting down) is scaled by this while grounded.")]
        [Range(0f, 1f)] public float groundUpwardRecoilMultiplier = 1f;

        [Header("Ground Check")]
        public LayerMask groundMask = ~0;
        public float groundCheckDistance = 0.08f;

        public bool IsGrounded { get; private set; }
        public Vector2 Velocity => rb.linearVelocity;
        /// <summary>
        /// Seconds since the player was last standing on the ground (0 while grounded).
        /// Unlike the jump coyote timer this is not cleared by jumping or recoil,
        /// so other systems (e.g. reloading) can give their own grace period.
        /// </summary>
        public float TimeSinceGrounded => IsGrounded ? 0f : Time.time - lastTouchedGroundTime;
        public event Action Landed;

        Rigidbody2D rb;
        BoxCollider2D col;
        PlayerInputReader input;
        float lastGroundedTime = float.NegativeInfinity;      // jump coyote timer (cleared on jump/recoil)
        float lastTouchedGroundTime = float.NegativeInfinity; // real ground contact (never cleared)
        float lastJumpPressedTime = float.NegativeInfinity;
        bool jumpRising;
        bool jumpCutRequested;

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<BoxCollider2D>();
            input = GetComponent<PlayerInputReader>();
        }

        void Update()
        {
            if (input.JumpPressed) lastJumpPressedTime = Time.time;
            if (jumpRising && !input.JumpHeld) jumpCutRequested = true;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector2 v = rb.linearVelocity;

            bool wasGrounded = IsGrounded;
            IsGrounded = v.y <= 0.1f && CheckGround();
            if (IsGrounded)
            {
                lastGroundedTime = Time.time;
                lastTouchedGroundTime = Time.time;
                jumpRising = false;
                if (!wasGrounded) Landed?.Invoke();
            }

            v.x = HorizontalVelocity(v.x, input.Move.x, dt);

            // Coyote time + jump buffer: jump if the press was recent AND we were grounded recently.
            if (Time.time - lastJumpPressedTime <= jumpBufferTime && Time.time - lastGroundedTime <= coyoteTime)
            {
                v.y = Mathf.Sqrt(2f * Gravity * jumpHeight);
                lastJumpPressedTime = float.NegativeInfinity;
                lastGroundedTime = float.NegativeInfinity; // consume coyote time so it can't double jump
                IsGrounded = false;
                jumpRising = true;
                jumpCutRequested = false;
            }

            if (jumpRising)
            {
                if (v.y <= 0f) jumpRising = false;
                else if (jumpCutRequested)
                {
                    v.y *= jumpCutMultiplier;
                    jumpRising = false;
                }
            }
            jumpCutRequested = false;

            v.y = Mathf.Max(v.y, -maxFallSpeed);
            rb.linearVelocity = v;
        }

        float HorizontalVelocity(float vx, float moveX, float dt)
        {
            bool hasInput = Mathf.Abs(moveX) > 0.01f;
            bool overspeed = Mathf.Abs(vx) > maxRunSpeed && (!hasInput || Mathf.Sign(moveX) == Mathf.Sign(vx));

            float target, accel;
            if (overspeed)
            {
                target = Mathf.Sign(vx) * maxRunSpeed;
                accel = IsGrounded ? overspeedDecelerationGround : overspeedDecelerationAir;
            }
            else
            {
                target = moveX * maxRunSpeed;
                if (hasInput) accel = IsGrounded ? groundAcceleration : airAcceleration;
                else accel = IsGrounded ? groundDeceleration : airDeceleration;
            }
            return Mathf.MoveTowards(vx, target, accel * dt);
        }

        bool CheckGround()
        {
            Bounds b = col.bounds;
            var size = new Vector2(b.size.x * 0.9f, 0.05f);
            var origin = new Vector2(b.center.x, b.min.y + 0.025f);
            return Physics2D.BoxCast(origin, size, 0f, Vector2.down, groundCheckDistance, groundMask);
        }

        float Gravity => -Physics2D.gravity.y * rb.gravityScale;

        /// <summary>
        /// Pushes the player along <paramref name="direction"/> (usually opposite the aim).
        /// <paramref name="cancelOpposingVelocity"/> removes velocity fighting the push first,
        /// which makes the push feel like a dash (shotgun).
        /// </summary>
        public void ApplyRecoil(Vector2 direction, float strength, bool cancelOpposingVelocity)
        {
            Vector2 impulse = direction.normalized * strength;
            if (IsGrounded)
            {
                impulse.x *= groundRecoilMultiplier;
                impulse.y = impulse.y > 0f ? impulse.y * groundUpwardRecoilMultiplier : 0f;
            }

            Vector2 v = rb.linearVelocity;
            if (cancelOpposingVelocity && impulse.sqrMagnitude > 0.0001f)
            {
                Vector2 n = impulse.normalized;
                float along = Vector2.Dot(v, n);
                if (along < 0f) v -= n * along;
            }
            v += impulse;
            rb.linearVelocity = v;

            jumpRising = false;
            if (impulse.y > 0.5f)
            {
                IsGrounded = false;
                lastGroundedTime = float.NegativeInfinity;
            }
        }

        /// <summary>Sets velocity directly (used for damage knockback).</summary>
        public void Knockback(Vector2 velocity)
        {
            rb.linearVelocity = velocity;
            jumpRising = false;
            IsGrounded = false;
            lastGroundedTime = float.NegativeInfinity;
        }

        public void TeleportTo(Vector2 position)
        {
            rb.position = position;
            transform.position = position;
            rb.linearVelocity = Vector2.zero;
            jumpRising = false;
        }
    }
}
