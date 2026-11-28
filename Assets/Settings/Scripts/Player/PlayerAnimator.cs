using UnityEngine;

namespace FogWorld.Player
{
    /// <summary>
    /// Drives the player's sprite animation (idle / walk) and facing direction from movement state.
    /// </summary>
    [RequireComponent(typeof(PlayerController), typeof(PlayerInputReader), typeof(Rigidbody2D))]
    public class PlayerAnimator : MonoBehaviour
    {
        static readonly int IsWalkingHash = Animator.StringToHash("IsWalking");
        static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");

        [SerializeField] Animator animator;
        [SerializeField] SpriteRenderer bodyRenderer;
        [Tooltip("Minimum horizontal speed required to play the walk animation.")]
        [SerializeField] float walkSpeedThreshold = 0.1f;

        PlayerController controller;
        PlayerInputReader input;
        Rigidbody2D rb;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            rb = GetComponent<Rigidbody2D>();

            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<SpriteRenderer>();
        }

        void Update()
        {
            float moveX = input.Move.x;
            float velX = rb.linearVelocity.x;

            // Only walk when grounded, holding a direction, and actually moving (ignores pure recoil or running into a wall).
            bool isWalking = controller.IsGrounded
                && Mathf.Abs(moveX) > 0.01f
                && Mathf.Abs(velX) > walkSpeedThreshold;

            if (animator != null)
            {
                animator.SetBool(IsGroundedHash, controller.IsGrounded);
                animator.SetBool(IsWalkingHash, isWalking);
            }

            // Flip sprite via flipX so Gun Pivot and physics aren't affected.
            if (bodyRenderer != null && Mathf.Abs(moveX) > 0.01f)
                bodyRenderer.flipX = moveX < 0f;
        }
    }
}
