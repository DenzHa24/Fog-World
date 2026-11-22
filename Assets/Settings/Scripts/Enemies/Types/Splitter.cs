using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// A heavy flying chaser that bursts into smaller, lighter enemies when killed (Split Into, usually Splitlings).
    /// The halves join the Splitter's room, so the room only clears once they're dead too. Being light, the halves
    /// can be yanked around with the grappling hook. They're removed when the player respawns (the Splitter resets).
    /// </summary>
    [RequireComponent(typeof(FlyingMotor))]
    public class Splitter : Enemy
    {
        [Header("Split")]
        [Tooltip("Enemy prefab spawned on death.")]
        public Enemy splitInto;
        [Min(0)] public int splitCount = 2;
        [Tooltip("Speed the halves burst outward at.")]
        public float burstSpeed = 6f;

        FlyingMotor motor;
        readonly List<Enemy> spawned = new List<Enemy>();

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

        // Runs before Room hears about the death (Health subscribers run in order and the enemy subscribes first),
        // so the halves are in the room's list before it checks whether everything is dead.
        protected override void OnDeath()
        {
            if (splitInto == null) return;
            Room room = Room.Holding(Health);
            for (int i = 0; i < splitCount; i++)
            {
                // Spread the halves evenly around a circle, starting upward.
                float angle = 90f + 360f * i / Mathf.Max(1, splitCount);
                Vector2 direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                Enemy half = Instantiate(splitInto, Position + direction * 0.3f, Quaternion.identity, transform.parent);
                half.name = $"{splitInto.name} ({name})";
                half.group = group;
                half.resetOnPlayerDeath = false; // The Splitter cleans them up instead.
                if (half.TryGetComponent(out Rigidbody2D body)) body.linearVelocity = direction * burstSpeed;
                half.Stun(0.3f); // Let the burst play out before they steer.
                half.WakeUp();
                if (room != null) room.AddEnemy(half.GetComponent<Health>());
                spawned.Add(half);
            }
        }

        protected override void OnReset() => RemoveHalves();

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (gameObject.scene.isLoaded) RemoveHalves(); // Unloading the scene destroys them anyway.
        }

        void RemoveHalves()
        {
            foreach (var half in spawned)
            {
                if (half == null) continue;
                Room room = Room.Holding(half.GetComponent<Health>());
                if (room != null) room.RemoveEnemy(half.GetComponent<Health>());
                Destroy(half.gameObject);
            }
            spawned.Clear();
        }
    }
}
