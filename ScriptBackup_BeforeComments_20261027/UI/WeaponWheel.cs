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
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class WeaponWheel : MonoBehaviour
    {
        [Tooltip("Needs a filled circle sprite; slices are radial-filled images.")]
        public Sprite circleSprite;
        [Range(0.05f, 1f)] public float slowTimeScale = 0.2f;
        public float radius = 170f;
        [Tooltip("Pointer distance (in 10%-of-screen-height units, or stick magnitude) before a slice is picked.")]
        public float pointerDeadzone = 0.35f;
        public Color sliceColor = new Color(0.15f, 0.15f, 0.18f, 0.85f);
        public Color highlightColor = new Color(0.45f, 0.45f, 0.5f, 0.95f);

        PlayerWeapons weapons;
        PlayerInputReader input;
        RectTransform root;
        readonly List<Image> slices = new List<Image>();
        readonly List<Text> labels = new List<Text>();
        bool open;
        int hovered = -1;
        float baseFixedDeltaTime;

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

            bool wantOpen = input.WheelHeld && weapons.Weapons.Count > 0;
            if (wantOpen && !open) Open();
            else if (!wantOpen && open) Close(select: true);

            if (open) UpdateHover();
        }

        void OnDisable()
        {
            if (open) Close(select: false);
        }

        void Open()
        {
            open = true;
            weapons.InputBlocked = true;
            Time.timeScale = slowTimeScale;
            Time.fixedDeltaTime = baseFixedDeltaTime * slowTimeScale;
            BuildSlices();
            hovered = weapons.CurrentIndex;
            root.gameObject.SetActive(true);
        }

        void Close(bool select)
        {
            open = false;
            if (select && hovered >= 0) weapons.Equip(hovered);
            weapons.InputBlocked = false;
            Time.timeScale = 1f;
            Time.fixedDeltaTime = baseFixedDeltaTime;
            root.gameObject.SetActive(false);
        }

        void BuildSlices()
        {
            foreach (Transform child in root) Destroy(child.gameObject);
            slices.Clear();
            labels.Clear();

            int count = weapons.Weapons.Count;
            float segment = 360f / count;
            for (int i = 0; i < count; i++)
            {
                var data = weapons.Weapons[i].data;
                var slice = UIFactory.Image(root, data.displayName + " Slice", circleSprite, sliceColor, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * radius * 2f);
                slice.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                slice.type = Image.Type.Filled;
                slice.fillMethod = Image.FillMethod.Radial360;
                slice.fillOrigin = (int)Image.Origin360.Top;
                slice.fillClockwise = true;
                // Leave a small gap between slices when there's more than one.
                slice.fillAmount = count > 1 ? (segment - 2f) / 360f : 1f;
                slice.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -i * segment - (count > 1 ? 1f : 0f));
                slices.Add(slice);

                float mid = (i + 0.5f) * segment * Mathf.Deg2Rad;
                Vector2 labelPos = new Vector2(Mathf.Sin(mid), Mathf.Cos(mid)) * radius * 0.6f;
                if (count == 1) labelPos = Vector2.zero;
                var label = UIFactory.Text(root, data.displayName + " Label", $"{i + 1}\n{data.displayName}", 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), labelPos, new Vector2(160f, 60f));
                label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                label.rectTransform.anchoredPosition = labelPos;
                label.color = data.color;
                labels.Add(label);
            }
        }

        void UpdateHover()
        {
            Vector2 pointer = input.GetWheelPointer();
            int count = slices.Count;
            if (count > 0 && pointer.magnitude > pointerDeadzone)
            {
                // 0 degrees at the top, increasing clockwise, matching the slice layout.
                float angle = Mathf.Repeat(Mathf.Atan2(pointer.x, pointer.y) * Mathf.Rad2Deg, 360f);
                hovered = Mathf.Clamp(Mathf.FloorToInt(angle / (360f / count)), 0, count - 1);
            }

            for (int i = 0; i < count; i++)
            {
                slices[i].color = i == hovered ? highlightColor : sliceColor;
                labels[i].fontStyle = i == hovered ? FontStyle.Bold : FontStyle.Normal;
            }
        }
    }
}
