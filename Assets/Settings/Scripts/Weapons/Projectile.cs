using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Enemies;
using FogWorld.Fog;
using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// A bullet that travels over time using a ProjectileData's stats.
    /// It sweeps a circle each frame (so fast bullets can't skip through thin walls), carries a small light that
    /// clears fog around it (refilling behind it like all fog), and damages / knocks back what it hits.
    /// Drawn above the fog so shots are always visible.
    /// Bullets pass through their shooter and the shooter's allies (same EnemyGroup), and do no damage to Shields.
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        const int SortingOrder = 110; // above the fog

        // Below these values a number is treated as zero (avoids divide-by-zero / NaN rotations).
        const float MinSpriteExtent = 0.0001f;
        const float MinSqrSpeedToRotate = 0.0001f;

        // Trail look.
        const float MinTrailWidth = 0.02f;
        const float TrailMinVertexDistance = 0.05f;

        // Most hits found by one sweep; the bullet stops at the first one that isn't its shooter or an ally.
        const int MaxSweepHits = 8;
        static readonly RaycastHit2D[] sweepHits = new RaycastHit2D[MaxSweepHits];
        // Reused buffers for explosions (most colliders caught in one blast, and who's already been hit/pushed).
        const int MaxBlastHits = 32;
        static readonly Collider2D[] blastHits = new Collider2D[MaxBlastHits];
        static readonly HashSet<Health> blastHealths = new HashSet<Health>();
        static readonly HashSet<Rigidbody2D> blastBodies = new HashSet<Rigidbody2D>();

        /// <summary>Every bullet still flying (moths are drawn to their light).</summary>
        public static readonly List<Projectile> Active = new List<Projectile>();

        ProjectileData data;
        LayerMask hitMask;
        Health owner;              // Whoever fired it; never damaged by their own bullet.
        EnemyGroup ownerGroup;     // Enemies in this group are allies of the shooter: the bullet passes through them.
        int damage;                // ProjectileData.damage unless the shooter overrides it.
        Vector2 velocity;
        Vector2 lastFogPosition;   // Where fog was last cleared, so each frame clears the line since then.
        float distanceTravelled, age;
        bool finished;             // Hit something or ran out of range; waiting for the trail to fade.
        SpriteRenderer spriteRenderer;
        TrailRenderer trail;

        /// <summary>
        /// Creates a bullet GameObject and sets it flying.
        /// </summary>
        /// <param name="owner">Health of the shooter, so the bullet can't hit them.</param>
        /// <param name="weaponColor">Used as the tint when the projectile data has Use Weapon Color ticked.</param>
        /// <param name="trailMaterial">Material for the trail; no trail is made if null.</param>
        /// <param name="ownerGroup">Shooter's enemy group; the bullet passes through enemies in it. Null = no allies.</param>
        /// <param name="damageOverride">Damage per hit instead of the projectile's own. 0 or less = use the projectile's.</param>
        public static Projectile Spawn(ProjectileData data, Vector2 origin, Vector2 direction, LayerMask hitMask,
                                       Health owner, Color weaponColor, Material trailMaterial,
                                       EnemyGroup ownerGroup = null, int damageOverride = 0)
        {
            var bulletObject = new GameObject(data.name);
            bulletObject.transform.position = origin;

            var projectile = bulletObject.AddComponent<Projectile>();
            projectile.data = data;
            projectile.hitMask = hitMask;
            projectile.owner = owner;
            projectile.ownerGroup = ownerGroup;
            projectile.damage = damageOverride > 0 ? damageOverride : data.damage;
            projectile.velocity = direction.normalized * data.speed;
            projectile.lastFogPosition = origin;

            Color color = data.useWeaponColor ? weaponColor : data.color;

            // --- Sprite: scaled so its largest side equals the bullet's diameter. ---
            if (data.sprite != null)
            {
                projectile.spriteRenderer = bulletObject.AddComponent<SpriteRenderer>();
                projectile.spriteRenderer.sprite = data.sprite;
                projectile.spriteRenderer.color = color;
                projectile.spriteRenderer.sortingOrder = SortingOrder;

                Vector2 spriteSize = data.sprite.bounds.size;
                float largestSide = Mathf.Max(MinSpriteExtent, Mathf.Max(spriteSize.x, spriteSize.y));
                float diameter = data.size * 2f;
                bulletObject.transform.localScale = Vector3.one * (diameter / largestSide);
            }

            // --- Trail: starts at the bullet's color and width, fades to transparent and zero width. ---
            if (data.trailTime > 0f && trailMaterial != null)
            {
                projectile.trail = bulletObject.AddComponent<TrailRenderer>();
                projectile.trail.sharedMaterial = trailMaterial;
                projectile.trail.time = data.trailTime;
                projectile.trail.startWidth = Mathf.Max(MinTrailWidth, data.size * 2f);
                projectile.trail.endWidth = 0f;

                Color transparentEnd = color;
                transparentEnd.a = 0f;
                projectile.trail.startColor = color;
                projectile.trail.endColor = transparentEnd;
                projectile.trail.minVertexDistance = TrailMinVertexDistance;
                projectile.trail.sortingOrder = SortingOrder - 1; // Just behind the bullet sprite.
            }

            projectile.FaceVelocity();
            if (data.fogLightRadius > 0f)
                FogOfWar.ClearCircleEverywhere(origin, data.fogLightRadius, data.fogClearStrength);
            return projectile;
        }

        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);

        /// <summary>Current flight velocity (zero once it has hit something).</summary>
        public Vector2 Velocity => finished ? Vector2.zero : velocity;
        public bool IsFlying => !finished;
        /// <summary>Radius of fog this bullet lights up as it flies.</summary>
        public float LightRadius => data != null ? data.fogLightRadius : 0f;

        void Update()
        {
            if (finished) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // Paused.

            Vector2 position = transform.position;
            velocity += Vector2.down * data.gravity * dt;
            Vector2 frameMovement = velocity * dt;
            float stepDistance = frameMovement.magnitude;

            // Don't fly past Range: shorten the last step and finish after it.
            bool outOfRange = false;
            float rangeLeft = data.range - distanceTravelled;
            if (stepDistance >= rangeLeft)
            {
                stepDistance = Mathf.Max(0f, rangeLeft);
                outOfRange = true;
            }

            if (stepDistance > 0f)
            {
                Vector2 direction = frameMovement / frameMovement.magnitude;

                // Sweep the bullet along this frame's path so it can't tunnel through thin colliders.
                // A size of 0 means a point bullet, so a plain raycast is enough.
                RaycastHit2D hit = Sweep(position, direction, stepDistance);

                if (hit)
                {
                    // For a circle sweep, centroid is where the bullet's center is at the moment of contact.
                    Vector2 contactCenter = data.size > 0f ? hit.centroid : hit.point;
                    MoveTo(contactCenter);
                    Impact(hit, direction, position);
                    return;
                }

                MoveTo(position + direction * stepDistance);
                distanceTravelled += stepDistance;
            }

            age += dt;
            bool expired = data.lifetime > 0f && age >= data.lifetime;
            if (outOfRange || expired) Finish();
        }

        /// <summary>
        /// Nearest hit along this frame's path, skipping the shooter and its allies so bullets fly through them.
        /// A size of 0 means a point bullet, so a plain raycast is enough.
        /// </summary>
        RaycastHit2D Sweep(Vector2 position, Vector2 direction, float distance)
        {
            var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
            filter.SetLayerMask(hitMask);
            int count = data.size > 0f
                ? Physics2D.CircleCast(position, data.size, direction, filter, sweepHits, distance)
                : Physics2D.Raycast(position, direction, filter, sweepHits, distance);

            RaycastHit2D nearest = default;
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = sweepHits[i];
                if (nearest && hit.distance >= nearest.distance) continue; // Results aren't guaranteed to be sorted.
                if (PassesThrough(hit.collider)) continue;
                nearest = hit;
            }
            return nearest;
        }

        /// <summary>True for the shooter's own colliders and for allied enemies.</summary>
        bool PassesThrough(Collider2D collider)
        {
            if (owner != null && collider.transform.IsChildOf(owner.transform)) return true;
            return EnemyGroup.IsAlly(ownerGroup, collider);
        }

        /// <summary>Moves the bullet and clears fog along the path since the last move.</summary>
        void MoveTo(Vector2 newPosition)
        {
            transform.position = newPosition;
            FaceVelocity();
            if (data.fogLightRadius > 0f)
                FogOfWar.ClearLineEverywhere(lastFogPosition, newPosition, data.fogLightRadius, data.fogClearStrength);
            lastFogPosition = newPosition;
        }

        /// <param name="shotFrom">Position at the start of this frame; used as the damage source for knockback direction.</param>
        void Impact(RaycastHit2D hit, Vector2 direction, Vector2 shotFrom)
        {
            // Explosive bullets replace the single hit with a blast that hits everything around the contact point.
            if (data.explosionRadius > 0f)
            {
                Explode(data.size > 0f ? hit.centroid : hit.point);
                Finish();
                return;
            }

            // Shields soak the hit: no damage to whoever carries them.
            bool blocked = hit.collider.GetComponent<Shield>() != null;
            var target = hit.collider.GetComponentInParent<Health>();
            if (!blocked && target != null && target != owner) target.TakeDamage(damage, shotFrom);

            // Physical push, only for objects driven by physics.
            if (data.knockback != 0f)
            {
                var body = hit.rigidbody;
                if (body != null && body.bodyType == RigidbodyType2D.Dynamic)
                    body.AddForce(direction * data.knockback, ForceMode2D.Impulse);
            }

            if (data.fogImpactRadius > 0f)
                FogOfWar.ClearCircleEverywhere(hit.point, data.fogImpactRadius, data.fogClearStrength);
            Finish();
        }

        /// <summary>
        /// Blast at <paramref name="center"/>: damages every Health within Explosion Radius once (the bullet's damage),
        /// pushes physics objects away, clears fog and shows a flash. Skips the shooter and its allies.
        /// Splash goes around Shields: they only stop direct hits.
        /// </summary>
        void Explode(Vector2 center)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(hitMask);
            int count = Physics2D.OverlapCircle(center, data.explosionRadius, filter, blastHits);

            blastHealths.Clear();
            blastBodies.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider2D collider = blastHits[i];
                if (PassesThrough(collider)) continue; // Shooter and allies.

                var health = collider.GetComponentInParent<Health>();
                if (health != null && blastHealths.Add(health)) health.TakeDamage(damage, center);

                var body = collider.attachedRigidbody;
                if (data.explosionKnockback != 0f && body != null && body.bodyType == RigidbodyType2D.Dynamic && blastBodies.Add(body))
                {
                    Vector2 away = body.position - center;
                    if (away.sqrMagnitude < 0.0001f) away = Vector2.up;
                    body.AddForce(away.normalized * data.explosionKnockback, ForceMode2D.Impulse);
                }
            }

            float fogRadius = Mathf.Max(data.fogImpactRadius, data.explosionRadius);
            if (fogRadius > 0f) FogOfWar.ClearCircleEverywhere(center, fogRadius, data.fogClearStrength);
            ExplosionFlash.Spawn(center, data.explosionRadius, data.explosionColor, data.explosionSprite);
            if (data.explosionSound != null) AudioSource.PlayClipAtPoint(data.explosionSound, center);
        }

        // Stops the bullet but lets its trail fade out before the object goes away.
        void Finish()
        {
            finished = true;
            Active.Remove(this);
            if (spriteRenderer != null) spriteRenderer.enabled = false;
            if (trail != null)
            {
                trail.emitting = false;
                Destroy(gameObject, trail.time);
            }
            else Destroy(gameObject);
        }

        /// <summary>Rotates the bullet to point along its velocity.</summary>
        void FaceVelocity()
        {
            if (velocity.sqrMagnitude < MinSqrSpeedToRotate) return;
            float angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        void OnDrawGizmosSelected()
        {
            if (data == null) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, data.size);
        }
    }
}
