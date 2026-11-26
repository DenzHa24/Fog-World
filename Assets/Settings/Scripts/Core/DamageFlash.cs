using UnityEngine;

namespace FogWorld.Core
{
    /// <summary>
    /// Placeholder hit feedback: flashes the sprite white when damaged and blinks it while invulnerable.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DamageFlash : MonoBehaviour
    {
        // How long one full blink cycle lasts, and how much of it the sprite spends faded.
        const float BlinkPeriod = 0.16f;
        const float BlinkVisibleTime = 0.08f;
        const float BlinkFadedAlpha = 0.25f;

        [Tooltip("Sprite to tint. Empty = first SpriteRenderer found in children.")]
        public SpriteRenderer target;
        public Color flashColor = Color.white;
        [Tooltip("Seconds the flash color is shown after each hit.")]
        public float flashTime = 0.08f;
        [Tooltip("Fade the sprite in and out while the Health component's i-frames are active.")]
        public bool blinkWhileInvulnerable;

        Health health;
        Color baseColor;      // The sprite's original tint, restored after each flash.
        float flashUntil;     // Time.time at which the current flash ends.

        void Awake()
        {
            health = GetComponent<Health>();
            if (target == null) target = GetComponentInChildren<SpriteRenderer>();
            if (target == null)
            {
                Debug.LogWarning($"[Fog World] {name} has a DamageFlash but no SpriteRenderer to flash.", this);
                enabled = false; // Never enabled, so OnEnable doesn't subscribe and LateUpdate doesn't run.
                return;
            }
            baseColor = target.color;
        }

        void OnEnable() => health.Damaged += OnDamaged;
        void OnDisable() => health.Damaged -= OnDamaged;

        void OnDamaged(int amount, Vector2 source) => flashUntil = Time.time + flashTime;

        // LateUpdate so this tint wins over anything else that set the color earlier in the frame.
        void LateUpdate()
        {
            Color tint = Time.time < flashUntil ? flashColor : baseColor;

            // Blink by fading out for the second half of every BlinkPeriod.
            if (blinkWhileInvulnerable && health.IsInvulnerable && Mathf.Repeat(Time.time, BlinkPeriod) > BlinkVisibleTime)
                tint.a *= BlinkFadedAlpha;

            target.color = tint;
        }
    }
}
