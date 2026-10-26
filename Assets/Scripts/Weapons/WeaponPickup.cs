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
        [TextArea] public string pickupMessage;
        public float bobHeight = 0.15f;
        public float bobSpeed = 2.5f;

        /// <summary>Raised with the pickup's message when any pickup is collected (the HUD listens).</summary>
        public static event Action<string> Collected;

        Vector3 basePosition;

        void Start() => basePosition = transform.position;

        void Update()
        {
            transform.position = basePosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);
        }

        void OnTriggerEnter2D(Collider2D other)
        {
            var weapons = other.GetComponentInParent<PlayerWeapons>();
            if (weapons == null || weapon == null) return;

            weapons.AddWeapon(weapon, equip: true);
            // The room keeps showing these instructions after the pickup is gone.
            var room = GetComponentInParent<Room>();
            if (room != null && !string.IsNullOrEmpty(pickupMessage)) room.prompt = pickupMessage;
            Collected?.Invoke(pickupMessage);
            Destroy(gameObject);
        }
    }
}
