using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// A weapon slot that holds a grappling hook instead of a gun. Create via Assets > Create > Fog World > Grappling Hook.
    /// PlayerWeapons hands this weapon to the player's GrapplingHook component instead of firing bullets,
    /// so the Ammo, Firing and Recoil settings inherited from WeaponData are not used.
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
        public float ropeWidth = 0.06f;
        public float headSize = 0.3f;
    }
}
