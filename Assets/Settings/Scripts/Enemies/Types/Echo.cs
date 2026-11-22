using System.Collections.Generic;
using FogWorld.Weapons;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Repeats your shots back at you. Every time the player fires while the Echo is awake, it flashes red and,
    /// Echo Delay seconds later, fires the same gun (same bullets, pellets and spread) at the player.
    /// It has no gun of its own: stop shooting and it's harmless. Hovers at a distance, flying around walls.
    /// </summary>
    [RequireComponent(typeof(FlyingMotor), typeof(EnemyGun))]
    public class Echo : Enemy
    {
        [Header("Echo")]
        [Tooltip("Seconds between your shot and its copy.")]
        public float echoDelay = 1f;
        [Tooltip("Distance it tries to keep from the player.")]
        public float preferredDistance = 7f;
        [Tooltip("Most shots it remembers at once (a fast automatic gun would otherwise flood it).")]
        [Min(1)] public int maxQueuedShots = 6;

        FlyingMotor motor;
        EnemyGun gun;
        PlayerWeapons listened;
        readonly Queue<(WeaponData weapon, float fireAt)> queue = new Queue<(WeaponData, float)>();

        protected override void Awake()
        {
            base.Awake();
            motor = GetComponent<FlyingMotor>();
            gun = GetComponent<EnemyGun>();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (listened != null) listened.Fired -= OnPlayerFired;
        }

        protected override void Tick(float dt)
        {
            Listen();

            if (!IsAwake)
            {
                motor.FlyToward(HomePosition, dt);
                return;
            }

            float distance = DistanceToPlayer;
            if (!CanSeePlayer) motor.FlyToward(PlayerPosition, dt);
            else if (distance < preferredDistance - 1.5f) motor.FleeFrom(PlayerPosition, dt);
            else if (distance > preferredDistance + 1.5f) motor.FlyToward(PlayerPosition, dt, preferredDistance);
            else motor.Hover(dt);

            gun.AimAt(DirectionToPlayer);
            gun.ShowWarning = queue.Count > 0;
            while (queue.Count > 0 && Time.time >= queue.Peek().fireAt)
            {
                var shot = queue.Dequeue();
                if (gun.weapon != shot.weapon) gun.SetWeapon(shot.weapon);
                float speed = shot.weapon.projectile != null ? shot.weapon.projectile.speed : 0f;
                Vector2 aim = speed > 0f
                    ? EnemyGun.LeadDirection(gun.MuzzlePosition, PlayerPosition, PlayerVelocity * gun.leadAccuracy, speed)
                    : DirectionToPlayer;
                if (CanSeePlayer) gun.Fire(aim, useAmmo: false);
            }
        }

        void Listen()
        {
            if (listened != null || Player == null) return;
            listened = Player.GetComponent<PlayerWeapons>();
            if (listened != null) listened.Fired += OnPlayerFired;
        }

        void OnPlayerFired(WeaponInstance weapon)
        {
            if (!isActiveAndEnabled || !IsAwake || weapon?.data == null || queue.Count >= maxQueuedShots) return;
            queue.Enqueue((weapon.data, Time.time + echoDelay));
        }

        protected override void OnGiveUp() => queue.Clear();

        protected override void OnReset()
        {
            queue.Clear();
            gun.ShowWarning = false;
        }

        protected override void OnResumed() => motor.Invalidate();
    }
}
