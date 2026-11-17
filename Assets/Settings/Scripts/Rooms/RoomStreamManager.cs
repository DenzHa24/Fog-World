using System;
using System.Collections.Generic;
using FogWorld.Player;
using FogWorld.World;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Streams room scenes in and out around the player, and tracks which gameplay Room the player is in
/// (CurrentRoom). The HUD, respawning and tutorial shadows read CurrentRoom.
/// </summary>
public class RoomStreamManager : MonoBehaviour
{
    public static RoomStreamManager Instance { get; private set; }

    [SerializeField] private RoomNode startingRoomNode;
    private RoomSceneRoot currentRoom;

    [Tooltip("Left empty, it finds the player on Awake.")]
    public Transform player;

    /// <summary>The Room the player is in, or was last in if they're currently between rooms.</summary>
    public Room CurrentRoom { get; private set; }
    public event Action<Room> RoomChanged;

    private readonly HashSet<RoomNode> loadedRooms = new();

    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
            Destroy(gameObject);

        if (player == null)
        {
            var controller = FindAnyObjectByType<PlayerController>();
            if (controller != null) player = controller.transform;
        }
    }

    // Polls Room.All (every Room in every loaded scene), so rooms in streamed scenes are picked up as they load.
    private void Update()
    {
        if (player == null) return;

        // Cheap early-out: still inside the same room, nothing to do.
        if (CurrentRoom != null && CurrentRoom.Bounds.Contains(player.position)) return;

        // Only switch when the player is actually inside another room;
        // in a gap between rooms, CurrentRoom keeps the last one.
        Room roomAtPlayer = null;
        foreach (var room in Room.All)
            if (room.Bounds.Contains(player.position)) { roomAtPlayer = room; break; }
        if (roomAtPlayer == null || roomAtPlayer == CurrentRoom) return;

        CurrentRoom = roomAtPlayer;
        RoomChanged?.Invoke(roomAtPlayer);
    }

    private void Start()
    {
        Debug.Log("RoomStreamManager Start");
        LoadInitialRooms();
    }

    private void LoadInitialRooms()
    {
        if (startingRoomNode == null)
            return;

        LoadRoom(startingRoomNode);

        LoadRoom(startingRoomNode.roomLeft);
        LoadRoom(startingRoomNode.roomRight);
        LoadRoom(startingRoomNode.roomAbove);
        LoadRoom(startingRoomNode.roomBelow);
    }

    public void UpdateActiveRoom(RoomSceneRoot newRoom)
{
    if (newRoom == null)
        return;

    if (newRoom == currentRoom)
        return;

    Debug.Log($"Entered room: {newRoom.roomData.roomId}");
    
    currentRoom = newRoom;

    StreamAroundRoom(newRoom.roomData);

}

    private void StreamAroundRoom(RoomNode centerRoom)
{
    HashSet<RoomNode> wantedRooms = new();

    wantedRooms.Add(centerRoom);

    if (centerRoom.roomLeft != null)
        wantedRooms.Add(centerRoom.roomLeft);

    if (centerRoom.roomRight != null)
        wantedRooms.Add(centerRoom.roomRight);

    if (centerRoom.roomAbove != null)
        wantedRooms.Add(centerRoom.roomAbove);

    if (centerRoom.roomBelow != null)
        wantedRooms.Add(centerRoom.roomBelow);

    // Load anything missing
    foreach (RoomNode room in wantedRooms)
        LoadRoom(room);

    // Unload anything no longer needed
    List<RoomNode> toUnload = new();

    foreach (RoomNode room in loadedRooms)
    {
        if (!wantedRooms.Contains(room))
            toUnload.Add(room);
    }

    foreach (RoomNode room in toUnload)
        UnloadRoom(room);
}

    private void LoadRoom(RoomNode room)
{
    if (room == null)
        return;

    if (loadedRooms.Contains(room))
        return;

    loadedRooms.Add(room);

    SceneManager.LoadSceneAsync(
        room.sceneName,
        LoadSceneMode.Additive);

    Debug.Log($"Loading room {room.roomId}");
}

    private void UnloadRoom(RoomNode room)
{
    if (room == null)
        return;

    loadedRooms.Remove(room);

    SceneManager.UnloadSceneAsync(room.sceneName);

    Debug.Log($"Unloading room {room.roomId}");
}
}