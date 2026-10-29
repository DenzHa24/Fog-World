using System;
using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Tracks which room the player is in. The camera, HUD and respawning read CurrentRoom.</summary>
    public class RoomManager : MonoBehaviour
    {
        /// <summary>The single RoomManager in the scene (set in Awake).</summary>
        public static RoomManager Instance { get; private set; }

        public Transform player;
        [Tooltip("Every room in the level. Rooms not in this list are ignored.")]
        public List<Room> rooms = new List<Room>();

        /// <summary>The room the player is in, or was last in if they're currently between rooms.</summary>
        public Room CurrentRoom { get; private set; }
        public event Action<Room> RoomChanged;
        /// <summary>Raised when any room is cleared.</summary>
        public event Action<Room> RoomCleared;

        void Awake()
        {
            Instance = this;
            // Decided in Awake so other scripts can read it in their Start.
            CurrentRoom = FindRoom(player.position);
        }

        // Forward each room's Cleared event so listeners only need to subscribe here.
        void OnEnable()
        {
            foreach (var room in rooms) room.Cleared += OnRoomCleared;
        }

        void OnDisable()
        {
            foreach (var room in rooms) room.Cleared -= OnRoomCleared;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (player == null) return;

            // Cheap early-out: still inside the same room, nothing to do.
            if (CurrentRoom != null && CurrentRoom.Bounds.Contains(player.position)) return;

            // Only switch when the player is actually inside another room;
            // in a gap between rooms, CurrentRoom keeps the last one.
            Room roomAtPlayer = FindRoom(player.position);
            if (roomAtPlayer == null || roomAtPlayer == CurrentRoom) return;

            CurrentRoom = roomAtPlayer;
            RoomChanged?.Invoke(roomAtPlayer);
        }

        void OnRoomCleared(Room room) => RoomCleared?.Invoke(room);

        /// <summary>First room whose bounds contain <paramref name="position"/>, or null if none do.</summary>
        Room FindRoom(Vector2 position)
        {
            foreach (var room in rooms)
                if (room != null && room.Bounds.Contains(position)) return room;
            return null;
        }
    }
}
