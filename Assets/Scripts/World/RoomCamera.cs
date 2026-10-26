using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Metroid-style camera: frames the current room and pans to the next one when the player crosses over.</summary>
    [RequireComponent(typeof(Camera))]
    public class RoomCamera : MonoBehaviour
    {
        public float transitionTime = 0.35f;

        Camera cam;
        Vector3 from, to;
        float t = 1f;

        void Awake() => cam = GetComponent<Camera>();

        void Start()
        {
            var manager = RoomManager.Instance;
            if (manager == null) return;
            manager.RoomChanged += OnRoomChanged;
            if (manager.CurrentRoom != null)
            {
                Frame(manager.CurrentRoom);
                transform.position = to;
                t = 1f;
            }
        }

        void OnDestroy()
        {
            if (RoomManager.Instance != null) RoomManager.Instance.RoomChanged -= OnRoomChanged;
        }

        void OnRoomChanged(Room room)
        {
            from = transform.position;
            Frame(room);
            t = 0f;
        }

        void Frame(Room room)
        {
            to = new Vector3(room.transform.position.x, room.transform.position.y, transform.position.z);
            cam.orthographicSize = room.size.y * 0.5f;
        }

        void LateUpdate()
        {
            if (t >= 1f) return;
            // Unscaled so the weapon wheel's slow-mo doesn't slow the camera pan.
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / Mathf.Max(0.01f, transitionTime));
            transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
        }
    }
}
