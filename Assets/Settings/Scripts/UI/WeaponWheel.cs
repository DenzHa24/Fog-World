using System.Collections.Generic;
using FogWorld.Player;
using FogWorld.Weapons;
using UnityEngine;
using UnityEngine.UI;

namespace FogWorld.UI
{
    /// <summary>
    /// Hold Right Click / Left Trigger: time slows, shooting is disabled, and a radial menu of owned
    /// weapons appears. Point at a slice (mouse or right stick) and release to equip it.
    ///
    /// Angle convention used throughout: 0 degrees = straight up, increasing CLOCKWISE (like a clock face).
    /// This differs from the usual math convention (0 = right, counter-clockwise), so watch for it below.
    ///
    /// Two kinds of index appear below:
    ///   slot   = position on the wheel (0 = the slice starting at the top, then clockwise).
    ///   weapon = index into PlayerWeapons.Weapons (also the hotkey number minus one).
    /// They're the same unless Reverse Order is ticked; SlotToWeapon converts between them.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class WeaponWheel : MonoBehaviour
    {
        // Degrees of empty space left between neighbouring slices.
        const float SliceGapDegrees = 2f;
        // Labels sit at this fraction of the radius from the center.
        const float LabelRadiusFraction = 0.6f;

        [Tooltip("Needs a filled circle sprite; slices are radial-filled images.")]
        public Sprite circleSprite;
        [Tooltip("Game speed while the wheel is open (1 = normal speed).")]
        [Range(0.05f, 1f)] public float slowTimeScale = 0.2f;

        [Header("Size")]
        [Tooltip("Scales the whole wheel uniformly: slices, labels and text together. Can be tweaked live in Play mode.")]
        [Range(0.25f, 3f)] public float wheelScale = 1f;
        [Tooltip("Wheel radius in pixels (before Wheel Scale). Spreads the slices out without changing the text size. " +
                 "This is the MINIMUM radius when Scale With Weapon Count is on.")]
        public float radius = 170f;
        [Tooltip("Grow the wheel as more weapons are owned, so labels never crowd or overlap.")]
        public bool scaleWithWeaponCount = true;
        [Tooltip("Minimum distance in pixels (before Wheel Scale) between neighbouring labels' centers. " +
                 "With Scale With Weapon Count on, the radius grows until this spacing fits.")]
        public float minLabelSpacing = 130f;
        [Tooltip("Upper limit for the grown radius in pixels (before Wheel Scale), so a huge arsenal can't fill the screen.")]
        public float maxRadius = 400f;

        [Header("Order")]
        [Tooltip("Lay weapons out in reverse: the last weapon gets the first slot (starting at the top, going clockwise). " +
                 "Only affects the wheel; hotkeys and the numbers on each slice stay the same.")]
        public bool reverseOrder;

        [Header("Input")]
        [Tooltip("Pointer distance (in 10%-of-screen-height units, or stick magnitude) before a slice is picked.")]
        public float pointerDeadzone = 0.35f;

        [Header("Colors")]
        public Color sliceColor = new Color(0.15f, 0.15f, 0.18f, 0.85f);
        public Color highlightColor = new Color(0.45f, 0.45f, 0.5f, 0.95f);

        PlayerWeapons weapons;
        PlayerInputReader input;
        RectTransform root;                                   // Parent of all slices/labels; toggled on and off.
        readonly List<Image> slices = new List<Image>();     // Indexed by SLOT.
        readonly List<Text> labels = new List<Text>();       // Indexed by SLOT.
        bool open;
        int hovered = -1;                                     // WEAPON index of the highlighted weapon, -1 = none.
        float baseFixedDeltaTime;                             // The physics step at normal speed, restored on close.

        void Awake()
        {
            weapons = FindAnyObjectByType<PlayerWeapons>();
            input = weapons != null ? weapons.GetComponent<PlayerInputReader>() : null;
            baseFixedDeltaTime = Time.fixedDeltaTime;

            root = UIFactory.Rect(transform, "Weapon Wheel", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * radius * 2f);
            root.gameObject.SetActive(false);
        }

        void Update()
        {
            if (weapons == null || input == null) return;

            // Open on press, close (and equip) on release; edge-detected against the 'open' flag.
            bool wantOpen = input.WheelHeld && weapons.Weapons.Count > 0;
            if (wantOpen && !open) Open();
            else if (!wantOpen && open) Close(select: true);

            if (open)
            {
                ApplyScale(); // Every frame while open, so Wheel Scale can be tuned live in the Inspector.
                UpdateHover();
            }
        }

        // Safety net: never leave the game stuck in slow-mo if this object is disabled mid-use.
        void OnDisable()
        {
            if (open) Close(select: false);
        }

        void Open()
        {
            open = true;
            weapons.InputBlocked = true;

            // Slow motion. fixedDeltaTime is scaled too: physics normally steps every 0.02 s of GAME time,
            // so at 0.2x speed it would only step every 0.1 s of real time and look choppy.
            // Scaling it keeps physics updates just as frequent in real time.
            Time.timeScale = slowTimeScale;
            Time.fixedDeltaTime = baseFixedDeltaTime * slowTimeScale;

            BuildSlices(); // Rebuilt each time because the player may have picked up new weapons.
            ApplyScale();
            hovered = weapons.CurrentIndex;
            root.gameObject.SetActive(true);
        }

        void Close(bool select)
        {
            open = false;
            if (select && hovered >= 0) weapons.Equip(hovered);
            weapons.InputBlocked = false;

            Time.timeScale = PauseMenu.isPaused ? 0f : 1f; // Closing because the game paused mustn't unpause it.
            Time.fixedDeltaTime = baseFixedDeltaTime;
            root.gameObject.SetActive(false);
        }

        /// <summary>
        /// Uniform scale on the root: every child (slices, labels, text) scales with it, so nothing needs rebuilding.
        /// Hover detection is angle-based, so it's unaffected by scale.
        /// </summary>
        void ApplyScale() => root.localScale = Vector3.one * wheelScale;

        /// <summary>
        /// Which weapon sits in a given wheel slot. Reversing is its own inverse,
        /// so the same function also converts a weapon index back to its slot.
        /// </summary>
        int SlotToWeapon(int slot, int count) => reverseOrder ? count - 1 - slot : slot;

        /// <summary>
        /// Radius used for a wheel with <paramref name="count"/> weapons.
        /// Labels sit on a circle of radius r * LabelRadiusFraction, so neighbouring labels are
        /// (2 * PI * r * LabelRadiusFraction) / count apart along it. Solving that for r gives the
        /// smallest radius at which minLabelSpacing fits; the wheel never shrinks below Radius.
        /// </summary>
        float RadiusFor(int count)
        {
            if (!scaleWithWeaponCount || count <= 1) return radius;
            float needed = minLabelSpacing * count / (2f * Mathf.PI * LabelRadiusFraction);
            return Mathf.Clamp(needed, radius, Mathf.Max(radius, maxRadius));
        }

        void BuildSlices()
        {
            foreach (Transform child in root) Destroy(child.gameObject);
            slices.Clear();
            labels.Clear();

            int count = weapons.Weapons.Count;
            float wheelRadius = RadiusFor(count);

            // The root's size follows the radius, so a changed Radius takes effect the next time the wheel opens.
            root.sizeDelta = Vector2.one * wheelRadius * 2f;

            float segmentDegrees = 360f / count;
            bool hasGaps = count > 1; // A single weapon gets a full, gapless circle.

            for (int slot = 0; slot < count; slot++)
            {
                int weaponIndex = SlotToWeapon(slot, count);
                var data = weapons.Weapons[weaponIndex].data;

                // --- Slice ---
                // Trick: each slice is a full circle image using "Radial360" fill, which draws only a
                // pie-wedge of fillAmount * 360 degrees starting from the top and going clockwise.
                // The wedge is then rotated into position.
                var slice = UIFactory.Image(root, data.displayName + " Slice", circleSprite, sliceColor, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * wheelRadius * 2f);
                slice.rectTransform.pivot = new Vector2(0.5f, 0.5f); // Rotate around the circle's center.
                slice.type = Image.Type.Filled;
                slice.fillMethod = Image.FillMethod.Radial360;
                slice.fillOrigin = (int)Image.Origin360.Top;
                slice.fillClockwise = true;

                // Leave a small gap between slices when there's more than one.
                slice.fillAmount = hasGaps ? (segmentDegrees - SliceGapDegrees) / 360f : 1f;

                // Unity's Z rotation is counter-clockwise, so negate to step clockwise.
                // The extra half-gap (1 degree) centers each wedge within its segment.
                slice.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -slot * segmentDegrees - (hasGaps ? SliceGapDegrees * 0.5f : 0f));
                slices.Add(slice);

                // --- Label at the middle of the segment ---
                // (sin, cos) instead of the usual (cos, sin) because our 0 degrees is "up" and we go clockwise.
                float midAngleRadians = (slot + 0.5f) * segmentDegrees * Mathf.Deg2Rad;
                Vector2 labelPosition = new Vector2(Mathf.Sin(midAngleRadians), Mathf.Cos(midAngleRadians)) * wheelRadius * LabelRadiusFraction;
                if (count == 1) labelPosition = Vector2.zero;

                // The number is the weapon's hotkey, so it stays correct even when the wheel is reversed.
                var label = UIFactory.Text(root, data.displayName + " Label", $"{weaponIndex + 1}\n{data.displayName}", 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), labelPosition, new Vector2(160f, 60f));
                label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                label.rectTransform.anchoredPosition = labelPosition; // Re-applied because changing the pivot shifts the element.
                label.color = data.color;
                labels.Add(label);
            }
        }

        void UpdateHover()
        {
            Vector2 pointer = input.GetWheelPointer();
            int count = slices.Count;

            // Inside the deadzone the previous selection is kept, so a small twitch doesn't change it.
            if (count > 0 && pointer.magnitude > pointerDeadzone)
            {
                // 0 degrees at the top, increasing clockwise, matching the slice layout.
                // Atan2(x, y) with the arguments SWAPPED (normally Atan2(y, x)) gives exactly that convention.
                // Repeat wraps the -180..180 result into 0..360.
                float pointerAngle = Mathf.Repeat(Mathf.Atan2(pointer.x, pointer.y) * Mathf.Rad2Deg, 360f);
                int hoveredSlot = Mathf.Clamp(Mathf.FloorToInt(pointerAngle / (360f / count)), 0, count - 1);
                hovered = SlotToWeapon(hoveredSlot, count);
            }

            for (int slot = 0; slot < count; slot++)
            {
                bool isHovered = SlotToWeapon(slot, count) == hovered;
                slices[slot].color = isHovered ? highlightColor : sliceColor;
                labels[slot].fontStyle = isHovered ? FontStyle.Bold : FontStyle.Normal;
            }
        }
    }
}
