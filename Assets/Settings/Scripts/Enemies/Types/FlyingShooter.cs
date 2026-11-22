using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Flies into range of the player (around walls) and shoots, keeping about Preferred Distance away.
    /// When it can't see the player it flies toward them until it can. Reloads in the air.
    /// </summary>
    [RequireComponent(typeof(FlyingMotor), typeof(EnemyGun))]
    public class FlyingShooter : Enemy
    {
        [Header("Shooter")]
        [Tooltip("Distance it tries to keep from the player.")]
        public float preferredDistance = 6f;
        [Tooltip("How far off Preferred Distance it's happy to hover.")]
        public float distanceTolerance = 1.5f;

        FlyingMotor motor;
        EnemyGun gun;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<FlyingMotor>();
            gun = GetComponent<EnemyGun>();
        }

        protected override void Tick(float dt)
        {
            if (!IsAwake)
            {
                motor.FlyToward(HomePosition, dt);
                gun.CancelAttack();
                return;
            }

            float distance = DistanceToPlayer;
            if (!CanSeePlayer) motor.FlyToward(PlayerPosition, dt);
            else if (distance < preferredDistance - distanceTolerance) motor.FleeFrom(PlayerPosition, dt);
            else if (distance > preferredDistance + distanceTolerance) motor.FlyToward(PlayerPosition, dt, preferredDistance);
            else motor.Hover(dt);

            if (CanSeePlayer && gun.InRange(PlayerPosition)) gun.Attack(PlayerPosition, PlayerVelocity);
            else
            {
                gun.CancelAttack();
                gun.AimAt(DirectionToPlayer);
            }
        }

        protected override void OnResumed() => motor.Invalidate();
        protected override void OnReset() => gun.Refill();
    }
}
