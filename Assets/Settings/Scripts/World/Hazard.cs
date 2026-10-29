using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Damages the player on contact (spikes). Knockback comes from the player's i-frame response.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class Hazard : MonoBehaviour
    {
        // Pushes the knockback source point below the contact so the player is always knocked upward-ish.
        const float KnockbackSourceDrop = 0.5f;

        public int damage = 1;

        // "Stay" rather than "Enter" so a player standing in the hazard is hurt again as soon as their i-frames end.
        // Handles both trigger and solid colliders.
        void OnTriggerStay2D(Collider2D other) => TryHurt(other);
        void OnCollisionStay2D(Collision2D collision) => TryHurt(collision.collider);

        void TryHurt(Collider2D other)
        {
            var playerLife = other.GetComponentInParent<PlayerLife>();
            if (playerLife == null) return; // Not the player.

            // Knock the player away from the closest point on the hazard (usually upward off spikes).
            Vector2 knockbackSource = GetComponent<Collider2D>().ClosestPoint(other.transform.position);
            knockbackSource.y -= KnockbackSourceDrop;
            playerLife.Health.TakeDamage(damage, knockbackSource);
        }
    }
}
