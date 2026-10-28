using System;
using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Fog;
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

        public bool IsCleared { get; private set; }
        public event Action<Room> Cleared;

        /// <summary>
        /// World-space rectangle of the room. Unity's Rect is built from its bottom-left corner plus size,
        /// so we shift from the center (transform.position) by half the size.
        /// </summary>
        public Rect Bounds => new Rect((Vector2)transform.position - size * 0.5f, size);

        void Start()
        {
            // Every enemy death triggers a re-check of whether ALL enemies are now dead.
            foreach (var enemy in enemies)
                if (enemy != null) enemy.Died += CheckCleared;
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

            if (revealFogOnClear) FogOfWar.RevealArea(Bounds, fogRevealScale);
            foreach (var go in openOnClear)
                if (go != null) go.SetActive(false);

            Cleared?.Invoke(this);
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
