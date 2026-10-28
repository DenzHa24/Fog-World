using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Catches a player who falls out of the level: 1 damage and back to the room checkpoint.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class KillZone : MonoBehaviour
    {
        public int damage = 1;

        void OnTriggerEnter2D(Collider2D other)
        {
            var playerLife = other.GetComponentInParent<PlayerLife>();
            if (playerLife == null) return; // Not the player.

            // Teleport first, then damage: the source is just below the player's new position,
            // so any knockback pops them upward at the checkpoint instead of further down the pit.
            playerLife.ReturnToCheckpoint();
            playerLife.Health.TakeDamage(damage, playerLife.transform.position + Vector3.down);
        }
    }
}
