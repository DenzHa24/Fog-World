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
        public Vector2 size = new Vector2(32f, 18f);
        [Tooltip("Where the player respawns after dying in (or falling out of) this room.")]
        public Transform spawnPoint;
        [Tooltip("Lock the camera to frame this whole room while the player is inside, even when the camera is set to Follow Player (e.g. arenas, boss rooms).")]
        public bool lockCamera;
        [Tooltip("Grow an oval clearing out from the room's center when it's cleared.")]
        public bool revealFogOnClear = true;
        [Tooltip("Size of that oval relative to the room. 1 touches the room's edges; above 1 spills past them (corners stay foggy until about 1.4).")]
        [Min(0.1f)] public float fogRevealScale = 1.25f;
        public List<Health> enemies = new List<Health>();
        [Tooltip("Disabled when the room is cleared (e.g. locked gates).")]
        public List<GameObject> openOnClear = new List<GameObject>();

        [Header("Tutorial Text")]
        [TextArea(2, 4)] public string prompt;
        [TextArea(2, 4)] public string clearedPrompt;
        [Tooltip("Big center-screen message shown once when the room is cleared.")]
        public string clearedMessage;

        public bool IsCleared { get; private set; }
        public event Action<Room> Cleared;

        public Rect Bounds => new Rect((Vector2)transform.position - size * 0.5f, size);

        void Start()
        {
            foreach (var enemy in enemies)
                if (enemy != null) enemy.Died += CheckCleared;
        }

        void CheckCleared()
        {
            if (IsCleared || enemies.Count == 0) return;
            foreach (var enemy in enemies)
                if (enemy != null && !enemy.IsDead) return;
            Clear();
        }

        public void Clear()
        {
            if (IsCleared) return;
            IsCleared = true;
            if (revealFogOnClear) FogOfWar.RevealArea(Bounds, fogRevealScale);
            foreach (var go in openOnClear)
                if (go != null) go.SetActive(false);
            Cleared?.Invoke(this);
        }

        public string CurrentPrompt => IsCleared && !string.IsNullOrEmpty(clearedPrompt) ? clearedPrompt : prompt;

        void OnDrawGizmos()
        {
            Gizmos.color = lockCamera ? new Color(0.3f, 0.8f, 1f, 0.6f) : new Color(1f, 0.8f, 0.2f, 0.4f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
