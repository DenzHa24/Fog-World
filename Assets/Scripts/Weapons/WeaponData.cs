using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Tunable stats for one gun. Create more via Assets > Create > Fog World > Weapon.</summary>
    [CreateAssetMenu(menuName = "Fog World/Weapon", fileName = "NewWeapon")]
    public class WeaponData : ScriptableObject
    {
        public string displayName = "Weapon";
        [Tooltip("Placeholder color for the gun, tracers and UI.")]
        public Color color = Color.white;

        [Header("Ammo")]
        public int magazineSize = 6;
        [Tooltip("Seconds to reload (per shell if Reload One At A Time). Reloading only progresses while grounded.")]
        public float reloadTime = 1f;
        [Tooltip("Load one round per Reload Time (shotgun shells) instead of the whole magazine at once.")]
        public bool reloadOneAtATime;

        [Header("Firing")]
        public float fireCooldown = 0.2f;
        [Tooltip("Hold the trigger to keep firing.")]
        public bool automatic;
        public int pellets = 1;
        [Tooltip("Total spread cone in degrees, pellets are spread evenly across it.")]
        public float spreadAngle = 0f;
        [Tooltip("Random extra angle per pellet, in degrees.")]
        public float spreadJitter = 0f;
        public int damagePerPellet = 1;
        public float range = 20f;

        [Header("Recoil")]
        [Tooltip("Velocity pushed onto the player opposite the aim direction.")]
        public float recoilStrength = 8f;
        [Tooltip("Remove velocity fighting the recoil first, so it acts like a dash.")]
        public bool cancelOpposingVelocity;

        [Header("Fog")]
        [Tooltip("Fog cleared along each shot's path.")]
        public float fogClearPathRadius = 0.8f;
        [Tooltip("Fog cleared where each shot ends.")]
        public float fogClearHitRadius = 1.5f;

        [Header("Placeholder Visuals")]
        public Vector2 gunSize = new Vector2(0.7f, 0.18f);
        public float tracerWidth = 0.06f;
    }
}
