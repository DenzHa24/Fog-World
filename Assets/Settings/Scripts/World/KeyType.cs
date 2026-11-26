using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// One key colour. A key opens one locked door of the same KeyType and is used up.
    /// Create via Assets > Create > Fog World > Key Type.
    ///
    /// Colour masking: art is split into a tinted layer (drawn white/greyscale, multiplied by Color) and an optional
    /// untinted detail layer drawn on top, so one sprite pair serves every key colour.
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Key Type", fileName = "NewKeyType")]
    public class KeyType : ScriptableObject
    {
        public string displayName = "Key";
        public Color color = Color.white;

        [Header("HUD Icon")]
        [Tooltip("Tinted with Color. Empty = a plain square.")]
        public Sprite iconTint;
        [Tooltip("Drawn untinted on top of Icon Tint. Optional.")]
        public Sprite iconDetail;

        /// <summary>Colours the tinted layer of a key or door.</summary>
        public void Tint(SpriteRenderer[] tintedParts)
        {
            if (tintedParts == null) return;
            foreach (var part in tintedParts)
                if (part != null) part.color = color;
        }
    }
}
