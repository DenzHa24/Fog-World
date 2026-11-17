using Unity.VisualScripting;
using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class RoomSceneRoot : MonoBehaviour
{
    public RoomNode roomData;

    [HideInInspector] public Vector2 detectedRoomSize;
    private BoxCollider2D roomBounds;

    private void Awake()
    {
        roomBounds = GetComponent<BoxCollider2D>();
        detectedRoomSize = new Vector2(roomBounds.size.x, roomBounds.size.y);
    }
    
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("Player"))
        {
            Debug.Log("Entered trigger for " + roomData.roomId);
            RoomStreamManager.Instance.UpdateActiveRoom(this);
        }
        Debug.Log("Entered not triggerd for " + roomData.roomId);
    }
}
