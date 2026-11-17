using UnityEngine;

[CreateAssetMenu(menuName = "Room System/Room Node")]
public class RoomNode : ScriptableObject
{
    public string roomId;
    public string sceneName;

    public RoomNode roomLeft;
    public RoomNode roomRight;
    public RoomNode roomAbove;
    public RoomNode roomBelow;
}