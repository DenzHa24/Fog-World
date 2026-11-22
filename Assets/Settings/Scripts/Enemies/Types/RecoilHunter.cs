using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Grounded enemy that moves by gun recoil: it jumps, then fires AWAY from the player on the way up so the kick
    /// launches it at them through the air, then tries to crash into them (contact damage). Like the player, it only reloads on the ground, so after
    /// emptying its gun in the air it has to land before it can launch again. Lighter types fly further.
    /// </summary>
    [RequireComponent(typeof(GroundMotor), typeof(EnemyGun))]
    public class RecoilHunter : Enemy
    {
        [Header("Recoil Hunter")]
        [Tooltip("Minimum seconds between launches.")]
        public float launchInterval = 0.9f;
        [Tooltip("Aims launches this much upward, so they arc over the ground instead of skidding along it.")]
        [Range(0f, 1f)] public float upwardBias = 0.45f;
        [Tooltip("Within this distance it stops launching and just walks into the player.")]
        public float closeRange = 1.5f;
        [Tooltip("Seconds between jumping and firing. It fires on the way up, while flashing red as a warning.")]
        public float jumpToFireDelay = 0.2f;

        // How far ahead to look for something blocking a launch, and how much steeper to launch over it.
        const float BlockCheckDistance = 0.6f;
        const float SteepLaunchBias = 1.5f;
        // If the jump didn't leave the ground (ceiling, landing frame), retry this often, this many times, then fire anyway.
        const float JumpRetryDelay = 0.1f;
        const int MaxJumpRetries = 3;
        static readonly RaycastHit2D[] blockHits = new RaycastHit2D[4];

        GroundMotor motor;
        EnemyGun gun;
        LayerMask blockerMask;
        float nextLaunch;
        float windUpEnds = -1f;
        int jumpRetries;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<GroundMotor>();
            gun = GetComponent<EnemyGun>();
            gun.reloadOnlyWhenGrounded = true;
            gun.IsGrounded = () => motor.IsGrounded;
            blockerMask = LayerMask.GetMask("Ground", "Enemy");
        }

        protected override void Tick(float dt)
        {
            if (!IsAwake)
            {
                gun.ShowWarning = false;
                windUpEnds = -1f;
                if (motor.IsGrounded) motor.Stop(dt);
                return;
            }

            Vector2 toPlayer = PlayerPosition - Position;
            Vector2 launch = (toPlayer.normalized + Vector2.up * upwardBias).normalized;
            // A wall or another enemy right in the way: launch steeply to hop over it instead of into it.
            if (BlockedToward(Mathf.Sign(toPlayer.x))) launch = (launch + Vector2.up * SteepLaunchBias).normalized;
            Vector2 fireDirection = -launch;
            gun.AimAt(fireDirection);

            bool wantsLaunch = toPlayer.magnitude > closeRange && Time.time >= nextLaunch && gun.Instance != null && gun.Instance.CanFire;
            if (windUpEnds >= 0f)
            {
                if (Time.time >= windUpEnds)
                {
                    // Only ever launch from the air: if the jump hasn't left the ground yet, try again briefly.
                    if (motor.IsGrounded && jumpRetries < MaxJumpRetries)
                    {
                        jumpRetries++;
                        motor.Jump();
                        windUpEnds = Time.time + JumpRetryDelay;
                    }
                    else
                    {
                        windUpEnds = -1f;
                        gun.ShowWarning = false;
                        if (gun.Fire(fireDirection, useAmmo: true)) nextLaunch = Time.time + launchInterval;
                    }
                }
            }
            else if (wantsLaunch)
            {
                // Jump first, then fire on the way up, so the recoil carries it through the air instead of along the floor.
                if (motor.IsGrounded) motor.Jump();
                jumpRetries = 0;
                windUpEnds = Time.time + jumpToFireDelay;
                gun.ShowWarning = true;
            }

            // Between launches, walk at the player on the ground; in the air, let the recoil carry it.
            if (motor.IsGrounded) motor.MoveToward(PlayerPosition, dt, 0.1f);
        }

        bool BlockedToward(float side)
        {
            if (MainCollider == null) return false;
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(blockerMask);
            return MainCollider.Cast(new Vector2(side, 0f), filter, blockHits, BlockCheckDistance) > 0;
        }

        protected override void OnReset()
        {
            gun.Refill();
            gun.ShowWarning = false;
            windUpEnds = -1f;
        }
    }
}
