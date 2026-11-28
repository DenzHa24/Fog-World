using System;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Gives the player a weapon on touch and equips it.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class WeaponPickup : MonoBehaviour, IGunPreview
    {
        const string GunChildName = "Gun";
        const string GlowChildName = "Glow"; // The orb glow: always shown, never treated as part of the gun.

        public WeaponData weapon;
        [Tooltip("Drag a sprite here to show it on this pickup (drawn pointing right). " +
                 "Empty = the weapon's Gun Sprite, or the placeholder rectangle if it has none.")]
        public Sprite gunSprite;
        [Tooltip("Shows the gun. Art replaces this renderer's placeholder at the same width. " +
                 "Empty = use a child named \"Gun\" (created when needed).")]
        public SpriteRenderer gunRenderer;
        // The Gun Renderer's original placeholder look, restored when there's no art to show.
        [SerializeField, HideInInspector] bool placeholderCaptured;
        [SerializeField, HideInInspector] Sprite placeholderSprite;
        [SerializeField, HideInInspector] Color placeholderColor = Color.white;
        [SerializeField, HideInInspector] Vector3 placeholderScale = Vector3.one;
        [SerializeField, HideInInspector] Vector3 placeholderPosition;
        [SerializeField, HideInInspector] float placeholderWidth; // Width of multi-piece placeholders, for sizing art.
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

        /// <summary>The art this pickup shows: its own Gun Sprite, else the weapon's, else null (placeholder).</summary>
        public Sprite DisplaySprite => gunSprite != null ? gunSprite : weapon != null ? weapon.gunSprite : null;

        /// <summary>Edit mode: shows the pickup's art (or the original placeholder).</summary>
        public void RefreshGunPreview() => ShowGunSprite();

        /// <summary>
        /// Shows the Display Sprite at the width the placeholder was laid out with, centered where it was.
        /// Pickups without a "Gun" child (placeholder built from several pieces) get one created for the art,
        /// and their placeholder pieces are hidden while art shows. Without any art the placeholder is restored.
        /// Safe to call repeatedly.
        /// </summary>
        void ShowGunSprite()
        {
            if (gunRenderer == null)
            {
                var gunChild = transform.Find(GunChildName);
                if (gunChild != null) gunRenderer = gunChild.GetComponent<SpriteRenderer>();
            }
            Sprite artSprite = DisplaySprite;
            if (gunRenderer == null)
            {
                if (artSprite == null) return; // Nothing to draw, and the placeholder pieces are untouched.
                gunRenderer = CreateGunRenderer();
            }

            Transform gunTransform = gunRenderer.transform;
            if (!placeholderCaptured)
            {
                // Remember the hand-made placeholder once, before it's ever swapped for art.
                placeholderSprite = gunRenderer.sprite;
                placeholderColor = gunRenderer.color;
                placeholderScale = gunTransform.localScale;
                placeholderPosition = gunTransform.localPosition;
                placeholderCaptured = true;
            }

            SetPlaceholderPiecesVisible(artSprite == null);
            if (artSprite == null)
            {
                gunRenderer.sprite = placeholderSprite;
                gunRenderer.color = placeholderColor;
                gunTransform.localScale = placeholderScale;
                gunTransform.localPosition = placeholderPosition;
                return;
            }

            float width = placeholderSprite != null ? placeholderSprite.bounds.size.x * Mathf.Abs(placeholderScale.x)
                : placeholderWidth > 0f ? placeholderWidth
                : weapon != null ? weapon.gunSize.x : 0.6f;
            Bounds art = artSprite.bounds;
            float scale = art.size.x > 0.0001f ? width / art.size.x : 1f;

            gunRenderer.enabled = true;
            gunRenderer.sprite = artSprite;
            // Art keeps its own colors unless the weapon asks for tinting.
            gunRenderer.color = weapon != null && weapon.tintGunSprite ? weapon.color : Color.white;
            gunTransform.localScale = new Vector3(scale, scale, 1f);
            // Center the art on where the placeholder was, whatever the sprite's pivot.
            gunTransform.localPosition = placeholderPosition - new Vector3(art.center.x * scale, art.center.y * scale, 0f);
        }

        /// <summary>
        /// Adds a "Gun" child to draw art on, centered on (and as wide as) the pickup's placeholder pieces,
        /// drawn on top of them with the same sorting layer and material.
        /// </summary>
        SpriteRenderer CreateGunRenderer()
        {
            var go = new GameObject(GunChildName) { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            var gunArt = go.AddComponent<SpriteRenderer>();

            bool found = false;
            Bounds pieces = default;
            SpriteRenderer template = null;
            foreach (var piece in GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (piece == gunArt || piece.name == GlowChildName) continue;
                if (template == null || piece.sortingOrder > template.sortingOrder) template = piece;
                if (!found) { pieces = piece.bounds; found = true; }
                else pieces.Encapsulate(piece.bounds);
            }
            if (template == null)
            {
                var glow = transform.Find(GlowChildName);
                if (glow != null) template = glow.GetComponent<SpriteRenderer>();
            }
            if (template != null)
            {
                gunArt.sortingLayerID = template.sortingLayerID;
                gunArt.sortingOrder = template.sortingOrder + (template.name == GlowChildName ? 1 : 0);
                gunArt.sharedMaterial = template.sharedMaterial;
            }
            if (found)
            {
                go.transform.position = new Vector3(pieces.center.x, pieces.center.y, transform.position.z);
                placeholderWidth = pieces.size.x / Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
            }

#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Add Pickup Gun Art");
#endif
            return gunArt;
        }

        /// <summary>Shows or hides the pickup's other sprites (placeholder pieces), but never the glow or the gun art.</summary>
        void SetPlaceholderPiecesVisible(bool visible)
        {
            foreach (var piece in GetComponentsInChildren<SpriteRenderer>(true))
                if (piece != gunRenderer && piece.name != GlowChildName) piece.enabled = visible;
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
