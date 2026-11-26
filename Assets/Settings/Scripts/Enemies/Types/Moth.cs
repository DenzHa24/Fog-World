using FogWorld.Weapons;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Small, fragile flyer drawn to light. It ignores the player's body, but chases bullets flying nearby (their
    /// light) and flocks to where the player last fired. Firing near a swarm pulls it onto you, so the fight is about
    /// when to shoot. Otherwise it flutters around its home. Hurts by touch. Place several together as a swarm.
    /// </summary>
    [RequireComponent(typeof(FlyingMotor))]
    public class Moth : Enemy
    {
        [Header("Moth")]
        [Tooltip("Notices bullets and gunshots within this distance.")]
        public float attractRadius = 8f;
        [Tooltip("Seconds it keeps heading for the spot of the last gunshot.")]
        public float interestTime = 3f;
        [Tooltip("Flutters within this distance of home while nothing has its attention.")]
        public float wanderRadius = 2f;
        [Tooltip("Random sideways jitter strength while flying.")]
        public float flutter = 6f;

        // The last shot the player fired, shared by every moth.
        static PlayerWeapons listenedWeapons;
        static Vector2 lastShotPosition;
        static float lastShotTime = float.NegativeInfinity;

        // Statics survive leaving Play mode when domain reload is off, and Time.time restarts at 0; forget old shots.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlayMode() => lastShotTime = float.NegativeInfinity;

        // Moths don't wake up to the player; they react to light instead.
        protected override bool ReactsToPlayer => false;

        FlyingMotor motor;
        Vector2 wanderTarget;
        float nextWander;
        float noiseSeed;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<FlyingMotor>();
            noiseSeed = Random.value * 100f;
            wanderTarget = HomePosition;
        }

        protected override void Tick(float dt)
        {
            ListenForShots();
            Vector2 position = Position;

            Projectile bullet = NearestBullet(position);
            if (bullet != null) motor.FlyToward(bullet.transform.position, dt);
            else if (Time.time - lastShotTime < interestTime && Vector2.Distance(position, lastShotPosition) < attractRadius * 1.5f)
                motor.FlyToward(lastShotPosition, dt);
            else
            {
                if (Time.time >= nextWander)
                {
                    nextWander = Time.time + Random.Range(0.6f, 1.6f);
                    wanderTarget = HomePosition + Random.insideUnitCircle * wanderRadius;
                }
                motor.FlyToward(wanderTarget, dt);
            }

            // Flutter: a wobbly sideways push so they never fly quite straight.
            float wobble = (Mathf.PerlinNoise(noiseSeed, Time.time * 3f) - 0.5f) * 2f;
            Vector2 velocity = Body.linearVelocity;
            Vector2 side = velocity.sqrMagnitude > 0.01f ? Vector2.Perpendicular(velocity.normalized) : Vector2.up;
            Body.linearVelocity = velocity + side * wobble * flutter * dt;
        }

        Projectile NearestBullet(Vector2 position)
        {
            Projectile nearest = null;
            float best = attractRadius * attractRadius;
            foreach (var bullet in Projectile.Active)
            {
                if (bullet == null || !bullet.IsFlying || bullet.LightRadius <= 0f) continue;
                float sqr = ((Vector2)bullet.transform.position - position).sqrMagnitude;
                if (sqr >= best) continue;
                best = sqr;
                nearest = bullet;
            }
            return nearest;
        }

        static void ListenForShots()
        {
            if (listenedWeapons != null || Player == null) return;
            listenedWeapons = Player.GetComponent<PlayerWeapons>();
            if (listenedWeapons != null) listenedWeapons.Fired += OnPlayerFired;
        }

        static void OnPlayerFired(WeaponInstance weapon)
        {
            if (listenedWeapons == null) return;
            lastShotPosition = listenedWeapons.MuzzlePosition;
            lastShotTime = Time.time;
        }

        protected override void OnResumed() => motor.Invalidate();
    }
}
