using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Stationary long-range shooter hidden in the fog. Before each shot it paints a red laser (AimLaser) on the
    /// player that shows through the fog: the laser tracks for Aim Time, then holds still for Lock Time (dodge now!)
    /// and fires one fast, hard-hitting bullet along it. Sees through fog by default (Fog Blocks View off).
    /// </summary>
    [RequireComponent(typeof(EnemyGun), typeof(AimLaser))]
    public class FogSniper : Enemy
    {
        // Laser width multipliers: thin while tracking, thicker and blinking once locked.
        const float LockedWidth = 2.5f;
        const float LockedBlinkWidth = 1.5f;
        const float LockedBlinkRate = 16f;

        enum State { Idle, Aiming, Locked }

        [Header("Sniper")]
        [Tooltip("Seconds the laser tracks the player.")]
        public float aimTime = 1.2f;
        [Tooltip("Seconds the laser holds still before firing.")]
        public float lockTime = 0.35f;
        [Tooltip("Seconds between shots.")]
        public float shotCooldown = 2.5f;

        EnemyGun gun;
        AimLaser laser;
        State state;
        float stateEnds;
        float nextShot;
        Vector2 lockedAim;

        protected override void Awake()
        {
            base.Awake();
            gun = GetComponent<EnemyGun>();
            laser = GetComponent<AimLaser>();
            gun.telegraphTime = 0f; // The laser is its warning.
        }

        protected override void Tick(float dt)
        {
            bool hasTarget = IsAwake && CanSeePlayer && gun.InRange(PlayerPosition);
            if (!hasTarget)
            {
                state = State.Idle;
                laser.Hide();
                return;
            }

            switch (state)
            {
                case State.Idle:
                    gun.AimAt(DirectionToPlayer);
                    laser.Hide();
                    if (Time.time >= nextShot && gun.Instance != null && gun.Instance.CanFire)
                        Enter(State.Aiming, aimTime);
                    break;

                case State.Aiming:
                    gun.AimAt(DirectionToPlayer);
                    lockedAim = gun.AimDirection;
                    laser.Show(gun.MuzzlePosition, lockedAim, gun.range);
                    if (Time.time >= stateEnds) Enter(State.Locked, lockTime);
                    break;

                case State.Locked:
                    bool blink = Mathf.Repeat(Time.time * LockedBlinkRate, 1f) < 0.5f;
                    laser.Show(gun.MuzzlePosition, lockedAim, gun.range, blink ? LockedWidth : LockedBlinkWidth);
                    if (Time.time >= stateEnds)
                    {
                        gun.Fire(lockedAim, useAmmo: true);
                        nextShot = Time.time + shotCooldown;
                        laser.Hide();
                        state = State.Idle;
                    }
                    break;
            }
        }

        void Enter(State next, float duration)
        {
            state = next;
            stateEnds = Time.time + duration;
        }

        protected override void OnGiveUp()
        {
            state = State.Idle;
            laser.Hide();
        }

        protected override void OnReset()
        {
            state = State.Idle;
            laser.Hide();
            gun.Refill();
            nextShot = 0f;
        }
    }
}
