using FogWorld.Weapons;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Floating orb that refills the equipped gun on touch, even in mid-air. It then disappears for Cooldown seconds,
    /// showing a ring that fills up until it's back. Not used up if the gun is already full.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class AmmoOrb : MonoBehaviour
    {
        const int RingSegments = 32;

        [Min(0f)] public float cooldown = 5f;
        [Tooltip("How far the orb floats up and down, in world units.")]
        public float bobHeight = 0.15f;
        [Tooltip("Speed of the floating motion (radians per second).")]
        public float bobSpeed = 2.5f;

        [Header("Cooldown Ring")]
        public float ringRadius = 0.35f;
        public float ringWidth = 0.06f;
        public Color ringColor = new Color(1f, 1f, 1f, 0.6f);
        [Tooltip("Material for the ring's line. Empty = the default sprite material.")]
        public Material ringMaterial;

        [Tooltip("Hidden, with its children, while on cooldown. Empty = the first sprite found on this object or its children.")]
        public SpriteRenderer orbSprite;

        Collider2D trigger;
        LineRenderer ring;
        Vector3 basePosition;
        float readyAt = float.NegativeInfinity;

        bool Ready => Time.time >= readyAt;

        void Awake()
        {
            basePosition = transform.position;
            trigger = GetComponent<Collider2D>();
            if (orbSprite == null) orbSprite = GetComponentInChildren<SpriteRenderer>();
            CreateRing();
        }

        void Update()
        {
            bool ready = Ready;
            trigger.enabled = ready;
            if (orbSprite != null)
            {
                // Hide the sprite's children too (the core), but never deactivate this object or Update would stop.
                if (orbSprite.gameObject == gameObject) orbSprite.enabled = ready;
                else orbSprite.gameObject.SetActive(ready);
            }
            ring.enabled = !ready;

            if (ready) transform.position = basePosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);
            else DrawRing(1f - (readyAt - Time.time) / Mathf.Max(0.01f, cooldown));
        }

        // Stay, not Enter, so a player touching it with a full gun gets refilled as soon as they shoot while still inside.
        void OnTriggerStay2D(Collider2D other)
        {
            var weapons = other.GetComponentInParent<PlayerWeapons>();
            if (weapons == null || !Ready || !TryRefill(weapons.Current)) return;
            readyAt = Time.time + cooldown;
            transform.position = basePosition; // The ring sits where the orb rests.
        }

        /// <summary>Refills a gun that has ammo to gain. False (orb not used) for no gun, the hook, or a full magazine.</summary>
        public static bool TryRefill(WeaponInstance gun)
        {
            if (gun == null || gun.data is GrapplingHookData || gun.IsFull) return false;
            gun.Refill();
            return true;
        }

        void CreateRing()
        {
            ring = new GameObject("Cooldown Ring").AddComponent<LineRenderer>();
            ring.transform.SetParent(transform, false);
            ring.useWorldSpace = false;
            ring.startWidth = ring.endWidth = ringWidth;
            ring.startColor = ring.endColor = ringColor;
            if (ringMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader != null) ringMaterial = new Material(shader);
            }
            ring.sharedMaterial = ringMaterial;
            if (orbSprite != null)
            {
                ring.sortingLayerID = orbSprite.sortingLayerID;
                ring.sortingOrder = orbSprite.sortingOrder;
            }
            ring.enabled = false;
        }

        // Arc clockwise from 12 o'clock covering 'fraction' of a full circle.
        void DrawRing(float fraction)
        {
            int points = Mathf.Max(2, Mathf.CeilToInt(Mathf.Clamp01(fraction) * RingSegments) + 1);
            ring.positionCount = points;
            for (int i = 0; i < points; i++)
            {
                float angle = Mathf.PI * 0.5f - (float)i / (points - 1) * Mathf.Clamp01(fraction) * 2f * Mathf.PI;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * ringRadius);
            }
        }
    }
}
