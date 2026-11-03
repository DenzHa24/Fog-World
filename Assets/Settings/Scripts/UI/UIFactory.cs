using UnityEngine;
using UnityEngine.UI;

namespace FogWorld.UI
{
    /// <summary>
    /// Helpers for building placeholder UI from code instead of laying it out in the editor.
    ///
    /// Quick primer on Unity UI positioning (RectTransform), since every helper here uses it:
    ///  - anchor: a point on the PARENT, in 0..1 coordinates. (0,1) = parent's top-left, (0.5,0.5) = center.
    ///  - pivot: a point on THIS element, same 0..1 coordinates. Rotation and scaling happen around it.
    ///  - anchoredPosition: offset in pixels from the anchor to the pivot.
    ///  - sizeDelta: with a single-point anchor (anchorMin == anchorMax, as here), this is just width/height.
    /// Setting pivot = anchor means "position this element's top-left from the parent's top-left" (and so on),
    /// which is the intuitive behaviour for HUD layout.
    /// </summary>
    public static class UIFactory
    {
        static Font font; // Cached after first load.

        /// <summary>Unity's built-in font, loaded lazily on first use.</summary>
        public static Font DefaultFont => font != null ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        static Font pixelFont; // Cached after first load.

        /// <summary>
        /// Press Start 2P pixel font (Assets/Resources/Fonts, OFL licence). Its glyphs sit on an 8px grid, so use
        /// font sizes that are multiples of 8 (16, 24, 32...) to keep every font pixel the same size.
        /// Falls back to the default font if the file is missing.
        /// </summary>
        public static Font PixelFont
        {
            get
            {
                if (pixelFont != null) return pixelFont;
                pixelFont = Resources.Load<Font>("Fonts/PressStart2P-Regular");
                if (pixelFont == null) return DefaultFont;
                // Dynamic fonts draw into a texture that Unity rebuilds as new characters appear; keep it unfiltered
                // so the text stays blocky instead of blurry.
                KeepPointFiltered(pixelFont);
                Font.textureRebuilt += KeepPointFiltered;
                return pixelFont;
            }
        }

        static void KeepPointFiltered(Font changed)
        {
            if (changed == pixelFont && changed.material != null && changed.material.mainTexture != null)
                changed.material.mainTexture.filterMode = FilterMode.Point;
        }

        /// <summary>Creates an empty UI element positioned as described in the class summary.</summary>
        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var uiObject = new GameObject(name, typeof(RectTransform));
            var rectTransform = (RectTransform)uiObject.transform;

            // false = keep local layout values instead of preserving world position (the right choice for UI).
            rectTransform.SetParent(parent, false);

            rectTransform.anchorMin = rectTransform.anchorMax = anchor;
            rectTransform.pivot = anchor;
            rectTransform.anchoredPosition = position;
            rectTransform.sizeDelta = size;
            return rectTransform;
        }

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rectTransform = Rect(parent, name, anchor, position, size);
            var image = rectTransform.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            // HUD graphics shouldn't block mouse clicks meant for the game.
            image.raycastTarget = false;
            return image;
        }

        public static Text Text(Transform parent, string name, string text, int fontSize, TextAnchor alignment, Vector2 anchor, Vector2 position, Vector2 size, Font fontOverride = null)
        {
            var rectTransform = Rect(parent, name, anchor, position, size);

            var label = rectTransform.gameObject.AddComponent<Text>();
            label.font = fontOverride != null ? fontOverride : DefaultFont;
            label.text = text;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.color = Color.white;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;   // Wrap long lines...
            label.verticalOverflow = VerticalWrapMode.Overflow;   // ...and let extra lines spill out instead of being cut off.

            // Dark outline so white text stays readable over bright fog lights.
            var outline = rectTransform.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            return label;
        }
    }
}
