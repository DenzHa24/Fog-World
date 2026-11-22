using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Runs at the player, jumping walls and gaps, and hurts by touch. Stands still while idle.
    /// Simple following, not full pathfinding: it can be led into dead ends.
    /// </summary>
    [RequireComponent(typeof(GroundMotor))]
    public class GroundChaser : Enemy
    {
        GroundMotor motor;

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<GroundMotor>();
        }

        protected override void Tick(float dt)
        {
            if (IsAwake) motor.MoveToward(PlayerPosition, dt, 0.1f);
            else motor.Stop(dt);
        }
    }
}
