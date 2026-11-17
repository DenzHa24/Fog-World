using System;
using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Player;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FogWorld.Tutorial
{
    /// <summary>
    /// Records the player's runs through tutorial rooms as ShadowClips (play mode, editor only).
    /// With Record Mode on, entering a room with Tutorial Shadow ticked starts a take for that room. Each room's take
    /// is independent: walking straight from one tutorial room into the next starts the next take immediately, while
    /// the previous one is still recording its exit tail. Only the first take of a session teleports the player to
    /// the room's Spawn Point; later ones start wherever the player walks in.
    /// A take ends Exit Tail seconds after the player first leaves the room, then is saved to
    /// Assets/Tutorial/ShadowClips/ and queued for ShadowClipAssigner to put in the room's clip slot.
    /// Each room is recorded once per play session; use the restart keys to redo one.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController), typeof(PlayerWeapons))]
    public class ShadowRecorder : MonoBehaviour
    {
        public const string ClipFolder = "Assets/Tutorial/ShadowClips";
        /// <summary>SessionState key holding the takes saved this session (JSON PendingClipList), read by the assigner.</summary>
        public const string PendingKey = "FogWorld.Tutorial.PendingClips";
        /// <summary>SessionState key set by the Room inspector's Record button: "scenePath|roomName" to start in.</summary>
        public const string RecordRoomKey = "FogWorld.Tutorial.RecordRoom";

        [Tooltip("Record takes in tutorial rooms while playing. Shadows don't play while this is on. The Room inspector's Record Shadow button turns it on for one play session without changing this box.")]
        public bool recordMode;
        [Tooltip("Samples per second. 30 is smooth once interpolated and keeps clips small.")]
        [Min(1f)] public float sampleRate = 30f;
        [Tooltip("Seconds to keep recording after the player first leaves the room, so the shadow has walking room to fade out in.")]
        [Min(0f)] public float exitTail = 1.5f;
        [Tooltip("Discard the current room's take, return to its Spawn Point and start again.")]
        public Key restartKey = Key.H;
        [Tooltip("Like Restart, but also resets the room: revives enemies, closes gates, puts pickups back and restores the guns you had when the take started.")]
        public Key resetRoomKey = Key.R;
        [Tooltip("The player's Body sprite; its flipX is recorded. Found automatically (child named Body) if empty.")]
        public SpriteRenderer body;

        /// <summary>True while any recorder is in record mode. The shadow director doesn't spawn shadows then.</summary>
        public static bool IsRecording { get; private set; }

        /// <summary>A take in progress for one room.</summary>
        class Take
        {
            public Room room;
            public Vector2 origin;        // Spawn Point position when the take started; samples are relative to it.
            public float time;            // Seconds since the take started.
            public float sinceSample;     // Seconds since the last sample.
            public float exitTime = -1f;  // Take time when the player first left the room; -1 = still inside.
            public readonly List<ShadowClip.Frame> frames = new List<ShadowClip.Frame>(512);
            public readonly List<ShadowClip.Shot> shots = new List<ShadowClip.Shot>(32);
            public readonly List<WeaponData> palette = new List<WeaponData>(4);
            // Inactive copies of the room's pickups, swapped in by a room reset (pickups destroy themselves).
            public readonly List<GameObject> pickupBackups = new List<GameObject>();
            // Guns owned and equipped when the take started, restored by a room reset.
            public readonly List<WeaponData> startLoadout = new List<WeaponData>(4);
            public int startEquipped = -1;
        }

        readonly List<Take> takes = new List<Take>();
        readonly HashSet<Room> recordedThisSession = new HashSet<Room>();
        HashSet<Room> insideLastFrame = new HashSet<Room>();
        HashSet<Room> insideNow = new HashSet<Room>();
        readonly HashSet<Room> warnedNoSpawn = new HashSet<Room>();

        PlayerController controller;
        PlayerWeapons weapons;
        Health health;
        GrapplingHook hook;       // Added by PlayerWeapons in its Awake, so fetched in Start.
        bool restartAfterDeath;   // Set by Died; handled in Update after PlayerLife has respawned the player.
        Room startRoom;           // Room the Record button asked to start in, if any.

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            weapons = GetComponent<PlayerWeapons>();
            health = GetComponent<Health>();
            if (body == null)
            {
                var bodyTransform = transform.Find("Body");
                if (bodyTransform != null) body = bodyTransform.GetComponent<SpriteRenderer>();
            }
#if UNITY_EDITOR
            // The Room inspector's Record button: record this session and start in that room.
            string request = SessionState.GetString(RecordRoomKey, "");
            if (!string.IsNullOrEmpty(request)) recordMode = true;
#endif
            IsRecording = recordMode;
        }

        void OnEnable()
        {
            weapons.Fired += OnFired;
            if (health != null) health.Died += OnDied;
        }

        void OnDisable()
        {
            weapons.Fired -= OnFired;
            if (health != null) health.Died -= OnDied;
            // Leaving play mode (or disabling) mid-take: unfinished takes are dropped, never saved.
            foreach (var take in takes) DestroyBackups(take);
            takes.Clear();
            IsRecording = false;
        }

        void Start()
        {
            hook = GetComponent<GrapplingHook>();
#if UNITY_EDITOR
            string request = SessionState.GetString(RecordRoomKey, "");
            if (!string.IsNullOrEmpty(request))
            {
                startRoom = FindRequestedRoom(request);
                if (startRoom == null) Debug.LogWarning($"[Fog World] Shadow recorder couldn't find the room to record ({request}).", this);
            }
#endif
            if (startRoom != null && startRoom.spawnPoint != null)
            {
                controller.TeleportTo(startRoom.spawnPoint.position);
                StartTake(startRoom, teleport: false); // Already at the spawn point.
            }
        }

        void Update()
        {
            IsRecording = recordMode;
            if (!recordMode) return;

            if (restartAfterDeath)
            {
                restartAfterDeath = false;
                Room respawnRoom = RoomStreamManager.Instance != null ? RoomStreamManager.Instance.CurrentRoom : null;
                if (respawnRoom != null && FindTake(respawnRoom) != null) RestartTake(respawnRoom, resetRoom: false);
            }

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool reset = keyboard[resetRoomKey].wasPressedThisFrame;
                bool restart = keyboard[restartKey].wasPressedThisFrame;
                if (reset || restart)
                {
                    Room target = FocusRoom();
                    if (target != null) RestartTake(target, resetRoom: reset);
                }
            }

            DetectEntries();
            AdvanceTakes(Time.deltaTime);
        }

        // ---------------------------------------------------------------- Takes

        /// <summary>Starts a take for every tutorial room the player has just walked into.</summary>
        void DetectEntries()
        {
            Vector2 position = transform.position;
            insideNow.Clear();
            foreach (var room in Room.All)
            {
                if (room == null || (!room.tutorialShadow && room != startRoom)) continue;
                if (!room.Bounds.Contains(position)) continue;
                insideNow.Add(room);

                bool justEntered = !insideLastFrame.Contains(room);
                if (!justEntered || recordedThisSession.Contains(room) || FindTake(room) != null) continue;

                if (room.spawnPoint == null)
                {
                    if (warnedNoSpawn.Add(room)) Debug.LogWarning($"[Fog World] {room.name} has no Spawn Point, so it can't record a tutorial shadow.", room);
                    continue;
                }
                // Only the session's first take teleports; a take starting while another records its tail starts at the door.
                StartTake(room, teleport: takes.Count == 0 && recordedThisSession.Count == 0);
            }
            (insideLastFrame, insideNow) = (insideNow, insideLastFrame);
        }

        void StartTake(Room room, bool teleport)
        {
            if (teleport) controller.TeleportTo(room.spawnPoint.position);

            var take = new Take { room = room, origin = room.spawnPoint.position };
            BackUpPickups(take);
            foreach (var owned in weapons.Weapons) take.startLoadout.Add(owned.data);
            take.startEquipped = weapons.CurrentIndex;
            takes.Add(take);
            Sample(take); // Frame 0 at the moment the take starts.
            Debug.Log($"[Fog World] Recording tutorial shadow for {room.name}. {restartKey} = restart, {resetRoomKey} = reset room.", room);
        }

        void AdvanceTakes(float deltaTime)
        {
            float interval = 1f / sampleRate;
            Vector2 position = transform.position;

            for (int i = takes.Count - 1; i >= 0; i--)
            {
                var take = takes[i];
                take.time += deltaTime;
                take.sinceSample += deltaTime;
                if (take.sinceSample >= interval)
                {
                    take.sinceSample %= interval;
                    Sample(take);
                }

                if (take.exitTime < 0f && !take.room.Bounds.Contains(position))
                    take.exitTime = take.time;

                if (take.exitTime >= 0f && take.time - take.exitTime >= exitTail)
                {
                    Sample(take); // Make sure the clip ends exactly at the tail.
                    takes.RemoveAt(i);
                    Finish(take);
                }
            }
        }

        void Sample(Take take)
        {
            var current = weapons.Current;
            bool hookOut = hook != null && hook.State != GrapplingHook.HookState.Idle;
            take.frames.Add(new ShadowClip.Frame
            {
                time = take.time,
                position = (Vector2)transform.position - take.origin,
                flipX = body != null && body.flipX,
                aimAngle = AimAngle(),
                weapon = current != null ? PaletteIndex(take, current.data) : -1,
                hookOut = hookOut,
                hookHead = hookOut ? hook.HeadPosition - take.origin : Vector2.zero
            });
        }

        void OnFired(WeaponInstance weapon)
        {
            if (!recordMode || takes.Count == 0) return;
            // Same muzzle point PlayerWeapons fired from.
            Vector2 muzzle = (Vector2)weapons.gunPivot.position + weapons.AimDirection * weapons.muzzleDistance;
            float angle = AimAngle();
            foreach (var take in takes)
            {
                take.shots.Add(new ShadowClip.Shot
                {
                    time = take.time,
                    muzzle = muzzle - take.origin,
                    aimAngle = angle,
                    weapon = PaletteIndex(take, weapon.data)
                });
            }
        }

        void OnDied()
        {
            if (recordMode) restartAfterDeath = true;
        }

        /// <summary>
        /// Throws away a room's take and starts it over from its Spawn Point. Other rooms' takes that are already
        /// recording their exit tail are saved as they are; any other unfinished takes are dropped.
        /// </summary>
        void RestartTake(Room room, bool resetRoom)
        {
            for (int i = takes.Count - 1; i >= 0; i--)
            {
                var take = takes[i];
                takes.RemoveAt(i);
                if (take.room != room && take.exitTime >= 0f) Finish(take);
                else
                {
                    if (take.room == room && resetRoom)
                    {
                        RestorePickups(take);
                        weapons.SetLoadoutForRecording(take.startLoadout, take.startEquipped);
                    }
                    DestroyBackups(take);
                }
            }

            if (resetRoom) room.ResetForRecording();
            recordedThisSession.Remove(room);
            insideLastFrame.Clear();
            StartTake(room, teleport: true);
            insideLastFrame.Add(room); // Don't let DetectEntries treat the teleport as a fresh entry.
        }

        void Finish(Take take)
        {
            DestroyBackups(take);
            recordedThisSession.Add(take.room);
            if (take.frames.Count < 2) return;
#if UNITY_EDITOR
            Save(take);
#endif
        }

        // ---------------------------------------------------------------- Helpers

        /// <summary>The room H/R act on: the take the player is still inside, else the room they're in.</summary>
        Room FocusRoom()
        {
            for (int i = takes.Count - 1; i >= 0; i--)
                if (takes[i].exitTime < 0f) return takes[i].room;
            Room current = RoomStreamManager.Instance != null ? RoomStreamManager.Instance.CurrentRoom : null;
            return current != null && current.spawnPoint != null && (current.tutorialShadow || current == startRoom) ? current : null;
        }

        Take FindTake(Room room)
        {
            foreach (var take in takes)
                if (take.room == room) return take;
            return null;
        }

        float AimAngle()
        {
            Vector2 aim = weapons.AimDirection;
            return Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
        }

        static int PaletteIndex(Take take, WeaponData data)
        {
            if (data == null) return -1;
            int index = take.palette.IndexOf(data);
            if (index >= 0) return index;
            take.palette.Add(data);
            return take.palette.Count - 1;
        }

        void BackUpPickups(Take take)
        {
            foreach (var pickup in take.room.GetComponentsInChildren<WeaponPickup>())
            {
                // At the rest position, or every reset would shift the pickup by wherever it was mid-bob.
                var copy = Instantiate(pickup.gameObject, pickup.RestPosition, pickup.transform.rotation, pickup.transform.parent);
                copy.name = pickup.gameObject.name;
                copy.SetActive(false);
                take.pickupBackups.Add(copy);
            }
        }

        static void RestorePickups(Take take)
        {
            // Remove any originals still lying around, then bring back the copies.
            foreach (var pickup in take.room.GetComponentsInChildren<WeaponPickup>())
                Destroy(pickup.gameObject);
            foreach (var copy in take.pickupBackups)
                if (copy != null) copy.SetActive(true);
            take.pickupBackups.Clear(); // Now live; the restarted take backs them up again.
        }

        static void DestroyBackups(Take take)
        {
            foreach (var copy in take.pickupBackups)
                if (copy != null) Destroy(copy);
            take.pickupBackups.Clear();
        }

#if UNITY_EDITOR
        /// <summary>One saved take waiting for ShadowClipAssigner.</summary>
        [Serializable]
        public struct PendingClip
        {
            public string scenePath;
            public string roomName;
            public string assetPath;
        }

        [Serializable]
        public class PendingClipList
        {
            public List<PendingClip> items = new List<PendingClip>();
        }

        public static PendingClipList LoadPending()
        {
            string json = SessionState.GetString(PendingKey, "");
            var list = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<PendingClipList>(json);
            return list ?? new PendingClipList();
        }

        public static void ClearPending() => SessionState.EraseString(PendingKey);

        static Room FindRequestedRoom(string request)
        {
            int split = request.IndexOf('|');
            if (split < 0) return null;
            string scenePath = request.Substring(0, split);
            string roomName = request.Substring(split + 1);
            foreach (var room in Room.All)
                if (room != null && room.name == roomName && room.gameObject.scene.path == scenePath) return room;
            return null;
        }

        void Save(Take take)
        {
            var scene = take.room.gameObject.scene;
            var clip = ScriptableObject.CreateInstance<ShadowClip>();
            clip.scenePath = scene.path;
            clip.roomName = take.room.name;
            clip.sampleRate = sampleRate;
            clip.exitTime = take.exitTime;
            clip.weapons = new List<WeaponData>(take.palette);
            clip.frames = new List<ShadowClip.Frame>(take.frames);
            clip.shots = new List<ShadowClip.Shot>(take.shots);

            string fileName = SafeFileName($"{scene.name}_{take.room.name}");
            string assetPath = $"{ClipFolder}/{fileName}.asset";
            EnsureFolder(ClipFolder);

            // Overwrite in place so the asset keeps its GUID and existing references to it stay valid.
            var existing = AssetDatabase.LoadAssetAtPath<ShadowClip>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                existing.name = fileName;
                EditorUtility.SetDirty(existing);
                Destroy(clip);
            }
            else
            {
                AssetDatabase.CreateAsset(clip, assetPath);
            }
            AssetDatabase.SaveAssets();

            var pending = LoadPending();
            pending.items.RemoveAll(p => p.assetPath == assetPath);
            pending.items.Add(new PendingClip { scenePath = scene.path, roomName = take.room.name, assetPath = assetPath });
            SessionState.SetString(PendingKey, JsonUtility.ToJson(pending));

            Debug.Log($"[Fog World] Saved tutorial shadow for {take.room.name}: {assetPath} ({take.frames.Count} frames, {take.shots.Count} shots, {take.time:0.0} s).", take.room);
        }

        static string SafeFileName(string name)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
#endif
    }
}
