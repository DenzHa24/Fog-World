using System;
using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Tracks which room the player is in. The camera, HUD and respawning read CurrentRoom.</summary>
    public class RoomManager : MonoBehaviour
    {
        public static RoomManager Instance { get; private set; }

        public Transform player;
        public List<Room> rooms = new List<Room>();

        public Room CurrentRoom { get; private set; }
        public event Action<Room> RoomChanged;
        /// <summary>Raised when any room is cleared.</summary>
        public event Action<Room> RoomCleared;

        void Awake()
        {
            Instance = this;
            CurrentRoom = FindRoom(player.position);
        }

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
            if (CurrentRoom != null && CurrentRoom.Bounds.Contains(player.position)) return;

            Room room = FindRoom(player.position);
            if (room == null || room == CurrentRoom) return;
            CurrentRoom = room;
            RoomChanged?.Invoke(room);
        }

        void OnRoomCleared(Room room) => RoomCleared?.Invoke(room);

        Room FindRoom(Vector2 position)
        {
            foreach (var room in rooms)
                if (room != null && room.Bounds.Contains(position)) return room;
            return null;
        }
    }
}
