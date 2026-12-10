using System.Collections.Generic;
using FogWorld.Player;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEngine;
using UnityEngine.UI;

namespace FogWorld.UI
{
    /// <summary>
    /// Placeholder HUD built at runtime: hearts, current weapon + ammo + reload bar, keys carried,
    /// the corner map, the speedrun timer, the tutorial prompt for the current room, and big center messages.
    ///
    /// Update strategy: hearts and the prompt are event-driven (only redrawn when something changes),
    /// while ammo and the reload bar are refreshed every frame because they change constantly.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class HUD : MonoBehaviour
    {
        // --- Layout (pixels). Everything in the top-left block is offset from the screen's top-left corner. ---
        const float LeftMargin = 24f;
        const float HeartSpacing = 56f;
        const float HeartSize = 48f;
        const float HeartRowHeight = 52f;
        const float AmmoPipSpacing = 20f;
        const float KeySize = 28f;
        const float KeySpacing = 36f;

        [Tooltip("Plain square sprite used for the reload bar and the prompt panel, and for hearts and ammo without their own sprites.")]
        public Sprite squareSprite;
        [Tooltip("Color for missing hearts and spent ammo when they use the square, or have no Empty sprite of their own.")]
        public Color emptyColor = new Color(0.2f, 0.2f, 0.22f, 0.8f);

        [Header("Hearts")]
        [Tooltip("Art for a full heart, drawn in its own colors. Empty = the square tinted with Heart Color.")]
        public Sprite heartSprite;
        [Tooltip("Art for a lost heart. Empty = the Heart Sprite greyed out with Empty Color.")]
        public Sprite emptyHeartSprite;
        [Tooltip("Color of full hearts when no Heart Sprite is set.")]
        public Color heartColor = new Color(0.9f, 0.2f, 0.25f);

        [Header("Ammo")]
        [Tooltip("Art for a loaded round, drawn in its own colors. Empty = the square tinted with the weapon's Color.")]
        public Sprite ammoSprite;
        [Tooltip("Art for a spent round. Empty = the Ammo Sprite greyed out with Empty Color.")]
        public Sprite emptyAmmoSprite;

        [Header("Messages")]
        [Tooltip("Seconds a big center message stays on screen (real time, unaffected by slow-mo).")]
        public float messageDuration = 4f;

        PlayerLife player;
        PlayerWeapons weapons;
        PlayerController controller;
        PlayerKeys keys;

        readonly List<Image> hearts = new List<Image>();
        readonly List<Image> ammoPips = new List<Image>();
        readonly List<GameObject> keyIcons = new List<GameObject>();
        RectTransform heartRow, ammoRow, keyRow;
        Text weaponName, reloadHint, promptText, messageText;
        Image reloadBar, promptPanel;

        // Which weapon the current ammo pips were built for, so they're only rebuilt when the weapon changes.
        WeaponData pipsBuiltFor;
        float messageUntil; // Time.unscaledTime when the center message should disappear.

        void Awake()
        {
            // Find the player by component type rather than needing it dragged into the Inspector.
            player = FindAnyObjectByType<PlayerLife>();
            weapons = player != null ? player.GetComponent<PlayerWeapons>() : null;
            controller = player != null ? player.GetComponent<PlayerController>() : null;
            keys = player != null ? PlayerKeys.Of(player) : null;
            Build();
        }

        // Subscriptions happen in Start (not Awake) so RoomStreamManager.Instance and the player's
        // weapons have already been set up in their own Awake.
        void Start()
        {
            if (player != null)
            {
                player.Health.Changed += RefreshHearts;
                RefreshHearts();
            }

            if (weapons != null) weapons.Changed += RebuildAmmoPips;
            RebuildAmmoPips();

            if (keys != null) keys.Changed += RebuildKeys;
            RebuildKeys();

            if (RoomStreamManager.Instance != null) RoomStreamManager.Instance.RoomChanged += OnRoomChanged;

            // Static events: any room or pickup in the scene can notify us without a direct reference.
            Room.AnyCleared += OnRoomCleared;
            WeaponPickup.Collected += OnPickup;
            RefreshPrompt();
        }

        // Always unsubscribe. Static events in particular would keep calling into a destroyed HUD
        // (e.g. after a scene reload) and throw errors.
        void OnDestroy()
        {
            if (player != null) player.Health.Changed -= RefreshHearts;
            if (weapons != null) weapons.Changed -= RebuildAmmoPips;
            if (keys != null) keys.Changed -= RebuildKeys;
            if (RoomStreamManager.Instance != null) RoomStreamManager.Instance.RoomChanged -= OnRoomChanged;
            Room.AnyCleared -= OnRoomCleared;
            WeaponPickup.Collected -= OnPickup;
        }

        /// <summary>Creates every HUD element once. See UIFactory for how anchor/position/size work.</summary>
        const int PromptFontSize = 24;
        const float PromptPanelWidth = 1240f; // Leaves room for the corner map, down to 16:10 screens.
        const float PromptPadding = 20f;

        void Build()
        {
            // --- Top-left: hearts, weapon name, ammo, reload bar, reload hint, keys carried (stacked downward). ---
            // Negative Y moves down, because the anchor is the top edge.
            Vector2 topLeft = new Vector2(0f, 1f);
            heartRow = UIFactory.Rect(transform, "Hearts", topLeft, new Vector2(LeftMargin, -24f), new Vector2(400f, HeartRowHeight));
            float belowHearts = -24f - HeartRowHeight; // Everything under the hearts is placed from their bottom edge.
            weaponName = UIFactory.Text(transform, "Weapon Name", "", 22, TextAnchor.MiddleLeft, topLeft, new Vector2(LeftMargin, belowHearts - 10f), new Vector2(400f, 28f));
            ammoRow = UIFactory.Rect(transform, "Ammo", topLeft, new Vector2(LeftMargin, belowHearts - 44f), new Vector2(400f, 18f));

            // A "Filled" image draws only fillAmount (0..1) of itself, which makes a progress bar for free.
            reloadBar = UIFactory.Image(transform, "Reload Bar", squareSprite, Color.white, topLeft, new Vector2(LeftMargin, belowHearts - 68f), new Vector2(120f, 6f));
            reloadBar.type = Image.Type.Filled;
            reloadBar.fillMethod = Image.FillMethod.Horizontal;

            reloadHint = UIFactory.Text(transform, "Reload Hint", "", 16, TextAnchor.MiddleLeft, topLeft, new Vector2(LeftMargin, belowHearts - 84f), new Vector2(400f, 22f));

            keyRow = UIFactory.Rect(transform, "Keys", topLeft, new Vector2(LeftMargin, belowHearts - 114f), new Vector2(400f, KeySize));

            // --- Top-center: tutorial prompt on a translucent panel. ---
            Vector2 top = new Vector2(0.5f, 1f);
            promptPanel = UIFactory.Image(transform, "Prompt Panel", squareSprite, new Color(0f, 0f, 0f, 0.6f), top, new Vector2(0f, -16f), new Vector2(PromptPanelWidth, 120f));
            // Pixel font at 24 (3x its 8px grid) so every font pixel is the same size. Height is fitted to the text in RefreshPrompt.
            promptText = UIFactory.Text(promptPanel.transform, "Prompt", "", PromptFontSize, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PromptPanelWidth - 2f * PromptPadding, 100f), UIFactory.PixelFont);
            promptText.lineSpacing = 1.5f; // The pixel font's lines sit tight; give them room to breathe.
            var promptOutline = promptText.GetComponent<Outline>();
            if (promptOutline != null) promptOutline.effectDistance = new Vector2(PromptFontSize / 8f, -PromptFontSize / 8f); // One font pixel, so the outline looks pixel-art too.

            // --- Screen center: big temporary messages (e.g. "Room cleared!"). ---
            messageText = UIFactory.Text(transform, "Message", "", 48, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1200f, 80f));

            // --- Top-right: speedrun timer, just under the map. ---
            Vector2 topRight = new Vector2(1f, 1f);
            UIFactory.Text(transform, "Speedrun Timer", "", 24, TextAnchor.UpperRight, topRight, new Vector2(-LeftMargin, -24f - CornerMap.Height - 12f), new Vector2(400f, 24f), UIFactory.PixelFont)
                .gameObject.AddComponent<SpeedrunTimer>();

            // --- Top-right: map, clear of the centered prompt panel. Last, so the full map covers everything else. ---
            CornerMap.Create(transform, squareSprite, player != null ? player.transform : null, topRight, new Vector2(-LeftMargin, -24f));
        }

        void RefreshHearts()
        {
            int max = player.Health.maxHealth;

            // Hearts are pooled: create more if max health grew, but never destroy any;
            // extras are just hidden below.
            while (hearts.Count < max)
            {
                var heart = UIFactory.Image(heartRow, "Heart", squareSprite, heartColor, new Vector2(0f, 0.5f), new Vector2(hearts.Count * HeartSpacing, 0f), new Vector2(HeartSize, HeartSize));
                heart.preserveAspect = true; // Heart art keeps its shape inside the slot.
                hearts.Add(heart);
            }

            for (int i = 0; i < hearts.Count; i++)
            {
                hearts[i].gameObject.SetActive(i < max);
                SetIcon(hearts[i], i < player.Health.Current, heartSprite, emptyHeartSprite, heartColor); // Filled vs. empty heart.
            }
        }

        /// <summary>
        /// Styles a heart or ammo pip. With art: the full or empty sprite in its own colors, or the full sprite greyed
        /// out with Empty Color when there's no empty art. Without art: the square tinted <paramref name="squareColor"/>
        /// when full, Empty Color when not.
        /// </summary>
        void SetIcon(Image icon, bool full, Sprite fullArt, Sprite emptyArt, Color squareColor)
        {
            if (fullArt == null)
            {
                icon.sprite = squareSprite;
                icon.color = full ? squareColor : emptyColor;
                return;
            }
            bool hasEmptyArt = !full && emptyArt != null;
            icon.sprite = hasEmptyArt ? emptyArt : fullArt;
            icon.color = full || hasEmptyArt ? Color.white : emptyColor;
        }

        /// <summary>Recreates one pip per magazine round, but only if the equipped weapon changed.</summary>
        void RebuildAmmoPips()
        {
            var current = weapons != null ? weapons.Current : null;
            WeaponData data = current?.data;

            // Same weapon as last time and pips already exist: nothing to rebuild.
            // (Called every frame from Update, so this check keeps it cheap.)
            if (data == pipsBuiltFor && ammoPips.Count > 0) return;
            pipsBuiltFor = data;

            foreach (var pip in ammoPips) Destroy(pip.gameObject);
            ammoPips.Clear();
            if (data == null || data is GrapplingHookData) return; // The hook has no ammo to show.

            for (int i = 0; i < data.magazineSize; i++)
            {
                var pip = UIFactory.Image(ammoRow, "Pip", squareSprite, data.color, new Vector2(0f, 0.5f), new Vector2(i * AmmoPipSpacing, 0f), new Vector2(14f, 18f));
                pip.preserveAspect = true; // Ammo art keeps its shape inside the slot.
                ammoPips.Add(pip);
            }
        }

        /// <summary>One icon per key carried: the key colour's tinted layer, with its untinted detail on top.</summary>
        void RebuildKeys()
        {
            foreach (var icon in keyIcons) Destroy(icon);
            keyIcons.Clear();
            if (keys == null) return;

            for (int i = 0; i < keys.Keys.Count; i++)
            {
                KeyType key = keys.Keys[i];
                Sprite tint = key.iconTint != null ? key.iconTint : squareSprite;
                var icon = UIFactory.Image(keyRow, key.displayName, tint, key.color, new Vector2(0f, 0.5f), new Vector2(i * KeySpacing, 0f), new Vector2(KeySize, KeySize));
                if (key.iconDetail != null)
                    UIFactory.Image(icon.transform, "Detail", key.iconDetail, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(KeySize, KeySize));
                keyIcons.Add(icon.gameObject);
            }
        }

        void Update()
        {
            var current = weapons != null ? weapons.Current : null;
            weaponName.text = current != null ? current.data.displayName : "";

            if (current != null)
            {
                RebuildAmmoPips();

                // Loaded rounds use the ammo art (or the weapon's color), spent ones the empty look.
                for (int i = 0; i < ammoPips.Count; i++)
                    SetIcon(ammoPips[i], i < current.Ammo, ammoSprite, emptyAmmoSprite, current.data.color);

                bool needsReload = !current.IsFull;
                reloadBar.enabled = needsReload;
                reloadBar.fillAmount = current.ReloadFraction;
                reloadBar.color = current.data.color;

                // Note: this checks IsGrounded directly, so the hint appears the moment the player leaves the
                // ground, even though reloading actually continues for PlayerWeapons.reloadCoyoteTime after that.
                bool airborne = controller != null && !controller.IsGrounded;
                reloadHint.text = needsReload && airborne ? "Land to reload" : "";
            }
            else
            {
                reloadBar.enabled = false;
                reloadHint.text = "";
            }

            // Unscaled time so the weapon wheel's slow-mo doesn't make messages linger.
            if (messageText.text.Length > 0 && Time.unscaledTime > messageUntil) messageText.text = "";
        }

        void OnRoomChanged(Room room) => RefreshPrompt();

        void OnRoomCleared(Room room)
        {
            if (!string.IsNullOrEmpty(room.clearedMessage)) ShowMessage(room.clearedMessage);

            // The room's prompt may have switched to its "cleared" text.
            if (RoomStreamManager.Instance != null && room == RoomStreamManager.Instance.CurrentRoom) RefreshPrompt();
        }

        // The pickup has already written its message into its room's prompt.
        void OnPickup(string message) => RefreshPrompt();

        void RefreshPrompt()
        {
            Room room = RoomStreamManager.Instance != null ? RoomStreamManager.Instance.CurrentRoom : null;

            string text = room != null ? room.CurrentPrompt : null;

            promptText.text = text ?? "";
            // Grow/shrink the panel so wrapped lines always fit inside it.
            float textHeight = Mathf.Ceil(promptText.preferredHeight);
            promptText.rectTransform.sizeDelta = new Vector2(promptText.rectTransform.sizeDelta.x, textHeight);
            promptPanel.rectTransform.sizeDelta = new Vector2(PromptPanelWidth, textHeight + 2f * PromptPadding);
            promptPanel.gameObject.SetActive(!string.IsNullOrWhiteSpace(text)); // Hide the panel when there's nothing to say (a blank " " prompt counts).
        }

        public void ShowMessage(string message)
        {
            messageText.text = message;
            messageUntil = Time.unscaledTime + messageDuration;
        }
    }
}
