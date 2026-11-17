using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class RoomStreamManager : MonoBehaviour
{
    public static RoomStreamManager Instance { get; private set; }

    [SerializeField] private RoomNode startingRoomNode;
    private RoomSceneRoot currentRoom;

    private readonly HashSet<RoomNode> loadedRooms = new();

    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
            Destroy(gameObject);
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