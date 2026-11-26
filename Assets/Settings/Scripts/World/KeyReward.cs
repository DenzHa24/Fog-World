using FogWorld.Core;
using FogWorld.Player;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Put on an enemy: killing it gives the player a key straight away. Only once, even if the enemy respawns.</summary>
    [RequireComponent(typeof(Health))]
    public class KeyReward : MonoBehaviour
    {
        public KeyType key;

        Health health;

        void Awake()
        {
            health = GetComponent<Health>();
            health.Died += GiveKey;
        }

        void OnDestroy()
        {
            if (health != null) health.Died -= GiveKey;
        }

        void GiveKey()
        {
            if (key == null || UsedOnce.IsUsed(this)) return;
            var player = FindAnyObjectByType<PlayerLife>();
            if (player == null) return;
            PlayerKeys.Of(player).Add(key);
            UsedOnce.MarkUsed(this);
        }
    }
}
