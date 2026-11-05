using FogWorld.Fog;
using FogWorld.Weapons;
using UnityEngine;

namespace FogWorld.Tutorial
{
    /// <summary>
    /// A visual-only bullet fired by a TutorialShadow. Flies like the weapon's real Projectile (speed, gravity, range,
    /// sprite, trail) but never damages, never hits enemies or the player, and stops only at the Ground layer.
    /// Deliberately not a Projectile: those damage, clear fog at full strength and draw above the fog.
    /// Thins the fog weakly along its path, but only while its shadow is still inside its room.
    /// Sorts below the fog like the rest of the shadow.
    /// </summary>
    public class ShadowShot : MonoBehaviour
    {
        // Below these values a number is treated as zero (avoids divide-by-zero / NaN rotations).
        const float MinSpriteExtent = 0.0001f;
        const float MinSqrSpeedToRotate = 0.0001f;
        const float MinTrailWidth = 0.03f;
        const float TrailMinVertexDistance = 0.05f;
        // Built-in "Ignore Raycast" layer, like the shadow itself.
        const int ShadowLayer = 2;

        static int groundMask = -1; // Layer mask for "Ground", looked up once.

        ProjectileData data;
        TutorialShadow owner;          // Shadow that fired it; fog thinning stops once it leaves its room.
        TutorialShadow.Settings settings;
        Vector2 lastFogPosition;       // Where fog was last thinned, so each move thins the line since then.
        Vector2 velocity;
        float distanceTravelled;
        float age;
        float range;
        bool finished;
        SpriteRenderer spriteRenderer;
        TrailRenderer trail;

        /// <summary>Creates a shadow bullet and sets it flying.</summary>
        public static ShadowShot Spawn(TutorialShadow owner, ProjectileData data, Vector2 origin, Vector2 direction, TutorialShadow.Settings settings,
                                       Material spriteMaterial, Material trailMaterial, int sortingOrder)
        {
            if (groundMask < 0) groundMask = LayerMask.GetMask("Ground");

            var go = new GameObject($"Shadow Shot ({data.name})") { layer = ShadowLayer };
            go.transform.position = origin;
            var shot = go.AddComponent<ShadowShot>();
            shot.data = data;
            shot.owner = owner;
            shot.settings = settings;
            shot.lastFogPosition = origin;
            shot.velocity = direction.normalized * data.speed * settings.shotSpeedScale;
            shot.range = data.range;

            Color color = settings.shotColor;
            float radius = data.size * settings.shotSizeScale;

            if (data.sprite != null)
            {
                shot.spriteRenderer = go.AddComponent<SpriteRenderer>();
                shot.spriteRenderer.sprite = data.sprite;
                if (spriteMaterial != null) shot.spriteRenderer.sharedMaterial = spriteMaterial;
                shot.spriteRenderer.color = color;
                shot.spriteRenderer.sortingOrder = sortingOrder;
                Vector2 spriteSize = data.sprite.bounds.size;
                float largestSide = Mathf.Max(MinSpriteExtent, Mathf.Max(spriteSize.x, spriteSize.y));
                go.transform.localScale = Vector3.one * (radius * 2f / largestSide);
            }

            // A longer trail than the real bullet, so the shot's path is easy to follow.
            float trailTime = Mathf.Max(data.trailTime, settings.shotMinTrailTime);
            if (trailTime > 0f && trailMaterial != null)
            {
                shot.trail = go.AddComponent<TrailRenderer>();
                shot.trail.sharedMaterial = trailMaterial;
                shot.trail.time = trailTime;
                shot.trail.startWidth = Mathf.Max(MinTrailWidth, radius * 2f);
                shot.trail.endWidth = 0f;
                Color end = color;
                end.a = 0f;
                shot.trail.startColor = color;
                shot.trail.endColor = end;
                shot.trail.minVertexDistance = TrailMinVertexDistance;
                shot.trail.sortingOrder = sortingOrder - 1;
            }

            shot.FaceVelocity();
            return shot;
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

            bool outOfRange = false;
            float rangeLeft = range - distanceTravelled;
            if (stepDistance >= rangeLeft)
            {
                stepDistance = Mathf.Max(0f, rangeLeft);
                outOfRange = true;
            }

            if (stepDistance > 0f)
            {
                Vector2 direction = frameMovement / frameMovement.magnitude;
                // Ground only: walls stop the shot, enemies and the player are passed straight through.
                RaycastHit2D hit = Physics2D.Raycast(position, direction, stepDistance, groundMask);
                if (hit)
                {
                    MoveTo(hit.point);
                    Finish();
                    return;
                }
                MoveTo(position + direction * stepDistance);
                distanceTravelled += stepDistance;
            }

            age += dt;
            bool expired = data.lifetime > 0f && age >= data.lifetime;
            if (outOfRange || expired) Finish();
        }

        /// <summary>Moves the shot and, while its shadow is in its room, thins fog along the path since the last move.</summary>
        void MoveTo(Vector2 newPosition)
        {
            transform.position = newPosition;
            FaceVelocity();
            if (owner != null && owner.InRoomPhase && settings.shotFogRadius > 0f)
                FogOfWar.ClearLineEverywhere(lastFogPosition, newPosition, settings.shotFogRadius, settings.shotFogStrength);
            lastFogPosition = newPosition;
        }

        // Stops the shot but lets its trail fade out first.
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
            if (velocity.sqrMagnitude < MinSqrSpeedToRotate) return;
            float angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }
    }
}
