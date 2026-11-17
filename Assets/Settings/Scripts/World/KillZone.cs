using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Catches a player who falls out of the level: 1 damage and back to the room checkpoint.
    /// Respawnable props (boxes) are sent back to where they started.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class KillZone : MonoBehaviour
    {
        public int damage = 1;

        [Tooltip("Color the kill zone is drawn in the Scene view (editor only; it's never shown in the game).")]
        public Color gizmoColor = new Color(1f, 0.15f, 0.15f, 0.35f);

        Collider2D area;

        // Drawn in the Scene view at all times (not only when selected), so you can see where falling kills you
        // while painting the level. Uses the collider's bounds, so it always matches the real trigger.
        void OnDrawGizmos()
        {
            if (area == null) area = GetComponent<Collider2D>();
            if (area == null || !area.enabled) return;

            Bounds bounds = area.bounds;
            Gizmos.color = gizmoColor;
            Gizmos.DrawCube(bounds.center, bounds.size);
            // Solid outline in the same color, so the edge is clear even where the fill is faint.
            Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 1f);
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }

        void OnTriggerEnter2D(Collider2D other)
        {
            // Props (boxes) that fall out of the level go back to where they started.
            var respawnable = other.GetComponentInParent<Respawnable>();
            if (respawnable != null)
            {
                respawnable.Respawn();
                return;
            }

            var playerLife = other.GetComponentInParent<PlayerLife>();
            if (playerLife == null) return; // Not the player.

            // Teleport first, then damage: the source is just below the player's new position,
            // so any knockback pops them upward at the checkpoint instead of further down the pit.
            playerLife.ReturnToCheckpoint();
            playerLife.Health.TakeDamage(damage, playerLife.transform.position + Vector3.down);
        }
    }
}
