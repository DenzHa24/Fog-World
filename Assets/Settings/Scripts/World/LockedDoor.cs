using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// A solid door that opens when the player touches it carrying a key of its type, using the key up.
    /// Stays open for the rest of the session, even if its room unloads and loads again.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class LockedDoor : MonoBehaviour
    {
        public KeyType key;
        [Tooltip("Coloured with the key's colour (see KeyType's colour masking).")]
        public SpriteRenderer[] tintedParts;

        void OnValidate()
        {
            if (key != null) key.Tint(tintedParts);
        }

        void Awake()
        {
            if (UsedOnce.IsUsed(this)) gameObject.SetActive(false);
            else if (key != null) key.Tint(tintedParts);
        }

        // Stay, not Enter, so a player already leaning on the door opens it the moment they get the key.
        void OnCollisionStay2D(Collision2D collision)
        {
            var player = collision.collider.GetComponentInParent<PlayerLife>();
            if (player == null || !PlayerKeys.Of(player).TryUse(key)) return;
            UsedOnce.MarkUsed(this);
            gameObject.SetActive(false);
        }
    }
}
