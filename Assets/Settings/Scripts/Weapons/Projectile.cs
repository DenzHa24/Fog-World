using FogWorld.Core;
using FogWorld.Fog;
using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// A bullet that travels over time using a ProjectileData's stats.
    /// It sweeps a circle each frame (so fast bullets can't skip through thin walls), carries a small light that
    /// clears fog around it (refilling behind it like all fog), and damages / knocks back what it hits.
    /// Drawn above the fog so shots are always visible.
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

        ProjectileData data;
        LayerMask hitMask;
        Health owner;              // Whoever fired it; never damaged by their own bullet.
        Vector2 velocity;
        Vector2 lastFogPosition;   // Where fog was last cleared, so each frame clears the line since then.
        float distanceTravelled, age;
        bool finished;             // Hit something or ran out of range; waiting for the trail to fade.
        SpriteRenderer spriteRenderer;
        TrailRenderer trail;

        public ProjectileData Data => data;
        public Vector2 Velocity => velocity;

        /// <summary>
        /// Creates a bullet GameObject and sets it flying.
        /// </summary>
        /// <param name="owner">Health of the shooter, so the bullet can't hit them.</param>
        /// <param name="weaponColor">Used as the tint when the projectile data has Use Weapon Color ticked.</param>
        /// <param name="trailMaterial">Material for the trail; no trail is made if null.</param>
        public static Projectile Spawn(ProjectileData data, Vector2 origin, Vector2 direction, LayerMask hitMask,
                                       Health owner, Color weaponColor, Material trailMaterial)
        {
            var bulletObject = new GameObject(data.name);
            bulletObject.transform.position = origin;

            var projectile = bulletObject.AddComponent<Projectile>();
            projectile.data = data;
            projectile.hitMask = hitMask;
            projectile.owner = owner;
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
                RaycastHit2D hit = data.size > 0f
                    ? Physics2D.CircleCast(position, data.size, direction, stepDistance, hitMask)
                    : Physics2D.Raycast(position, direction, stepDistance, hitMask);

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
            var target = hit.collider.GetComponentInParent<Health>();
            if (target != null && target != owner) target.TakeDamage(data.damage, shotFrom);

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

        // Stops the bullet but lets its trail fade out before the object goes away.
        void Finish()
        {
            finished = true;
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
