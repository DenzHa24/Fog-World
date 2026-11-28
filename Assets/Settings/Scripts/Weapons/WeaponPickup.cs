using System;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Gives the player a weapon on touch and equips it.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class WeaponPickup : MonoBehaviour, IGunPreview
    {
        public WeaponData weapon;
        [Tooltip("Shows the gun. If the weapon has a Gun Sprite it replaces this renderer's placeholder at the same width. " +
                 "Empty = use a child named \"Gun\".")]
        public SpriteRenderer gunRenderer;
        // The Gun Renderer's original placeholder look, restored when the weapon has no Gun Sprite.
        [SerializeField, HideInInspector] bool placeholderCaptured;
        [SerializeField, HideInInspector] Sprite placeholderSprite;
        [SerializeField, HideInInspector] Color placeholderColor = Color.white;
        [SerializeField, HideInInspector] Vector3 placeholderScale = Vector3.one;
        [SerializeField, HideInInspector] Vector3 placeholderPosition;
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
        void Awake()
        {
            basePosition = transform.position;
            ShowGunSprite();
        }

        void OnValidate() => WeaponData.ScheduleGunPreview(this);

        /// <summary>Edit mode: shows the weapon's art (or the original placeholder).</summary>
        public void RefreshGunPreview() => ShowGunSprite();

        /// <summary>
        /// Shows the weapon's Gun Sprite at the width the placeholder rectangle was laid out with, centered where it was.
        /// Without a Gun Sprite the original rectangle is restored. Safe to call repeatedly.
        /// </summary>
        void ShowGunSprite()
        {
            if (gunRenderer == null)
            {
                var gunChild = transform.Find("Gun");
                if (gunChild != null) gunRenderer = gunChild.GetComponent<SpriteRenderer>();
            }
            if (gunRenderer == null) return;

            Transform gunTransform = gunRenderer.transform;
            if (!placeholderCaptured)
            {
                // Remember the hand-made rectangle once, before it's ever swapped for art.
                placeholderSprite = gunRenderer.sprite;
                placeholderColor = gunRenderer.color;
                placeholderScale = gunTransform.localScale;
                placeholderPosition = gunTransform.localPosition;
                placeholderCaptured = true;
            }

            if (weapon == null || weapon.gunSprite == null)
            {
                gunRenderer.sprite = placeholderSprite;
                gunRenderer.color = placeholderColor;
                gunTransform.localScale = placeholderScale;
                gunTransform.localPosition = placeholderPosition;
                return;
            }

            float width = placeholderSprite != null
                ? placeholderSprite.bounds.size.x * Mathf.Abs(placeholderScale.x)
                : weapon.gunSize.x;
            Bounds art = weapon.gunSprite.bounds;
            float scale = art.size.x > 0.0001f ? width / art.size.x : 1f;

            gunRenderer.sprite = weapon.gunSprite;
            gunRenderer.color = weapon.GunTint;
            gunTransform.localScale = new Vector3(scale, scale, 1f);
            // Center the art on where the placeholder was, whatever the sprite's pivot.
            gunTransform.localPosition = placeholderPosition - new Vector3(art.center.x * scale, art.center.y * scale, 0f);
        }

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
