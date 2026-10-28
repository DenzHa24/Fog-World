using UnityEngine;

namespace FogWorld.Core
{
    /// <summary>
    /// Placeholder hit feedback: flashes the sprite white when damaged and blinks it while invulnerable.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DamageFlash : MonoBehaviour
    {
        public SpriteRenderer target;
        public Color flashColor = Color.white;
        public float flashTime = 0.08f;
        public bool blinkWhileInvulnerable;

        Health health;
        Color baseColor;
        float flashUntil;

        void Awake()
        {
            health = GetComponent<Health>();
            if (target == null) target = GetComponentInChildren<SpriteRenderer>();
            baseColor = target.color;
        }

        void OnEnable() => health.Damaged += OnDamaged;
        void OnDisable() => health.Damaged -= OnDamaged;

        void OnDamaged(int amount, Vector2 source) => flashUntil = Time.time + flashTime;

        void LateUpdate()
        {
            Color c = Time.time < flashUntil ? flashColor : baseColor;
            if (blinkWhileInvulnerable && health.IsInvulnerable && Mathf.Repeat(Time.time, 0.16f) > 0.08f)
                c.a *= 0.25f;
            target.color = c;
        }
    }
}
