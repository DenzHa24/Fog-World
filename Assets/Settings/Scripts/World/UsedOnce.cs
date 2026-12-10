using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Remembers one-shot things (opened doors, collected keys, key rewards) across room streaming and deaths,
    /// so a room that unloads and loads again doesn't relock its doors or hand out the same key twice.
    /// Things are identified by scene name + hierarchy path, so keep sibling names unique (Unity's "Door (1)" is fine).
    /// shortcut: lasts for the play session only; save it to disk once there's a save system.
    /// </summary>
    public static class UsedOnce
    {
        static readonly HashSet<string> used = new HashSet<string>();

        // Statics survive leaving Play mode when domain reload is off; start every session fresh.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlayMode() => used.Clear();

        public static bool IsUsed(Component thing) => used.Contains(IdOf(thing));
        public static void MarkUsed(Component thing) => used.Add(IdOf(thing));

        /// <summary>An ID that stays the same when the thing's scene unloads and loads again.</summary>
        public static string IdOf(Component thing)
        {
            string path = thing.name;
            for (Transform parent = thing.transform.parent; parent != null; parent = parent.parent)
                path = parent.name + "/" + path;
            return thing.gameObject.scene.name + ":" + path + ":" + thing.GetType().Name;
        }
    }
}
