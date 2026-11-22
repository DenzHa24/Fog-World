using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Walks into range of the player and shoots, keeping about Preferred Distance away (backing off if too close,
    /// never off a ledge). Reloads only while on the ground, like the player.
    /// </summary>
    [RequireComponent(typeof(GroundMotor), typeof(EnemyGun))]
    public class GroundShooter : Enemy
    {
        [Header("Shooter")]
        [Tooltip("Distance it tries to keep from the player.")]
        public float preferredDistance = 6f;
        [Tooltip("How far off Preferred Distance it's happy to stand still.")]
        public float distanceTolerance = 1.5f;

        GroundMotor motor;
        EnemyGun gun;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<GroundMotor>();
            gun = GetComponent<EnemyGun>();
            gun.reloadOnlyWhenGrounded = true;
            gun.IsGrounded = () => motor.IsGrounded;
        }

        protected override void Tick(float dt)
        {
            if (!IsAwake)
            {
                motor.Stop(dt);
                gun.CancelAttack();
                return;
            }

            float distance = DistanceToPlayer;
            if (!CanSeePlayer || distance > preferredDistance + distanceTolerance) motor.MoveToward(PlayerPosition, dt);
            else if (distance < preferredDistance - distanceTolerance) motor.MoveAwayFrom(PlayerPosition, dt);
            else motor.Stop(dt);

            if (CanSeePlayer && gun.InRange(PlayerPosition)) gun.Attack(PlayerPosition, PlayerVelocity);
            else
            {
                gun.CancelAttack();
                gun.AimAt(DirectionToPlayer);
            }
        }

        protected override void OnReset() => gun.Refill();
    }
}
