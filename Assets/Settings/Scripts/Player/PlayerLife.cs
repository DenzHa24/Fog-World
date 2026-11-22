using FogWorld.Core;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Player
{
    /// <summary>Damage knockback, death and respawning at the current room's checkpoint.</summary>
    [RequireComponent(typeof(Health), typeof(PlayerController))]
    public class PlayerLife : MonoBehaviour
    {
        [Tooltip("Velocity applied when hit: X away from the damage source, Y upward.")]
        public Vector2 knockbackVelocity = new Vector2(7f, 9f);

        Health health;
        PlayerController controller;
        PlayerWeapons weapons;  // Optional; null if the player has no weapons component.
        Vector2 fallbackSpawn;  // Starting position, used when there's no room checkpoint.

        public Health Health => health;

        /// <summary>Raised after the player dies and respawns (not on kill-zone checkpoint returns). Enemies reset on it.</summary>
        public static event System.Action Respawned;

        void Awake()
        {
            health = GetComponent<Health>();
            controller = GetComponent<PlayerController>();
            weapons = GetComponent<PlayerWeapons>();
            fallbackSpawn = transform.position;
        }

        void OnEnable()
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }

        void OnDisable()
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }

        void OnDamaged(int amount, Vector2 source)
        {
            // +1 if the hit came from the left (push right), -1 if from the right (push left).
            float awayFromSource = transform.position.x >= source.x ? 1f : -1f;
            controller.Knockback(new Vector2(awayFromSource * knockbackVelocity.x, knockbackVelocity.y));
        }

        void OnDied() => Respawn();

        /// <summary>Full reset at the checkpoint: health and ammo refilled.</summary>
        public void Respawn()
        {
            ReturnToCheckpoint();
            health.ResetHealth();
            if (weapons != null) weapons.RefillAll();
            Respawned?.Invoke();
        }

        /// <summary>Moves the player back to the current room's checkpoint without healing.</summary>
        public void ReturnToCheckpoint()
        {
            Room room = RoomStreamManager.Instance != null ? RoomStreamManager.Instance.CurrentRoom : null;
            bool roomHasSpawn = room != null && room.spawnPoint != null;
            Vector2 spawnPosition = roomHasSpawn ? (Vector2)room.spawnPoint.position : fallbackSpawn;
            controller.TeleportTo(spawnPosition);
        }
    }
}
