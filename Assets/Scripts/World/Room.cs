using System;
using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Fog;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// One discrete screen of the level. The camera frames it while the player is inside.
    /// Killing every enemy in Enemies clears the room: fog fades out and gates open.
    /// </summary>
    public class Room : MonoBehaviour
    {
        public Vector2 size = new Vector2(32f, 18f);
        [Tooltip("Where the player respawns after dying in (or falling out of) this room.")]
        public Transform spawnPoint;
        public FogOfWar fog;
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
            if (fog != null) fog.Reveal();
            foreach (var go in openOnClear)
                if (go != null) go.SetActive(false);
            Cleared?.Invoke(this);
        }

        public string CurrentPrompt => IsCleared && !string.IsNullOrEmpty(clearedPrompt) ? clearedPrompt : prompt;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.4f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
