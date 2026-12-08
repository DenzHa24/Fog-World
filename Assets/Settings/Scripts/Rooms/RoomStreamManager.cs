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
    // Latest load of each room, so an unload that comes before the load finishes can wait for it.
    private readonly Dictionary<RoomNode, AsyncOperation> loads = new();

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
        LoadInitialRooms();
    }

    private void LoadInitialRooms()
    {
        // Room scenes already open when play starts (the editor opens every level with the main scene, or a level
        // was played on its own) count as loaded, so they aren't loaded a second time.
        foreach (RoomSceneRoot root in FindObjectsByType<RoomSceneRoot>(FindObjectsSortMode.None))
            if (root.roomData != null) loadedRooms.Add(root.roomData);

        // A room scene was played on its own (see RoomStandalonePlay): start from it.
        RoomNode start = RoomStandalonePlay.StartRoom != null ? RoomStandalonePlay.StartRoom : startingRoomNode;

        if (start == null)
            return;

        LoadRoom(start);

        LoadRoom(start.roomLeft);
        LoadRoom(start.roomRight);
        LoadRoom(start.roomAbove);
        LoadRoom(start.roomBelow);
    }

    public void UpdateActiveRoom(RoomSceneRoot newRoom)
{
    if (newRoom == null)
        return;

    if (newRoom == currentRoom)
        return;

    currentRoom = newRoom;

    StreamAroundRoom(newRoom.roomData);

}

    private void StreamAroundRoom(RoomNode centerRoom)
{
    if (centerRoom == null)
        return;

    HashSet<RoomNode> wantedRooms = RoomsNear(centerRoom, 2);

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

    /// <summary>The center room and every room within <paramref name="steps"/> links of it (left/right/above/below).</summary>
    public static HashSet<RoomNode> RoomsNear(RoomNode center, int steps)
{
    HashSet<RoomNode> found = new();

    Queue<(RoomNode room, int depth)> queue = new();
    queue.Enqueue((center, 0));

    while (queue.Count > 0)
    {
        var (room, depth) = queue.Dequeue();

        if (room == null || found.Contains(room))
            continue;

        found.Add(room);

        if (depth >= steps)
            continue;

        queue.Enqueue((room.roomLeft, depth + 1));
        queue.Enqueue((room.roomRight, depth + 1));
        queue.Enqueue((room.roomAbove, depth + 1));
        queue.Enqueue((room.roomBelow, depth + 1));
    }

    return found;
}

    private void LoadRoom(RoomNode room)
{
    if (room == null)
        return;

    if (loadedRooms.Contains(room))
        return;

    loadedRooms.Add(room);

    // Still loading from before (unloaded and wanted again mid-load): that load is enough, don't load a second copy.
    if (loads.TryGetValue(room, out AsyncOperation pending) && !pending.isDone)
        return;

    AsyncOperation load = SceneManager.LoadSceneAsync(
        room.sceneName,
        LoadSceneMode.Additive);
    if (load == null)
        return; // Scene missing from Build Settings; Unity has already logged it.

    loads[room] = load;
    // If the room stopped being wanted while it loaded, unload it now that it can be.
    load.completed += _ =>
    {
        if (!loadedRooms.Contains(room))
            SceneManager.UnloadSceneAsync(room.sceneName);
    };
}

    private void UnloadRoom(RoomNode room)
{
    if (room == null)
        return;

    loadedRooms.Remove(room);

    // A scene can't be unloaded before it has loaded; the load's completed callback unloads it instead.
    if (loads.TryGetValue(room, out AsyncOperation pending) && !pending.isDone)
        return;

    SceneManager.UnloadSceneAsync(room.sceneName);
}
}