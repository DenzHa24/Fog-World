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
        public Vector2 knockbackVelocity = new Vector2(7f, 9f);

        Health health;
        PlayerController controller;
        PlayerWeapons weapons;
        Vector2 fallbackSpawn;

        public Health Health => health;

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
            float dir = transform.position.x >= source.x ? 1f : -1f;
            controller.Knockback(new Vector2(dir * knockbackVelocity.x, knockbackVelocity.y));
        }

        void OnDied() => Respawn();

        /// <summary>Full reset at the checkpoint: health and ammo refilled.</summary>
        public void Respawn()
        {
            ReturnToCheckpoint();
            health.ResetHealth();
            if (weapons != null) weapons.RefillAll();
        }

        /// <summary>Moves the player back to the current room's checkpoint without healing.</summary>
        public void ReturnToCheckpoint()
        {
            Room room = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
            Vector2 spawn = room != null && room.spawnPoint != null ? (Vector2)room.spawnPoint.position : fallbackSpawn;
            controller.TeleportTo(spawn);
        }
    }
}
