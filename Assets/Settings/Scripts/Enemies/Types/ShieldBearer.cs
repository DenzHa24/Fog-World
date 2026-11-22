using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// A slow, sturdy grounded chaser holding a shield that turns to face the player and blocks bullets from the front.
    /// It's slow to react (Reaction Time) and to swing the shield round (Flip Speed), so getting behind it
    /// (jump over, or recoil past) opens a window for hits. Grappling it pulls it off balance. Hurts by touch.
    /// </summary>
    [RequireComponent(typeof(GroundMotor))]
    public class ShieldBearer : Enemy
    {
        [Header("Shield")]
        [Tooltip("The shield object (needs a Shield and a collider). It is moved to whichever side faces the player.")]
        public Transform shield;
        [Tooltip("How far in front of the bearer's centre the shield is held.")]
        public float shieldDistance = 0.65f;
        [Tooltip("Seconds the player must stay on the other side before the bearer starts turning. The window for hits in the back.")]
        public float reactionTime = 0.6f;
        [Tooltip("How fast the shield flips sides, in full flips per second. Lower = more time to shoot it mid-turn.")]
        [Min(0.01f)] public float flipSpeed = 1.5f;

        GroundMotor motor;
        float side = 1f;           // Where the shield currently is: -1 left .. +1 right.
        float facing = 1f;         // Side the shield is heading for.
        float playerSwitchedAt;    // When the player last crossed to the side the shield isn't facing.
        bool playerBehind;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<GroundMotor>();
            if (shield == null)
            {
                var found = GetComponentInChildren<Shield>();
                if (found != null) shield = found.transform;
            }
        }

        protected override void Tick(float dt)
        {
            if (IsAwake) motor.MoveToward(PlayerPosition, dt, 0.1f);
            else motor.Stop(dt);

            if (shield == null) return;
            UpdateFacing();
            // The shield travels the full width (from -1 to +1 = 2) Flip Speed times per second.
            side = Mathf.MoveTowards(side, facing, 2f * flipSpeed * dt);
            shield.localPosition = new Vector3(side * shieldDistance, shield.localPosition.y, 0f);
        }

        /// <summary>Turns toward the player only after they've stayed behind it for Reaction Time.</summary>
        void UpdateFacing()
        {
            if (!IsAwake) return;
            float playerSide = Mathf.Sign(PlayerPosition.x - Position.x);
            if (Mathf.Approximately(playerSide, facing))
            {
                playerBehind = false;
                return;
            }
            if (!playerBehind)
            {
                playerBehind = true;
                playerSwitchedAt = Time.time;
            }
            if (Time.time - playerSwitchedAt >= reactionTime)
            {
                facing = playerSide;
                playerBehind = false;
            }
        }

        protected override void OnReset()
        {
            side = facing = 1f;
            playerBehind = false;
        }
    }
}
