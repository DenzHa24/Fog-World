using System;
using System.Collections.Generic;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Player
{
    /// <summary>Keys the player is carrying. Kept on death; each one is used up by the door it opens.</summary>
    public class PlayerKeys : MonoBehaviour
    {
        readonly List<KeyType> keys = new List<KeyType>();

        public IReadOnlyList<KeyType> Keys => keys;
        public event Action Changed;

        /// <summary>The player's keys, added on demand so keys work on any player, even one set up before keys existed.</summary>
        public static PlayerKeys Of(Component player)
        {
            var playerKeys = player.GetComponent<PlayerKeys>();
            return playerKeys != null ? playerKeys : player.gameObject.AddComponent<PlayerKeys>();
        }

        public void Add(KeyType key)
        {
            if (key == null) return;
            keys.Add(key);
            Changed?.Invoke();
        }

        /// <summary>Uses up one key of this type. False if the player has none.</summary>
        public bool TryUse(KeyType key)
        {
            if (key == null || !keys.Remove(key)) return false;
            Changed?.Invoke();
            return true;
        }
    }
}
