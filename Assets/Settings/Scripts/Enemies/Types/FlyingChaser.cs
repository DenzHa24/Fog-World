using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Flies at the player around walls (pathfinding) and hurts by touch. Drifts back home while idle.
    /// </summary>
    [RequireComponent(typeof(FlyingMotor))]
    public class FlyingChaser : Enemy
    {
        FlyingMotor motor;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<FlyingMotor>();
        }

        protected override void Tick(float dt)
        {
            if (IsAwake) motor.FlyToward(PlayerPosition, dt);
            else motor.FlyToward(HomePosition, dt);
        }

        protected override void OnResumed() => motor.Invalidate();
    }
}
