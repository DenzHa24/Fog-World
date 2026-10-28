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

        ProjectileData data;
        LayerMask hitMask;
        Health owner;
        Vector2 velocity;
        Vector2 lastFogPos;
        float travelled, age;
        bool finished;
        SpriteRenderer spriteRenderer;
        TrailRenderer trail;

        public ProjectileData Data => data;
        public Vector2 Velocity => velocity;

        public static Projectile Spawn(ProjectileData data, Vector2 origin, Vector2 direction, LayerMask hitMask,
                                       Health owner, Color weaponColor, Material trailMaterial)
        {
            var go = new GameObject(data.name);
            go.transform.position = origin;
            var p = go.AddComponent<Projectile>();
            p.data = data;
            p.hitMask = hitMask;
            p.owner = owner;
            p.velocity = direction.normalized * data.speed;
            p.lastFogPos = origin;

            Color color = data.useWeaponColor ? weaponColor : data.color;

            if (data.sprite != null)
            {
                p.spriteRenderer = go.AddComponent<SpriteRenderer>();
                p.spriteRenderer.sprite = data.sprite;
                p.spriteRenderer.color = color;
                p.spriteRenderer.sortingOrder = SortingOrder;
                Vector2 spriteSize = data.sprite.bounds.size;
                float largest = Mathf.Max(0.0001f, Mathf.Max(spriteSize.x, spriteSize.y));
                go.transform.localScale = Vector3.one * (data.size * 2f / largest);
            }

            if (data.trailTime > 0f && trailMaterial != null)
            {
                p.trail = go.AddComponent<TrailRenderer>();
                p.trail.sharedMaterial = trailMaterial;
                p.trail.time = data.trailTime;
                p.trail.startWidth = Mathf.Max(0.02f, data.size * 2f);
                p.trail.endWidth = 0f;
                Color end = color;
                end.a = 0f;
                p.trail.startColor = color;
                p.trail.endColor = end;
                p.trail.minVertexDistance = 0.05f;
                p.trail.sortingOrder = SortingOrder - 1;
            }

            p.FaceVelocity();
            if (data.fogLightRadius > 0f)
                FogOfWar.ClearCircleEverywhere(origin, data.fogLightRadius, data.fogClearStrength);
            return p;
        }

        void Update()
        {
            if (finished) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector2 pos = transform.position;
            velocity += Vector2.down * data.gravity * dt;
            Vector2 step = velocity * dt;
            float distance = step.magnitude;

            bool outOfRange = false;
            float remaining = data.range - travelled;
            if (distance >= remaining)
            {
                distance = Mathf.Max(0f, remaining);
                outOfRange = true;
            }

            if (distance > 0f)
            {
                Vector2 dir = step / step.magnitude;
                RaycastHit2D hit = data.size > 0f
                    ? Physics2D.CircleCast(pos, data.size, dir, distance, hitMask)
                    : Physics2D.Raycast(pos, dir, distance, hitMask);

                if (hit)
                {
                    Vector2 contactCenter = data.size > 0f ? hit.centroid : hit.point;
                    MoveTo(contactCenter);
                    Impact(hit, dir, pos);
                    return;
                }

                MoveTo(pos + dir * distance);
                travelled += distance;
            }

            age += dt;
            if (outOfRange || (data.lifetime > 0f && age >= data.lifetime)) Finish();
        }

        void MoveTo(Vector2 newPos)
        {
            transform.position = newPos;
            FaceVelocity();
            if (data.fogLightRadius > 0f)
                FogOfWar.ClearLineEverywhere(lastFogPos, newPos, data.fogLightRadius, data.fogClearStrength);
            lastFogPos = newPos;
        }

        void Impact(RaycastHit2D hit, Vector2 dir, Vector2 from)
        {
            var target = hit.collider.GetComponentInParent<Health>();
            if (target != null && target != owner) target.TakeDamage(data.damage, from);

            if (data.knockback != 0f)
            {
                var body = hit.rigidbody;
                if (body != null && body.bodyType == RigidbodyType2D.Dynamic)
                    body.AddForce(dir * data.knockback, ForceMode2D.Impulse);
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

        void FaceVelocity()
        {
            if (velocity.sqrMagnitude < 0.0001f) return;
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
