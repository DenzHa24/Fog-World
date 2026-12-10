using FogWorld.Player;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FogWorld.UI
{
    /// <summary>
    /// The always-on map in the corner of the HUD: every room the player knows about as a plain block in its real
    /// shape and position. Solid = nothing left to fight, outlined = visited, dithered like the fog = not entered yet.
    ///
    /// Built for quick glances: the map holds still while the player moves inside a room (only their marker moves)
    /// and slides when they enter another one. It deliberately shows no enemies or hazards.
    /// Hold Tab / Select: time slows, shooting is disabled, and the map grows to fill the screen with every known room.
    /// RoomMap remembers the rooms; this only draws them and tells it when the player changes room.
    /// </summary>
    public class CornerMap : MonoBehaviour
    {
        // Canvas pixels (1920x1080 reference). Shows about 88 x 50 world units: the current room and its neighbors.
        public const float Width = 264f;
        public const float Height = 150f;
        const float PixelsPerUnit = 3f;
        const float RoomGap = 3f;       // Space left between touching rooms.
        const float BorderWidth = 3f;
        const float MarkerSize = 12f;
        const float DitherPixel = 3f;   // Size of one dither dot.
        const float SlideSpeed = 12f;   // Higher = snappier slide between rooms, and growing to the full map and back.

        // Full map.
        const float SlowTimeScale = 0.2f;   // Same as the weapon wheel.
        const float ScreenFraction = 0.85f; // How much of the screen the known rooms may fill...
        const float MaxZoom = 2.5f;         // ...without blowing up a map of only a few rooms.
        const float FullBackAlpha = 0.75f;  // See-through enough to notice danger behind it.

        static readonly Color BackColor = new Color(0.04f, 0.04f, 0.06f, 0.9f);
        static readonly Color ClearedColor = new Color(0.25f, 0.56f, 0.69f);
        static readonly Color VisitedFill = new Color(0.13f, 0.2f, 0.25f);
        static readonly Color EnteredBorder = new Color(0.56f, 0.78f, 0.88f); // Keeps overlapping rooms apart.
        static readonly Color UnexploredFill = new Color(0.07f, 0.07f, 0.09f);
        static readonly Color UnexploredDots = new Color(0.4f, 0.4f, 0.46f);
        static readonly Color PlayerColor = new Color(0.94f, 0.62f, 0.15f); // Also outlines the current room.

        Sprite square;
        Transform player;
        PlayerInputReader input;
        PlayerWeapons weapons;
        CanvasGroup group;
        Image back;
        Vector2 cornerPosition;
        RectTransform rooms;    // Holds the room blocks and the marker. Its center is world (0, 0); moving it pans the map.
        RectTransform marker;
        Texture2D dither;
        Room currentRoom;
        Vector2 view;           // World point in the middle of the map.
        float zoom = 1f;
        bool open;              // The full map is up.
        bool drawnOpen;         // Whether the blocks were last built for the full map.
        int drawnVersion = -1;  // RoomMap.Version the blocks were last built for.

        public static CornerMap Create(Transform parent, Sprite square, Transform player, Vector2 anchor, Vector2 position)
        {
            var back = UIFactory.Image(parent, "Corner Map", square, BackColor, anchor, position, new Vector2(Width, Height));
            var map = back.gameObject.AddComponent<CornerMap>();
            map.square = square;
            map.back = back;
            map.cornerPosition = position;
            map.player = player;
            if (player != null)
            {
                map.input = player.GetComponent<PlayerInputReader>();
                map.weapons = player.GetComponent<PlayerWeapons>();
            }
            map.Build();
            return map;
        }

        void Build()
        {
            gameObject.AddComponent<RectMask2D>(); // Cuts off rooms that run past the edges.
            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f; // Hidden until there's a room to show.

            Vector2 middle = new Vector2(0.5f, 0.5f);
            rooms = UIFactory.Rect(transform, "Rooms", middle, Vector2.zero, Vector2.zero);
            marker = UIFactory.Image(rooms, "Player", square, PlayerColor, middle, Vector2.zero, new Vector2(MarkerSize, MarkerSize)).rectTransform;
            dither = BuildDither();
        }

        // In Start, not Awake, so RoomStreamManager.Instance is already set.
        void Start()
        {
            Room.AnyCleared += RoomMap.MarkCleared;
            SceneManager.sceneLoaded += OnSceneLoaded;

            var manager = RoomStreamManager.Instance;
            if (manager == null) return;
            manager.RoomChanged += OnRoomChanged;
            if (manager.CurrentRoom != null) OnRoomChanged(manager.CurrentRoom);
        }

        void OnDestroy()
        {
            Room.AnyCleared -= RoomMap.MarkCleared;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (RoomStreamManager.Instance != null) RoomStreamManager.Instance.RoomChanged -= OnRoomChanged;
            Destroy(dither);
        }

        void OnRoomChanged(Room room)
        {
            currentRoom = room;
            RoomMap.Enter(room);
            DiscoverNeighbors();
        }

        // Neighboring scenes can finish loading after the player is already in the room (always true at the start).
        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => DiscoverNeighbors();

        void DiscoverNeighbors()
        {
            if (currentRoom == null) return;
            RoomMap.DiscoverAround(currentRoom, NodeOf(currentRoom), Room.All);
        }

        static RoomNode NodeOf(Room room)
        {
            foreach (var root in FindObjectsByType<RoomSceneRoot>(FindObjectsSortMode.None))
                if (root.gameObject.scene == room.gameObject.scene) return root.roomData;
            return null;
        }

        void SetOpen(bool value)
        {
            open = value;
            weapons.InputBlocked = value; // Also keeps the weapon wheel closed.
            if (value) SlowMotion.Start(SlowTimeScale);
            else SlowMotion.Stop();
        }

        // Safety net: never leave the game stuck in slow-mo if the HUD is disabled mid-use.
        void OnDisable()
        {
            if (open) SetOpen(false);
        }

        void LateUpdate()
        {
            if (RoomMap.Current == null) return;

            bool held = input != null && weapons != null && input.MapHeld;
            // Already blocked = the weapon wheel is open; wait for it to close.
            if (held && !open && !weapons.InputBlocked) SetOpen(true);
            else if (!held && open) SetOpen(false);

            bool firstDraw = drawnVersion < 0;
            if (drawnVersion != RoomMap.Version || drawnOpen != open) DrawRooms();

            Rect shown = RoomMap.Current.bounds;
            Vector2 panelSize = new Vector2(Width, Height);
            float targetZoom = 1f;
            if (open)
            {
                shown = RoomMap.KnownArea;
                panelSize = ((RectTransform)transform.parent).rect.size;
                Vector2 fit = panelSize * ScreenFraction / (shown.size * PixelsPerUnit);
                targetZoom = Mathf.Min(fit.x, fit.y, MaxZoom);
            }

            // Unscaled time, so the map keeps its pace in slow-mo.
            float step = firstDraw ? 1f : 1f - Mathf.Exp(-SlideSpeed * Time.unscaledDeltaTime);
            var panel = back.rectTransform;
            panel.sizeDelta = Vector2.Lerp(panel.sizeDelta, panelSize, step);
            panel.anchoredPosition = Vector2.Lerp(panel.anchoredPosition, open ? Vector2.zero : cornerPosition, step);
            Color backColor = BackColor;
            backColor.a = Mathf.Lerp(back.color.a, open ? FullBackAlpha : BackColor.a, step);
            back.color = backColor;
            view = Vector2.Lerp(view, shown.center, step);
            zoom = Mathf.Lerp(zoom, targetZoom, step);
            rooms.localScale = Vector3.one * zoom;
            rooms.anchoredPosition = -view * PixelsPerUnit * zoom;

            if (player != null) marker.anchoredPosition = (Vector2)player.position * PixelsPerUnit;
        }

        /// <summary>Rebuilds every block. Only runs when a room changes or the full map opens or closes, so it doesn't need pooling.</summary>
        void DrawRooms()
        {
            drawnVersion = RoomMap.Version;
            drawnOpen = open;
            group.alpha = 1f;

            foreach (Transform child in rooms)
                if (child != marker) Destroy(child.gameObject);

            foreach (var room in RoomMap.Rooms)
                if (room != RoomMap.Current) DrawRoom(room);
            DrawRoom(RoomMap.Current); // On top, so its outline is never covered.
            marker.SetAsLastSibling();
        }

        void DrawRoom(RoomMap.Entry room)
        {
            bool unexplored = room.state == RoomMap.State.Discovered;
            Color fill = unexplored ? UnexploredFill : room.state == RoomMap.State.Cleared ? ClearedColor : VisitedFill;
            Color border = room == RoomMap.Current ? PlayerColor
                : unexplored ? UnexploredDots : EnteredBorder;

            Vector2 middle = new Vector2(0.5f, 0.5f);
            Vector2 size = room.bounds.size * PixelsPerUnit - Vector2.one * RoomGap;
            Vector2 innerSize = size - Vector2.one * (2f * BorderWidth);
            var block = UIFactory.Image(rooms, "Room", square, border, middle, room.bounds.center * PixelsPerUnit, size);
            UIFactory.Image(block.transform, "Fill", square, fill, middle, Vector2.zero, innerSize);
            if (!unexplored) return;

            var dots = UIFactory.Rect(block.transform, "Dither", middle, Vector2.zero, innerSize).gameObject.AddComponent<RawImage>();
            dots.texture = dither;
            dots.color = UnexploredDots;
            dots.raycastTarget = false;
            dots.uvRect = new Rect(Vector2.zero, innerSize / (dither.width * DitherPixel)); // Repeats the texture across the room.
            if (open) UIFactory.Text(block.transform, "Unknown", "?", 24, TextAnchor.MiddleCenter, middle, Vector2.zero, innerSize, UIFactory.PixelFont);
        }

        /// <summary>A repeating 4x4 tile with a quarter of its pixels on, spaced like the fog's own dithered edges.</summary>
        static Texture2D BuildDither()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    texture.SetPixel(x, y, x % 2 == 0 && y % 2 == 0 ? Color.white : Color.clear);
            texture.Apply();
            return texture;
        }
    }
}
