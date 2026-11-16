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
        if (newRoom == currentRoom)
            return;

        currentRoom = newRoom;

        Debug.Log($"Entered room: {newRoom.roomData.roomId}");

        StreamAroundRoom(newRoom.roomData);
    }

    private void StreamAroundRoom(RoomNode centerRoom)
    {
        LoadRoom(centerRoom);

        LoadRoom(centerRoom.roomLeft);
        LoadRoom(centerRoom.roomRight);
        LoadRoom(centerRoom.roomAbove);
        LoadRoom(centerRoom.roomBelow);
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

        Debug.Log($"Unloading room {room.roomId}");
    }
}