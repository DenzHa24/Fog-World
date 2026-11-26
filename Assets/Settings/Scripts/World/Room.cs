using System;
using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Fog;
using FogWorld.Tutorial;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// One area of the level, used for respawning, tutorial text and clearing.
    /// The camera follows the player by default; it only frames this room if the camera is in
    /// Room Locked mode or Lock Camera is ticked here.
    /// Killing every enemy in Enemies clears the room: an oval clearing grows from its center and gates open.
    /// The fog itself is a separate, level-wide layer (FogOfWar); rooms only ask it to reveal their area.
    /// </summary>
    public class Room : MonoBehaviour
    {
        [Tooltip("Width and height in world units, centered on this object.")]
        public Vector2 size = new Vector2(32f, 18f);
        [Tooltip("Where the player respawns after dying in (or falling out of) this room.")]
        public Transform spawnPoint;
        [Tooltip("Lock the camera to frame this whole room while the player is inside, even when the camera is set to Follow Player (e.g. arenas, boss rooms).")]
        public bool lockCamera;
        [Tooltip("Grow an oval clearing out from the room's center when it's cleared.")]
        public bool revealFogOnClear = true;
        [Tooltip("Size of that oval relative to the room. 1 touches the room's edges; above 1 spills past them (corners stay foggy until about 1.4).")]
        [Min(0.1f)] public float fogRevealScale = 1.25f;
        [Tooltip("How thick the fog is inside this room. Higher = shots, the player and density-affected lights clear less. 1 = normal.")]
        [Min(0.05f)] public float fogWeight = 1f;
        [Tooltip("Killing all of these clears the room. Leave empty for a room that can't be cleared by combat.")]
        public List<Health> enemies = new List<Health>();
        [Tooltip("Disabled when the room is cleared (e.g. locked gates).")]
        public List<GameObject> openOnClear = new List<GameObject>();

        [Header("Tutorial Text")]
        [TextArea(2, 4)] public string prompt;
        [Tooltip("Replaces Prompt once the room is cleared. Empty = keep showing Prompt.")]
        [TextArea(2, 4)] public string clearedPrompt;
        [Tooltip("Big center-screen message shown once when the room is cleared.")]
        public string clearedMessage;

        [Header("Tutorial Shadow")]
        [Tooltip("Show a shadow of the player replaying Shadow Clip in this room. Needs a clip; ticked without one logs a warning.")]
        public bool tutorialShadow;
        [Tooltip("The recorded run the shadow replays. Filled in automatically after recording with ShadowRecorder.")]
        public ShadowClip shadowClip;

        /// <summary>True when this room should play a shadow: opted in, with a playable clip and a spawn point to play it from.</summary>
        public bool HasShadow => tutorialShadow && shadowClip != null && shadowClip.IsPlayable && spawnPoint != null;

        /// <summary>
        /// Every enabled room in every loaded scene. Rooms add themselves here so systems that span
        /// sections (like the tutorial shadows and RoomStreamManager) work with rooms streamed in from other scenes.
        /// </summary>
        public static readonly List<Room> All = new List<Room>();

        public bool IsCleared { get; private set; }
        public event Action<Room> Cleared;
        /// <summary>Raised when any room is cleared, so listeners don't need a reference to each (streamed) room.</summary>
        public static event Action<Room> AnyCleared;

        /// <summary>
        /// World-space rectangle of the room. Unity's Rect is built from its bottom-left corner plus size,
        /// so we shift from the center (transform.position) by half the size.
        /// </summary>
        public Rect Bounds => new Rect((Vector2)transform.position - size * 0.5f, size);

        // Prompt as authored, so a reset can undo a pickup having replaced it.
        string startingPrompt;

        void Awake() => startingPrompt = prompt;
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Start()
        {
            // Every enemy death triggers a re-check of whether ALL enemies are now dead.
            foreach (var enemy in enemies)
                if (enemy != null) enemy.Died += CheckCleared;

            // Cleared on an earlier visit (its scene was streamed out and back in): come back cleared, quietly.
            // The fog reveal isn't redone: FogOfWar lives in the main scene and still has it.
            if (UsedOnce.IsUsed(this))
            {
                IsCleared = true;
                foreach (var enemy in enemies)
                    if (enemy != null) enemy.gameObject.SetActive(false);
                foreach (var go in openOnClear)
                    if (go != null) go.SetActive(false);
            }
        }

        /// <summary>Adds an enemy at runtime (e.g. a Splitter's halves) so the room isn't cleared until it dies too.</summary>
        public void AddEnemy(Health enemy)
        {
            if (enemy == null || enemies.Contains(enemy)) return;
            enemies.Add(enemy);
            enemy.Died += CheckCleared;
        }

        /// <summary>Undoes AddEnemy (the enemy is being destroyed).</summary>
        public void RemoveEnemy(Health enemy)
        {
            if (enemy == null || !enemies.Remove(enemy)) return;
            enemy.Died -= CheckCleared;
        }

        /// <summary>The room whose Enemies list holds this enemy, or null.</summary>
        public static Room Holding(Health enemy)
        {
            foreach (var room in All)
                if (room.enemies.Contains(enemy)) return room;
            return null;
        }

        void CheckCleared()
        {
            // enemies.Count == 0 guard: a room with no enemies never clears itself by "vacuous truth".
            if (IsCleared || enemies.Count == 0) return;

            // Any enemy still alive = not cleared yet. Destroyed (null) entries count as dead.
            foreach (var enemy in enemies)
                if (enemy != null && !enemy.IsDead) return;

            Clear();
        }

        /// <summary>Marks the room cleared: reveals fog, opens gates, notifies listeners. Safe to call more than once.</summary>
        public void Clear()
        {
            if (IsCleared) return;
            IsCleared = true;
            UsedOnce.MarkUsed(this);

            if (revealFogOnClear) FogOfWar.RevealArea(Bounds, fogRevealScale);
            foreach (var go in openOnClear)
                if (go != null) go.SetActive(false);

            Cleared?.Invoke(this);
            AnyCleared?.Invoke(this);
        }

        /// <summary>
        /// Puts the room back to how it started, for re-recording a tutorial shadow take (ShadowRecorder's reset key).
        /// Revives enemies, closes gates and restores the prompt. The fog reveal can't be undone (FogOfWar reveals are
        /// permanent), and restoring pickups is the recorder's job since they destroy themselves.
        /// </summary>
        public void ResetForRecording()
        {
            IsCleared = false;
            prompt = startingPrompt;
            foreach (var enemy in enemies)
            {
                if (enemy == null) continue;
                enemy.gameObject.SetActive(true); // Target dummies deactivate themselves on death.
                enemy.ResetHealth();
            }
            foreach (var go in openOnClear)
                if (go != null) go.SetActive(true);
        }

        /// <summary>The prompt the HUD should show right now (cleared text once cleared, if any).</summary>
        public string CurrentPrompt => IsCleared && !string.IsNullOrEmpty(clearedPrompt) ? clearedPrompt : prompt;

        // Editor-only outline: blue for camera-locking rooms, yellow for normal ones.
        void OnDrawGizmos()
        {
            Gizmos.color = lockCamera ? new Color(0.3f, 0.8f, 1f, 0.6f) : new Color(1f, 0.8f, 0.2f, 0.4f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
