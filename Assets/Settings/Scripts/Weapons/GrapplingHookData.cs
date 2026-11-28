using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// A weapon slot that holds a grappling hook instead of a gun. Create via Assets > Create > Fog World > Grappling Hook.
    /// PlayerWeapons hands this weapon to the player's GrapplingHook component instead of firing bullets,
    /// so the Ammo, Firing and Recoil settings inherited from WeaponData are not used.
    /// Color (inherited) colors the launcher and UI; Hook Color colors the rope and the hook's head.
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Grappling Hook", fileName = "NewGrapplingHook")]
    public class GrapplingHookData : WeaponData
    {
        [Header("Grappling Hook")]
        [Tooltip("How far the hook flies before giving up and coming back.")]
        public float maxRange = 25f;
        [Tooltip("Speed of the hook flying out (units/s).")]
        public float hookSpeed = 60f;
        [Tooltip("Speed of the hook coming back (units/s).")]
        public float retractSpeed = 80f;
        [Tooltip("How fast holding jump shortens the rope (units/s).")]
        public float reelSpeed = 10f;
        [Tooltip("Fastest the rope will snap something back to its length (units/s). Prevents violent yanks.")]
        public float maxPullSpeed = 30f;
        [Tooltip("Seconds before the hook can fire again. Counted from letting go, or from the hook getting back after a miss.")]
        public float cooldown = 0.4f;

        [Tooltip("Damage dealt to whatever the hook sticks into (anything with Health). 0 = none.")]
        [Min(0)] public int impactDamage = 1;

        [Tooltip("What the hook sticks to.")]
        public LayerMask attachMask;
        [Tooltip("What stops an enemy being pulled (it won't be dragged through these).")]
        public LayerMask solidMask;
        [Tooltip("Hooked to a block: detach when the player gets this close to where the hook landed.")]
        public float blockContactDistance = 0.5f;
        [Tooltip("If the player is ever this much farther away than the rope allows (e.g. after respawning), the rope snaps.")]
        public float breakDistance = 3f;

        [Header("Fog")]
        [Tooltip("Radius of the small light the hook carries, thinning fog along its path out and back. 0 = none.")]
        [Min(0f)] public float fogLightRadius = 1f;
        [Tooltip("Radius of fog thinned where the hook sticks. 0 = none.")]
        [Min(0f)] public float fogImpactRadius = 1.25f;
        [Tooltip("How fully the hook clears fog. 1 = completely (like a bullet), lower values only thin it out.")]
        [Range(0f, 1f)] public float fogClearStrength = 0.35f;

        [Header("Hook Visuals")]
        [Tooltip("Color of the rope and the hook's head (the head only when it's the plain square or Tint Hook Sprite is on). " +
                 "Separate from Color, which is used for the launcher and UI.")]
        public Color hookColor = new Color(0.85f, 0.75f, 0.55f, 1f);
        public float ropeWidth = 0.06f;
        [Tooltip("The hook's art, drawn pointing right with its tip on the right edge. " +
                 "Leave empty to use a plain square tinted with Hook Color.")]
        public Sprite hookSprite;
        [Tooltip("Tint the Hook Sprite with Hook Color. Off = draw the art in its own colors.")]
        public bool tintHookSprite;
        [Tooltip("Size of the hook's head in world units. With a Hook Sprite this is its length; " +
                 "its height follows the art's proportions.")]
        public float headSize = 0.3f;

        /// <summary>Color to draw the hook's head with: white for untinted art, otherwise Hook Color.</summary>
        public Color HookTint => hookSprite == null || tintHookSprite ? hookColor : Color.white;

        /// <summary>
        /// Draws the hook's head on <paramref name="headRenderer"/> at <paramref name="tipPosition"/>, pointing along
        /// <paramref name="direction"/>. Art is placed with its tip there and kept upright when pointing left;
        /// without art, <paramref name="placeholder"/> is drawn as a centered square.
        /// </summary>
        public void ApplyHookVisual(SpriteRenderer headRenderer, Sprite placeholder, Vector2 tipPosition, Vector2 direction)
        {
            Transform headTransform = headRenderer.transform;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.Euler(0f, 0f, angle);
            headTransform.rotation = rotation;
            headRenderer.color = HookTint;

            if (hookSprite == null)
            {
                headRenderer.sprite = placeholder;
                headTransform.localScale = Vector3.one * headSize;
                headTransform.position = tipPosition;
                return;
            }

            headRenderer.sprite = hookSprite;
            Bounds bounds = hookSprite.bounds;
            float scale = bounds.size.x > 0.0001f ? headSize / bounds.size.x : 1f;
            float flip = direction.x < 0f ? -1f : 1f; // Keep the art upright when the hook flies left.
            headTransform.localScale = new Vector3(scale, scale * flip, 1f);
            // Shift so the art's tip (right edge, vertical middle) lands on the tip position, whatever its pivot.
            Vector3 tipOffset = new Vector3(bounds.max.x * scale, bounds.center.y * scale * flip, 0f);
            headTransform.position = (Vector3)tipPosition - rotation * tipOffset;
        }
    }
}
