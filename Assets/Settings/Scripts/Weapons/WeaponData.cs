using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// Tunable stats for one gun. Create more via Assets > Create > Fog World > Weapon.
    /// What each bullet does (speed, damage, fog, etc.) lives on the ProjectileData it fires.
    /// This is data only; WeaponInstance holds the per-gun runtime state (ammo, reload progress).
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Weapon", fileName = "NewWeapon")]
    public class WeaponData : ScriptableObject
    {
        [Tooltip("Name shown in the HUD and weapon wheel.")]
        public string displayName = "Weapon";
        [Tooltip("Placeholder color for the gun, bullets (unless the projectile overrides it) and UI.")]
        public Color color = Color.white;

        [Header("Ammo")]
        public int magazineSize = 6;
        [Tooltip("Seconds to reload (per shell if Reload One At A Time). Reloading progresses while grounded (plus a short grace period after leaving the ground) and keeps going while shooting.")]
        public float reloadTime = 1f;
        [Tooltip("Load one round per Reload Time (shotgun shells) instead of the whole magazine at once.")]
        public bool reloadOneAtATime;

        [Header("Firing")]
        [Tooltip("The bullet this gun fires.")]
        public ProjectileData projectile;
        [Tooltip("Minimum seconds between shots.")]
        public float fireCooldown = 0.2f;
        [Tooltip("Hold the trigger to keep firing.")]
        public bool automatic;
        [Tooltip("Bullets fired per shot.")]
        public int pellets = 1;
        [Tooltip("Total spread cone in degrees, pellets are spread evenly across it.")]
        public float spreadAngle = 0f;
        [Tooltip("Random extra angle per pellet, in degrees.")]
        public float spreadJitter = 0f;

        [Header("Recoil")]
        [Tooltip("Velocity pushed onto the player opposite the aim direction.")]
        public float recoilStrength = 8f;
        [Tooltip("Remove velocity fighting the recoil first, so it acts like a dash.")]
        public bool cancelOpposingVelocity;

        [Header("Audio")]
        [Tooltip("Sound played when this weapon fires.")]
        public AudioClip fireSound;
        [Tooltip("Sound played when trying to fire while empty.")]
        public AudioClip emptySound;
        [Tooltip("Sound played when this weapon finishes reloading (or loads a shell).")]
        public AudioClip reloadSound;

        [Header("Placeholder Visuals")]
        [Tooltip("Length (x) and thickness (y) of the gun sprite, in world units.")]
        public Vector2 gunSize = new Vector2(0.7f, 0.18f);

        /// <summary>
        /// Angle in degrees of pellet <paramref name="index"/> relative to the aim, spread evenly across Spread Angle
        /// (each pellet centered in its slice). No jitter: the caller adds that, so recorded shots replay the same.
        /// </summary>
        public float PelletAngle(int index) =>
            pellets > 1 ? Mathf.Lerp(-spreadAngle * 0.5f, spreadAngle * 0.5f, (index + 0.5f) / pellets) : 0f;
    }
}
