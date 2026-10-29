using System;
using UnityEngine;

namespace FogWorld.Core
{
    /// <summary>Integer hit points with optional invulnerability frames. Used by the player and enemies.</summary>
    public class Health : MonoBehaviour
    {
        public int maxHealth = 3;
        [Tooltip("Seconds of invulnerability after taking damage (i-frames).")]
        public float invulnerabilityTime = 0f;

        public int Current { get; private set; }
        public bool IsDead => Current <= 0;
        public bool IsInvulnerable => Time.time < invulnerableUntil;

        /// <summary>Raised with (amount, source position) after damage is applied.</summary>
        public event Action<int, Vector2> Damaged;
        public event Action Died;
        /// <summary>Raised whenever Current changes.</summary>
        public event Action Changed;

        // Time.time at which the current i-frames end. Starts in the past so nothing begins invulnerable.
        float invulnerableUntil = float.NegativeInfinity;

        void Awake() => Current = maxHealth;

        /// <summary>
        /// Removes health and starts i-frames. Ignored for non-positive amounts, or while dead or invulnerable.
        /// </summary>
        /// <param name="sourcePosition">Where the hit came from; listeners use it for knockback direction.</param>
        /// <returns>True if the damage was applied.</returns>
        public bool TakeDamage(int amount, Vector2 sourcePosition)
        {
            if (amount <= 0 || IsDead || IsInvulnerable) return false;

            Current = Mathf.Max(0, Current - amount);
            invulnerableUntil = Time.time + invulnerabilityTime;

            // Order matters: Damaged first (flash/knockback), then Changed (UI), then Died last.
            Damaged?.Invoke(amount, sourcePosition);
            Changed?.Invoke();
            if (Current == 0) Died?.Invoke();
            return true;
        }

        /// <summary>Refills health. Grants i-frames so a respawning player isn't hit instantly.</summary>
        public void ResetHealth()
        {
            Current = maxHealth;
            invulnerableUntil = Time.time + invulnerabilityTime;
            Changed?.Invoke();
        }
    }
}
