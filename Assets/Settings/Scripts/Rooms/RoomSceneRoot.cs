using FogWorld.Player;
using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class RoomSceneRoot : MonoBehaviour
{
    public RoomNode roomData;

    private void OnTriggerEnter2D(Collider2D collision)
    {
        // Found by component like every other trigger, so it works without the Player tag.
        // No manager when a level scene is opened on its own: nothing to stream.
        if (RoomStreamManager.Instance != null && collision.GetComponentInParent<PlayerLife>() != null)
            RoomStreamManager.Instance.UpdateActiveRoom(this);
    }
}
