using System.Collections.Generic;
using FogWorld.Player;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEngine;
using UnityEngine.UI;

namespace FogWorld.UI
{
    /// <summary>
    /// Placeholder HUD built at runtime: hearts, current weapon + ammo + reload bar,
    /// the tutorial prompt for the current room, and big center messages.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class HUD : MonoBehaviour
    {
        public Sprite squareSprite;
        public Color heartColor = new Color(0.9f, 0.2f, 0.25f);
        public Color emptyColor = new Color(0.2f, 0.2f, 0.22f, 0.8f);
        public float messageDuration = 4f;

        PlayerLife player;
        PlayerWeapons weapons;
        PlayerController controller;

        readonly List<Image> hearts = new List<Image>();
        readonly List<Image> ammoPips = new List<Image>();
        RectTransform heartRow, ammoRow;
        Text weaponName, reloadHint, promptText, messageText;
        Image reloadBar, promptPanel;
        WeaponData pipsBuiltFor;
        string pickupPromptOverride;
        float messageUntil;

        void Awake()
        {
            player = FindAnyObjectByType<PlayerLife>();
            weapons = player != null ? player.GetComponent<PlayerWeapons>() : null;
            controller = player != null ? player.GetComponent<PlayerController>() : null;
            Build();
        }

        void Start()
        {
            if (player != null)
            {
                player.Health.Changed += RefreshHearts;
                RefreshHearts();
            }
            if (weapons != null) weapons.Changed += RebuildAmmoPips;
            RebuildAmmoPips();

            var rooms = RoomManager.Instance;
            if (rooms != null)
            {
                rooms.RoomChanged += OnRoomChanged;
                rooms.RoomCleared += OnRoomCleared;
            }
            WeaponPickup.Collected += OnPickup;
            RefreshPrompt();
        }

        void OnDestroy()
        {
            if (player != null) player.Health.Changed -= RefreshHearts;
            if (weapons != null) weapons.Changed -= RebuildAmmoPips;
            if (RoomManager.Instance != null)
            {
                RoomManager.Instance.RoomChanged -= OnRoomChanged;
                RoomManager.Instance.RoomCleared -= OnRoomCleared;
            }
            WeaponPickup.Collected -= OnPickup;
        }

        void Build()
        {
            Vector2 topLeft = new Vector2(0f, 1f);
            heartRow = UIFactory.Rect(transform, "Hearts", topLeft, new Vector2(24f, -24f), new Vector2(400f, 32f));
            weaponName = UIFactory.Text(transform, "Weapon Name", "", 22, TextAnchor.MiddleLeft, topLeft, new Vector2(24f, -66f), new Vector2(400f, 28f));
            ammoRow = UIFactory.Rect(transform, "Ammo", topLeft, new Vector2(24f, -100f), new Vector2(400f, 18f));
            reloadBar = UIFactory.Image(transform, "Reload Bar", squareSprite, Color.white, topLeft, new Vector2(24f, -124f), new Vector2(120f, 6f));
            reloadBar.type = Image.Type.Filled;
            reloadBar.fillMethod = Image.FillMethod.Horizontal;
            reloadHint = UIFactory.Text(transform, "Reload Hint", "", 16, TextAnchor.MiddleLeft, topLeft, new Vector2(24f, -140f), new Vector2(400f, 22f));

            Vector2 top = new Vector2(0.5f, 1f);
            promptPanel = UIFactory.Image(transform, "Prompt Panel", squareSprite, new Color(0f, 0f, 0f, 0.6f), top, new Vector2(0f, -16f), new Vector2(1100f, 120f));
            promptText = UIFactory.Text(promptPanel.transform, "Prompt", "", 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060f, 110f));

            messageText = UIFactory.Text(transform, "Message", "", 48, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1200f, 80f));
        }

        void RefreshHearts()
        {
            int max = player.Health.maxHealth;
            while (hearts.Count < max)
            {
                var heart = UIFactory.Image(heartRow, "Heart", squareSprite, heartColor, new Vector2(0f, 0.5f), new Vector2(hearts.Count * 36f, 0f), new Vector2(28f, 28f));
                hearts.Add(heart);
            }
            for (int i = 0; i < hearts.Count; i++)
            {
                hearts[i].gameObject.SetActive(i < max);
                hearts[i].color = i < player.Health.Current ? heartColor : emptyColor;
            }
        }

        void RebuildAmmoPips()
        {
            var current = weapons != null ? weapons.Current : null;
            WeaponData data = current?.data;
            if (data == pipsBuiltFor && ammoPips.Count > 0) return;
            pipsBuiltFor = data;

            foreach (var pip in ammoPips) Destroy(pip.gameObject);
            ammoPips.Clear();
            if (data == null) return;

            for (int i = 0; i < data.magazineSize; i++)
                ammoPips.Add(UIFactory.Image(ammoRow, "Pip", squareSprite, data.color, new Vector2(0f, 0.5f), new Vector2(i * 20f, 0f), new Vector2(14f, 18f)));
        }

        void Update()
        {
            var current = weapons != null ? weapons.Current : null;
            weaponName.text = current != null ? current.data.displayName : "";
            if (current != null)
            {
                RebuildAmmoPips();
                for (int i = 0; i < ammoPips.Count; i++)
                    ammoPips[i].color = i < current.Ammo ? current.data.color : emptyColor;

                bool needsReload = !current.IsFull;
                reloadBar.enabled = needsReload;
                reloadBar.fillAmount = current.ReloadFraction;
                reloadBar.color = current.data.color;
                bool airborne = controller != null && !controller.IsGrounded;
                reloadHint.text = needsReload && airborne ? "Land to reload" : "";
            }
            else
            {
                reloadBar.enabled = false;
                reloadHint.text = "";
            }

            if (messageText.text.Length > 0 && Time.unscaledTime > messageUntil) messageText.text = "";
        }

        void OnRoomChanged(Room room)
        {
            pickupPromptOverride = null;
            RefreshPrompt();
        }

        void OnRoomCleared(Room room)
        {
            if (!string.IsNullOrEmpty(room.clearedMessage)) ShowMessage(room.clearedMessage);
            if (RoomManager.Instance != null && room == RoomManager.Instance.CurrentRoom) RefreshPrompt();
        }

        void OnPickup(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            pickupPromptOverride = message;
            RefreshPrompt();
        }

        void RefreshPrompt()
        {
            Room room = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
            string text = pickupPromptOverride ?? (room != null ? room.CurrentPrompt : null);
            promptText.text = text ?? "";
            promptPanel.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        public void ShowMessage(string message)
        {
            messageText.text = message;
            messageUntil = Time.unscaledTime + messageDuration;
        }
    }
}
