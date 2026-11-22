using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// Tunable stats for one kind of bullet. Weapons reference one of these.
    /// Create more via Assets > Create > Fog World > Projectile.
    /// This is data only; Projectile reads it at runtime.
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Projectile", fileName = "NewProjectile")]
    public class ProjectileData : ScriptableObject
    {
        [Header("Flight")]
        [Tooltip("Starting speed in world units per second.")]
        public float speed = 30f;
        [Tooltip("Maximum distance travelled before the bullet disappears, in world units.")]
        public float range = 20f;
        [Tooltip("Maximum seconds alive. 0 = limited by Range only.")]
        public float lifetime = 0f;
        [Tooltip("Downward acceleration in world units per second squared. 0 = flies straight.")]
        public float gravity = 0f;

        [Header("Hit")]
        public int damage = 1;
        [Tooltip("Impulse pushing what it hits along the bullet's direction. Only affects targets with a Rigidbody2D.")]
        public float knockback = 0f;
        [Tooltip("Bullet radius in world units, used for both collision and the sprite.")]
        [Min(0f)] public float size = 0.1f;

        [Header("Explosion")]
        [Tooltip("Explodes on contact, dealing Damage to everything within this radius (once each) instead of a single hit. 0 = no explosion.")]
        [Min(0f)] public float explosionRadius = 0f;
        [Tooltip("Impulse pushing physics objects away from the blast centre.")]
        public float explosionKnockback = 8f;
        [Tooltip("Sprite of the blast flash, scaled to the radius. Empty = no flash.")]
        public Sprite explosionSprite;
        public Color explosionColor = new Color(1f, 0.55f, 0.15f, 0.85f);
        [Tooltip("Sound played at the blast. Empty = silent.")]
        public AudioClip explosionSound;

        [Header("Fog")]
        [Tooltip("Radius of the light the bullet carries, clearing fog around it as it flies. Refills behind it like all fog. 0 = none.")]
        [Min(0f)] public float fogLightRadius = 1.5f;
        [Tooltip("Radius of fog cleared where the bullet hits something. 0 = none.")]
        [Min(0f)] public float fogImpactRadius = 1.8f;
        [Tooltip("How fully the bullet clears fog. 1 = completely, lower values only thin it out.")]
        [Range(0f, 1f)] public float fogClearStrength = 1f;

        [Header("Placeholder Visuals")]
        [Tooltip("Sprite drawn for the bullet, scaled to Size. Empty = no sprite (trail only).")]
        public Sprite sprite;
        [Tooltip("Tint the bullet with the firing weapon's color instead of Color below.")]
        public bool useWeaponColor = true;
        public Color color = Color.white;
        [Tooltip("Seconds the trail behind the bullet lasts. 0 = no trail.")]
        [Min(0f)] public float trailTime = 0.05f;
    }
}
