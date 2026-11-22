using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Stationary gun. Mounted on any surface (floor, wall, ceiling; rotate the object to match) or hovering in
    /// place with a gentle bob. Shoots in any direction at the player within its gun's range, if it can see them.
    /// A mounted turret has no Enemy Type, so the grappling hook treats it as a solid anchor; a hovering one can be
    /// given a type (and weight) to be pulled around.
    /// </summary>
    [RequireComponent(typeof(EnemyGun))]
    public class Turret : Enemy
    {
        public enum Mount { Surface, Hover }

        [Header("Turret")]
        public Mount mount = Mount.Surface;
        [Tooltip("Hover only: how far it bobs up and down, in world units.")]
        public float bobHeight = 0.15f;
        [Tooltip("Hover only: bobs per second.")]
        public float bobSpeed = 0.5f;

        EnemyGun gun;
        Vector2 anchor; // Where it hovers around (moves if the grappling hook drags it).
        float bobOffset;

        protected override void Awake()
        {
            base.Awake();
            gun = GetComponent<EnemyGun>();
            anchor = HomePosition;
        }

        protected override void Tick(float dt)
        {
            if (mount == Mount.Hover && Body != null)
            {
                bobOffset = Mathf.Sin(Time.time * bobSpeed * Mathf.PI * 2f) * bobHeight;
                Body.MovePosition(anchor + Vector2.up * bobOffset);
            }

            if (IsAwake && CanSeePlayer && gun.InRange(PlayerPosition)) gun.Attack(PlayerPosition, PlayerVelocity);
            else gun.CancelAttack();
        }

        // Dragged by the hook: hover where it was left.
        protected override void OnResumed() => anchor = Position - Vector2.up * bobOffset;

        protected override void OnReset()
        {
            anchor = HomePosition;
            gun.Refill();
        }
    }
}
