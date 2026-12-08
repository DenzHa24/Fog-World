using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Damages the player on contact (spikes, sawblades). Knockback comes from the player's i-frame response.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class Hazard : MonoBehaviour
    {
        // Pushes the knockback source point below the contact so the player is always knocked upward-ish.
        const float KnockbackSourceDrop = 0.5f;

        public int damage = 1;
        [Tooltip("Also damage enemies that touch it.")]
        public bool hurtsEnemies;
        [Tooltip("Seconds before the same enemy can be hit again. Enemies usually have no i-frames, so without this they'd be hit every physics step.")]
        [Min(0f)] public float enemyHitCooldown = 0.5f;

        // When each enemy may next be hit.
        readonly Dictionary<Health, float> enemyNextHit = new Dictionary<Health, float>();
        Collider2D area;

        // Gap left at each end of a tiled hazard's box, so brushing the very tip doesn't hurt (the prefab's 6 -> 5.8).
        const float TiledEndInset = 0.1f;

        void Awake()
        {
            area = GetComponent<Collider2D>();
            // Tiled spikes are stretched per level by the sprite's size, which the box doesn't follow on its own.
            if (area is BoxCollider2D box && TryGetComponent(out SpriteRenderer sprite) && sprite.drawMode != SpriteDrawMode.Simple)
                box.size = new Vector2(Mathf.Max(0.1f, sprite.size.x - TiledEndInset * 2f), box.size.y);
        }

        // "Stay" rather than "Enter" so a player standing in the hazard is hurt again as soon as their i-frames end.
        // Handles both trigger and solid colliders.
        void OnTriggerStay2D(Collider2D other) => TryHurt(other);
        void OnCollisionStay2D(Collision2D collision) => TryHurt(collision.collider);

        void TryHurt(Collider2D other)
        {
            var playerLife = other.GetComponentInParent<PlayerLife>();
            if (playerLife != null)
            {
                playerLife.Health.TakeDamage(damage, KnockbackSource(other));
                return;
            }

            if (!hurtsEnemies) return;
            var health = other.GetComponentInParent<Health>();
            if (health == null) return; // Not something that can be hurt (a wall, a box).
            if (enemyNextHit.TryGetValue(health, out float nextHit) && Time.time < nextHit) return;
            if (health.TakeDamage(damage, KnockbackSource(other))) enemyNextHit[health] = Time.time + enemyHitCooldown;
        }

        // Knock away from the closest point on the hazard (usually upward off spikes).
        Vector2 KnockbackSource(Collider2D other)
        {
            Vector2 source = area.ClosestPoint(other.transform.position);
            source.y -= KnockbackSourceDrop;
            return source;
        }
    }
}
