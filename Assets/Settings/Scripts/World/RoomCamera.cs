using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Basic camera that follows the player with a bit of drag.</summary>
    [RequireComponent(typeof(Camera))]
    public class RoomCamera : MonoBehaviour
    {
        [Tooltip("What to follow. Left empty, it finds the player on Start.")]
        public Transform target;
        [Tooltip("Seconds to catch up to the target. Higher = more drag.")]
        public float smoothTime = 0.2f;
        [Tooltip("Offset from the target to the camera center.")]
        public Vector2 offset = new Vector2(0f, 1f);

        Vector3 velocity;

        void Start()
        {
            if (target == null)
            {
                var player = FindAnyObjectByType<PlayerController>();
                if (player != null) target = player.transform;
            }
            if (target != null) transform.position = TargetPosition(); // Snap on the first frame instead of sweeping in.
        }

        // LateUpdate so the player has already moved this frame (avoids jitter).
        void LateUpdate()
        {
            if (target == null) return;
            // Unscaled so the weapon wheel's slow-mo doesn't slow the camera.
            transform.position = Vector3.SmoothDamp(transform.position, TargetPosition(), ref velocity, smoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        }

        // Keep the camera's own z (usually -10) so it stays in front of the sprites.
        Vector3 TargetPosition() => new Vector3(target.position.x + offset.x, target.position.y + offset.y, transform.position.z);
    }
}
