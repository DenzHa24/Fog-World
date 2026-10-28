using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Level camera.
    /// Follow Player (default): smoothly follows the player with a little look-ahead, clamped to the level's edges.
    /// Room Locked: Metroid-style, frames the current room and pans to the next one when the player crosses over.
    /// In Follow mode, individual rooms can still lock the camera by ticking Room.lockCamera.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class RoomCamera : MonoBehaviour
    {
        public enum CameraMode { FollowPlayer, RoomLocked }

        [Tooltip("Follow Player: continuous camera. Room Locked: one screen per room. Rooms with Lock Camera ticked always lock.")]
        public CameraMode mode = CameraMode.FollowPlayer;

        [Header("Follow")]
        [Tooltip("Seconds to catch up to the player. Lower is snappier.")]
        public float followSmoothTime = 0.15f;
        [Tooltip("Offset from the player to the camera center.")]
        public Vector2 followOffset = new Vector2(0f, 1f);
        [Tooltip("How far ahead of the player (in their movement direction) the camera leads.")]
        public float lookAheadDistance = 2.5f;
        [Tooltip("Seconds for the look-ahead to swing to the other side when changing direction.")]
        public float lookAheadSmoothTime = 0.5f;
        [Tooltip("Horizontal speed needed before the look-ahead changes side.")]
        public float lookAheadMinSpeed = 1f;
        [Tooltip("Half the visible height in world units while following.")]
        public float followOrthoSize = 9f;
        [Tooltip("Keep the view inside the combined bounds of all rooms.")]
        public bool clampToLevel = true;

        [Header("Room Locked")]
        [Tooltip("Seconds to pan between rooms (and into a locked room).")]
        public float transitionTime = 0.35f;
        [Tooltip("Seconds to change zoom when switching between following and a locked room.")]
        public float zoomSmoothTime = 0.25f;

        Camera cam;
        Transform player;
        Rigidbody2D playerBody;

        Room lockedRoom;
        Vector3 lockFrom;
        float lockT = 1f;

        Vector3 followVelocity;
        float lookAhead, lookAheadTarget, lookAheadVelocity;
        float sizeVelocity;

        void Awake() => cam = GetComponent<Camera>();

        void Start()
        {
            var manager = RoomManager.Instance;
            if (manager != null && manager.player != null)
            {
                player = manager.player;
                playerBody = player.GetComponent<Rigidbody2D>();
            }

            // Snap into place on the first frame instead of sweeping in from wherever the camera was saved.
            lockedRoom = ActiveLockRoom();
            lockT = 1f;
            cam.orthographicSize = TargetSize();
            transform.position = TargetPosition(snap: true);
        }

        void LateUpdate()
        {
            // Unscaled so the weapon wheel's slow-mo doesn't slow the camera.
            float dt = Time.unscaledDeltaTime;

            Room room = ActiveLockRoom();
            if (room != lockedRoom)
            {
                lockedRoom = room;
                lockFrom = transform.position;
                lockT = 0f;
                followVelocity = Vector3.zero;
            }

            cam.orthographicSize = Mathf.SmoothDamp(cam.orthographicSize, TargetSize(), ref sizeVelocity, zoomSmoothTime, Mathf.Infinity, dt);

            if (lockedRoom != null)
            {
                Vector3 to = RoomCenter(lockedRoom);
                lockT = Mathf.Min(1f, lockT + dt / Mathf.Max(0.01f, transitionTime));
                transform.position = Vector3.Lerp(lockFrom, to, Mathf.SmoothStep(0f, 1f, lockT));
            }
            else if (player != null)
            {
                UpdateLookAhead(dt);
                transform.position = Vector3.SmoothDamp(transform.position, TargetPosition(snap: false), ref followVelocity, followSmoothTime, Mathf.Infinity, dt);
            }
        }

        /// <summary>The room the camera should be locked to right now, or null to follow the player.</summary>
        Room ActiveLockRoom()
        {
            var manager = RoomManager.Instance;
            Room current = manager != null ? manager.CurrentRoom : null;
            if (current == null) return null;
            if (mode == CameraMode.RoomLocked || current.lockCamera) return current;
            return null;
        }

        float TargetSize() => lockedRoom != null ? lockedRoom.size.y * 0.5f : followOrthoSize;

        Vector3 TargetPosition(bool snap)
        {
            if (lockedRoom != null) return RoomCenter(lockedRoom);
            if (player == null) return transform.position;

            if (snap)
            {
                lookAhead = lookAheadTarget = 0f;
                lookAheadVelocity = 0f;
            }

            Vector2 target = (Vector2)player.position + followOffset + new Vector2(lookAhead, 0f);
            if (clampToLevel) target = ClampToLevel(target, followOrthoSize);
            return new Vector3(target.x, target.y, transform.position.z);
        }

        void UpdateLookAhead(float dt)
        {
            float vx = playerBody != null ? playerBody.linearVelocity.x : 0f;
            // Only change side when actually moving; otherwise hold the last direction so it doesn't drift back when stopping.
            if (Mathf.Abs(vx) > lookAheadMinSpeed) lookAheadTarget = Mathf.Sign(vx) * lookAheadDistance;
            lookAhead = Mathf.SmoothDamp(lookAhead, lookAheadTarget, ref lookAheadVelocity, lookAheadSmoothTime, Mathf.Infinity, dt);
        }

        Vector2 ClampToLevel(Vector2 center, float orthoSize)
        {
            var manager = RoomManager.Instance;
            if (manager == null || manager.rooms.Count == 0) return center;

            bool any = false;
            Rect level = default;
            foreach (var room in manager.rooms)
            {
                if (room == null) continue;
                Rect b = room.Bounds;
                if (!any) { level = b; any = true; continue; }
                level = Rect.MinMaxRect(Mathf.Min(level.xMin, b.xMin), Mathf.Min(level.yMin, b.yMin),
                                        Mathf.Max(level.xMax, b.xMax), Mathf.Max(level.yMax, b.yMax));
            }
            if (!any) return center;

            float halfH = orthoSize;
            float halfW = orthoSize * cam.aspect;
            // If the level is smaller than the view on an axis, center on it instead of clamping.
            center.x = level.width <= halfW * 2f ? level.center.x : Mathf.Clamp(center.x, level.xMin + halfW, level.xMax - halfW);
            center.y = level.height <= halfH * 2f ? level.center.y : Mathf.Clamp(center.y, level.yMin + halfH, level.yMax - halfH);
            return center;
        }

        Vector3 RoomCenter(Room room) =>
            new Vector3(room.transform.position.x, room.transform.position.y, transform.position.z);
    }
}
