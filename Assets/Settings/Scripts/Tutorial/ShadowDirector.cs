using System.Collections.Generic;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Tutorial
{
    /// <summary>
    /// Spawns a TutorialShadow for every room that has one (Tutorial Shadow ticked + a clip) while the player is
    /// in or near that room, and removes it when they move away. Each room's shadow is independent, so neighbouring
    /// rooms can play at the same time.
    /// Works from Room.All rather than one scene's room list, so it keeps working when sections load and unload:
    /// put one director in a persistent scene and it covers every loaded section.
    /// Holds the shadow look and timing settings, so tuning them here persists in the scene.
    /// </summary>
    public class ShadowDirector : MonoBehaviour
    {
        [Tooltip("The player. Found automatically (the object with PlayerWeapons) if empty.")]
        public Transform player;
        [Tooltip("The player's Body sprite, copied by the shadows. Found automatically (child named Body) if empty.")]
        public SpriteRenderer playerBody;
        [Tooltip("A shadow plays while the player is inside its room or within this many world units of the room's edge.")]
        [Min(0f)] public float nearDistance = 6f;
        [Tooltip("Look and timing shared by every shadow.")]
        public TutorialShadow.Settings shadowSettings = new TutorialShadow.Settings();

        readonly Dictionary<Room, TutorialShadow> active = new Dictionary<Room, TutorialShadow>();
        readonly HashSet<Room> warnedMissingClip = new HashSet<Room>();
        readonly List<Room> toRemove = new List<Room>();
        PlayerWeapons playerWeapons;

        void Start()
        {
            if (player == null)
            {
                var weapons = FindAnyObjectByType<PlayerWeapons>();
                if (weapons != null) player = weapons.transform;
            }
            if (player != null)
            {
                playerWeapons = player.GetComponent<PlayerWeapons>();
                if (playerBody == null)
                {
                    var body = player.Find("Body");
                    if (body != null) playerBody = body.GetComponent<SpriteRenderer>();
                }
            }
            if (player == null) Debug.LogWarning("[Fog World] Shadow Director can't find the player, so no tutorial shadows will play.", this);
        }

        void Update()
        {
            if (player == null) return;
            Vector2 playerPosition = player.position;
            bool recording = ShadowRecorder.IsRecording;

            // Drop entries whose shadow destroyed itself or whose room unloaded.
            toRemove.Clear();
            foreach (var pair in active)
                if (pair.Key == null || pair.Value == null || !pair.Key.isActiveAndEnabled) toRemove.Add(pair.Key);
            foreach (var room in toRemove)
            {
                if (active.TryGetValue(room, out var shadow) && shadow != null) shadow.Stop();
                active.Remove(room);
            }

            foreach (var room in Room.All)
            {
                if (room == null) continue;
                WarnIfMissingClip(room);

                bool wanted = !recording && room.HasShadow && IsNear(room, playerPosition);
                bool playing = active.TryGetValue(room, out var shadow);

                if (wanted && !playing)
                    active[room] = TutorialShadow.Spawn(room, room.shadowClip, shadowSettings, playerBody, playerWeapons);
                else if (!wanted && playing)
                {
                    shadow.Stop(); // Fades out and destroys itself.
                    toRemove.Add(room);
                }
            }
            foreach (var room in toRemove) active.Remove(room);
        }

        bool IsNear(Room room, Vector2 position)
        {
            Rect bounds = room.Bounds;
            float dx = Mathf.Max(bounds.xMin - position.x, 0f, position.x - bounds.xMax);
            float dy = Mathf.Max(bounds.yMin - position.y, 0f, position.y - bounds.yMax);
            return dx * dx + dy * dy <= nearDistance * nearDistance;
        }

        void WarnIfMissingClip(Room room)
        {
            if (!room.tutorialShadow || room.HasShadow || warnedMissingClip.Contains(room)) return;
            warnedMissingClip.Add(room);
            string reason = room.spawnPoint == null ? "has no Spawn Point" : room.shadowClip == null ? "has no clip" : "has a clip with too few frames";
            Debug.LogWarning($"[Fog World] {room.name} has Tutorial Shadow ticked but {reason}, so no shadow plays there.", room);
        }

        void OnDisable()
        {
            foreach (var shadow in active.Values)
                if (shadow != null) shadow.Stop();
            active.Clear();
        }

#if UNITY_EDITOR
        // Pick the unlit sprite material by default so it's referenced (and included in builds).
        void Reset()
        {
            shadowSettings.material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");
        }
#endif
    }
}
