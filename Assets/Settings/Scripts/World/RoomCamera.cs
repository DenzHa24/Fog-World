using UnityEngine;
using UnityEngine.Tilemaps;

namespace FogWorld.World
{
    /// <summary>
    /// Level camera.
    /// Follow Player (default): smoothly follows the player with a little look-ahead, clamped to the level's edges.
    /// Room Locked: Metroid-style, frames the current room and pans to the next one when the player crosses over.
    /// In Follow mode, individual rooms can still lock the camera by ticking Room.lockCamera.
    ///
    /// Two smoothing tools are used, for different jobs:
    ///  - SmoothDamp (following): a critically damped spring that chases a MOVING target. It needs a 'velocity'
    ///    variable passed by ref that it updates itself; we just keep it around between frames.
    ///  - Lerp + SmoothStep (room pans): a fixed-duration A-to-B animation with an ease-in/ease-out curve.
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
        [Tooltip("Also count everything painted on solid (collider) tilemaps as part of the level, so the camera follows the player anywhere you've built, not only inside rooms. For levels built mostly with the tilemap.")]
        public bool includePaintedTiles;

        [Header("Room Locked")]
        [Tooltip("Seconds to pan between rooms (and into a locked room).")]
        public float transitionTime = 0.35f;
        [Tooltip("Seconds to change zoom when switching between following and a locked room.")]
        public float zoomSmoothTime = 0.25f;

        Camera cam;
        Transform player;
        Rigidbody2D playerBody;

        // Room-lock pan state.
        Room lockedRoom;     // null = following the player.
        Vector3 lockFrom;    // Camera position when the pan started.
        float lockT = 1f;    // Pan progress 0..1 (1 = arrived).

        // Area covered by painted solid tiles (see includePaintedTiles), worked out once at Start. Null = none.
        Rect? paintedBounds;

        // SmoothDamp's internal velocities (one per smoothed value). Owned by SmoothDamp; don't set them manually
        // except to reset to zero.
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
                playerBody = player.GetComponent<Rigidbody2D>(); // For look-ahead (needs the player's velocity).
            }

            if (includePaintedTiles) paintedBounds = PaintedTileBounds();

            // Snap into place on the first frame instead of sweeping in from wherever the camera was saved.
            lockedRoom = ActiveLockRoom();
            lockT = 1f;
            cam.orthographicSize = TargetSize();
            transform.position = TargetPosition(snap: true);
        }

        // LateUpdate runs after every Update, so the player has already moved this frame.
        // Moving the camera in Update instead would make it lag a frame behind and jitter.
        void LateUpdate()
        {
            // Unscaled so the weapon wheel's slow-mo doesn't slow the camera.
            float dt = Time.unscaledDeltaTime;

            // Entering or leaving a locked room starts a new pan from wherever the camera is right now.
            Room room = ActiveLockRoom();
            if (room != lockedRoom)
            {
                lockedRoom = room;
                lockFrom = transform.position;
                lockT = 0f;
                followVelocity = Vector3.zero; // Don't carry old follow momentum into the next follow phase.
            }

            // Zoom eases toward the target in both modes.
            cam.orthographicSize = Mathf.SmoothDamp(cam.orthographicSize, TargetSize(), ref sizeVelocity, zoomSmoothTime, Mathf.Infinity, dt);

            if (lockedRoom != null)
            {
                // Fixed-duration pan toward the room's center, eased by SmoothStep.
                Vector3 to = RoomCenter(lockedRoom);
                lockT = Mathf.Min(1f, lockT + dt / Mathf.Max(0.01f, transitionTime));
                transform.position = Vector3.Lerp(lockFrom, to, Mathf.SmoothStep(0f, 1f, lockT));
            }
            else if (player != null)
            {
                UpdateLookAhead(dt);
                // Mathf.Infinity = no maximum speed; the final argument overrides SmoothDamp's default
                // Time.deltaTime with our unscaled dt.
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

        /// <summary>
        /// orthographicSize is HALF the visible height in world units (not the full height),
        /// so framing a room exactly means half its height.
        /// </summary>
        float TargetSize() => lockedRoom != null ? lockedRoom.size.y * 0.5f : followOrthoSize;

        /// <param name="snap">True on the first frame: also reset the look-ahead so it doesn't start offset.</param>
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
            // Clamp the TARGET (not the camera) so SmoothDamp eases into the level edge instead of bouncing off it.
            if (clampToLevel) target = ClampToLevel(target, followOrthoSize);

            // Keep the camera's own z (usually -10): a 2D camera at z = 0 would be inside the sprites and see nothing.
            return new Vector3(target.x, target.y, transform.position.z);
        }

        void UpdateLookAhead(float dt)
        {
            float vx = playerBody != null ? playerBody.linearVelocity.x : 0f;
            // Only change side when actually moving; otherwise hold the last direction so it doesn't drift back when stopping.
            if (Mathf.Abs(vx) > lookAheadMinSpeed) lookAheadTarget = Mathf.Sign(vx) * lookAheadDistance;
            lookAhead = Mathf.SmoothDamp(lookAhead, lookAheadTarget, ref lookAheadVelocity, lookAheadSmoothTime, Mathf.Infinity, dt);
        }

        /// <summary>
        /// Keeps the whole VIEW inside the level, not just its center point: the center must stay at least
        /// half a screen away from every edge. The level is the bounding box of all rooms combined, plus the
        /// painted solid tiles when includePaintedTiles is on.
        /// </summary>
        Vector2 ClampToLevel(Vector2 center, float orthoSize)
        {
            // Union of all room rectangles. Recomputed every frame; cheap for a handful of rooms.
            bool any = false;
            Rect level = default;
            var manager = RoomManager.Instance;
            if (manager != null)
                foreach (var room in manager.rooms)
                    if (room != null) AddToBounds(ref level, ref any, room.Bounds);
            if (paintedBounds.HasValue) AddToBounds(ref level, ref any, paintedBounds.Value);
            if (!any) return center;

            // Half the view size in world units. Width comes from height times the screen's aspect ratio (w / h).
            float halfH = orthoSize;
            float halfW = orthoSize * cam.aspect;

            // If the level is smaller than the view on an axis, center on it instead of clamping.
            // (Clamp would otherwise get min > max and jump between the two edges.)
            center.x = level.width <= halfW * 2f ? level.center.x : Mathf.Clamp(center.x, level.xMin + halfW, level.xMax - halfW);
            center.y = level.height <= halfH * 2f ? level.center.y : Mathf.Clamp(center.y, level.yMin + halfH, level.yMax - halfH);
            return center;
        }

        /// <summary>Grows <paramref name="bounds"/> to also cover <paramref name="add"/> (or starts it, if it's the first).</summary>
        static void AddToBounds(ref Rect bounds, ref bool any, Rect add)
        {
            if (!any) { bounds = add; any = true; return; }
            bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, add.xMin), Mathf.Min(bounds.yMin, add.yMin),
                                     Mathf.Max(bounds.xMax, add.xMax), Mathf.Max(bounds.yMax, add.yMax));
        }

        /// <summary>
        /// World-space box around every tile painted on a solid tilemap (one with a TilemapCollider2D).
        /// Tilemaps keep their bounds from the largest area ever painted, so CompressBounds trims them to the tiles
        /// actually there first.
        /// </summary>
        static Rect? PaintedTileBounds()
        {
            bool any = false;
            Rect bounds = default;
            foreach (var solid in FindObjectsByType<TilemapCollider2D>(FindObjectsSortMode.None))
            {
                var tilemap = solid.GetComponent<Tilemap>();
                if (tilemap == null) continue;
                tilemap.CompressBounds();
                if (tilemap.GetUsedTilesCount() == 0) continue;

                BoundsInt cells = tilemap.cellBounds;
                Vector3 min = tilemap.CellToWorld(cells.min); // Bottom-left corner of the lowest, leftmost cell.
                Vector3 max = tilemap.CellToWorld(cells.max); // cells.max is exclusive, so this is the far corner.
                AddToBounds(ref bounds, ref any, Rect.MinMaxRect(min.x, min.y, max.x, max.y));
            }
            return any ? bounds : (Rect?)null;
        }

        Vector3 RoomCenter(Room room) =>
            new Vector3(room.transform.position.x, room.transform.position.y, transform.position.z);
    }
}
