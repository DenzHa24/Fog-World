using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>A key lying in the level: the player picks it up on touch. Stays gone if its room reloads.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class KeyPickup : MonoBehaviour
    {
        public KeyType key;
        [Tooltip("Coloured with the key's colour (see KeyType's colour masking).")]
        public SpriteRenderer[] tintedParts;
        [Tooltip("How far the key floats up and down, in world units.")]
        public float bobHeight = 0.15f;
        [Tooltip("Speed of the floating motion (radians per second).")]
        public float bobSpeed = 2.5f;

        Vector3 basePosition;

        void OnValidate()
        {
            if (key != null) key.Tint(tintedParts);
        }

        void Awake()
        {
            if (UsedOnce.IsUsed(this))
            {
                Destroy(gameObject);
                return;
            }
            basePosition = transform.position;
            if (key != null) key.Tint(tintedParts);
        }

        void Update() => transform.position = basePosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);

        void OnTriggerEnter2D(Collider2D other)
        {
            var player = other.GetComponentInParent<PlayerLife>();
            if (player == null || key == null) return;
            PlayerKeys.Of(player).Add(key);
            UsedOnce.MarkUsed(this);
            Destroy(gameObject);
        }
    }
}
