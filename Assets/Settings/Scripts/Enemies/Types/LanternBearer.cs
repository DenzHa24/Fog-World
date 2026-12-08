using System.Collections.Generic;
using FogWorld.Fog;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// A harmless flyer carrying a lantern (a FogLight child) that keeps the fog around it clear.
    /// While it lives, the area is lit for you AND for your enemies: anything in its light can be seen through fog
    /// even by enemies whose view the fog blocks. Kill it and the light goes out with it.
    /// It drifts around its home and slowly backs away from the player when they come close.
    /// </summary>
    [RequireComponent(typeof(FlyingMotor))]
    public class LanternBearer : Enemy
    {
        static readonly List<LanternBearer> active = new List<LanternBearer>();

        [Header("Lantern")]
        [Tooltip("The light it carries. Empty = a FogLight among its children.")]
        public FogLight lantern;
        [Tooltip("Wanders within this distance of where it started.")]
        public float wanderRadius = 4f;
        [Tooltip("Seconds between picking new wander spots.")]
        public float wanderInterval = 3f;
        [Tooltip("Backs away from the player when closer than this.")]
        public float keepAwayDistance = 6f;
        [Tooltip("Speed it backs away at, as a fraction of the motor's Speed. Low = a slow drift away.")]
        [Range(0.05f, 1f)] public float fleeSpeedScale = 0.3f;

        FlyingMotor motor;
        Vector2 wanderTarget;
        float nextWander;

        /// <summary>True if any living lantern lights up this point.</summary>
        public static bool Lights(Vector2 point)
        {
            // The light's drawn shape (cone, walls, strength), so enemies see exactly what the player sees lit.
            float edge = FogOfWar.Instance != null ? FogOfWar.Instance.ditherEdge : 0f;
            foreach (var bearer in active)
                if (bearer.lantern != null && bearer.lantern.tracked && bearer.lantern.FogAt(point, edge) <= FogBlockThreshold)
                    return true;
            return false;
        }

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<FlyingMotor>();
            if (lantern == null) lantern = GetComponentInChildren<FogLight>();
            wanderTarget = HomePosition;
        }

        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

        protected override void Tick(float dt)
        {
            if (IsAwake && DistanceToPlayer < keepAwayDistance)
            {
                motor.FleeFrom(PlayerPosition, dt, fleeSpeedScale);
                return;
            }

            if (Time.time >= nextWander)
            {
                nextWander = Time.time + wanderInterval;
                wanderTarget = HomePosition + Random.insideUnitCircle * wanderRadius;
            }
            motor.FlyToward(wanderTarget, dt);
        }

        protected override void OnResumed() => motor.Invalidate();

        protected override void OnDrawGizmosSelected()
        {
            base.OnDrawGizmosSelected();
            Gizmos.color = new Color(1f, 0.9f, 0.4f, 0.4f);
            Gizmos.DrawWireSphere(Application.isPlaying ? (Vector3)HomePosition : transform.position, wanderRadius);
        }
    }
}
