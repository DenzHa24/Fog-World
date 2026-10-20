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
            var life = other.GetComponentInParent<PlayerLife>();
            if (life == null) return;
            life.ReturnToCheckpoint();
            life.Health.TakeDamage(damage, life.transform.position + Vector3.down);
        }
    }
}
