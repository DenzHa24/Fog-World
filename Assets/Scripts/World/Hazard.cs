using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Damages the player on contact (spikes). Knockback comes from the player's i-frame response.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class Hazard : MonoBehaviour
    {
        public int damage = 1;

        void OnTriggerStay2D(Collider2D other) => TryHurt(other);
        void OnCollisionStay2D(Collision2D collision) => TryHurt(collision.collider);

        void TryHurt(Collider2D other)
        {
            var life = other.GetComponentInParent<PlayerLife>();
            if (life == null) return;
            // Knock the player away from the closest point on the hazard (usually upward off spikes).
            Vector2 source = GetComponent<Collider2D>().ClosestPoint(other.transform.position);
            source.y -= 0.5f;
            life.Health.TakeDamage(damage, source);
        }
    }
}
