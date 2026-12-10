using UnityEngine;

[CreateAssetMenu(menuName = "Room System/Room Node")]
public class RoomNode : ScriptableObject
{
    public string sceneName;

    public RoomNode roomLeft;
    public RoomNode roomRight;
    public RoomNode roomAbove;
    public RoomNode roomBelow;

    /// <summary>True if any side of this room links to the room with that scene name.</summary>
    public bool LinksTo(string otherSceneName)
    {
        foreach (var link in new[] { roomLeft, roomRight, roomAbove, roomBelow })
            if (link != null && link.sceneName == otherSceneName) return true;
        return false;
    }
}