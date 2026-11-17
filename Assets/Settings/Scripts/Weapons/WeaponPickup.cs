using System;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Gives the player a weapon on touch and equips it.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class WeaponPickup : MonoBehaviour
    {
        public WeaponData weapon;
        [Tooltip("Shown by the HUD when collected, and becomes the room's prompt afterwards.")]
        [TextArea] public string pickupMessage;
        [Tooltip("How far the pickup floats up and down, in world units.")]
        public float bobHeight = 0.15f;
        [Tooltip("Speed of the floating motion (radians per second).")]
        public float bobSpeed = 2.5f;

        /// <summary>Raised with the pickup's message when any pickup is collected (the HUD listens).</summary>
        public static event Action<string> Collected;

        Vector3 basePosition; // Resting position the bob oscillates around.

        /// <summary>Where the pickup rests, without the current bob offset.</summary>
        public Vector3 RestPosition => basePosition;

        // Awake, not Start: a copy made with Instantiate(…, RestPosition, …) must capture that position, not a bobbed one.
        void Awake() => basePosition = transform.position;

        void Update()
        {
            float bobOffset = Mathf.Sin(Time.time * bobSpeed) * bobHeight;
            transform.position = basePosition + Vector3.up * bobOffset;
        }

        void OnTriggerEnter2D(Collider2D other)
        {
            var playerWeapons = other.GetComponentInParent<PlayerWeapons>();
            if (playerWeapons == null || weapon == null) return; // Not the player, or nothing to give.

            playerWeapons.AddWeapon(weapon, equip: true);

            // The room keeps showing these instructions after the pickup is gone.
            var room = GetComponentInParent<Room>();
            if (room != null && !string.IsNullOrEmpty(pickupMessage)) room.prompt = pickupMessage;

            Collected?.Invoke(pickupMessage);
            Destroy(gameObject);
        }
    }
}
