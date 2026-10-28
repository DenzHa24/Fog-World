using System;
using System.Collections.Generic;
using FogWorld.Core;
using FogWorld.Player;
using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// Owns the player's guns: aiming, firing projectiles, recoil and reloading.
    /// Reloading progresses while grounded and for a short grace period after leaving the ground
    /// (reload coyote time), then pauses in the air until the player lands.
    /// </summary>
    [RequireComponent(typeof(PlayerController), typeof(PlayerInputReader))]
    public class PlayerWeapons : MonoBehaviour
    {
        public List<WeaponData> startingWeapons = new List<WeaponData>();
        [Tooltip("What bullets can hit (ground and enemies).")]
        public LayerMask hitMask;
        [Tooltip("Rotates to face the aim direction; the gun sprite is its child.")]
        public Transform gunPivot;
        public SpriteRenderer gunRenderer;
        [Tooltip("Distance from the pivot to where bullets spawn.")]
        public float muzzleDistance = 0.75f;
        [Tooltip("Material for bullet trails.")]
        public Material tracerMaterial;

        [Header("Reload")]
        [Tooltip("Seconds reloading keeps progressing after leaving the ground (jumping, falling or recoil) before it pauses.")]
        public float reloadCoyoteTime = 0.15f;

        readonly List<WeaponInstance> weapons = new List<WeaponInstance>();
        PlayerController controller;
        PlayerInputReader input;
        Health ownHealth;

        public IReadOnlyList<WeaponInstance> Weapons => weapons;
        public int CurrentIndex { get; private set; } = -1;
        public WeaponInstance Current => CurrentIndex >= 0 && CurrentIndex < weapons.Count ? weapons[CurrentIndex] : null;
        public Vector2 AimDirection { get; private set; } = Vector2.right;
        /// <summary>Set by the weapon wheel: no shooting or switching while true.</summary>
        public bool InputBlocked { get; set; }
        /// <summary>True while reloads are allowed to progress (grounded or within the reload grace period).</summary>
        public bool CanReload => controller.TimeSinceGrounded <= reloadCoyoteTime;

        /// <summary>Raised when weapons are added or the equipped weapon changes.</summary>
        public event Action Changed;
        public event Action<WeaponInstance> Fired;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            ownHealth = GetComponent<Health>();
            foreach (var data in startingWeapons)
                if (data != null) AddWeapon(data, equip: CurrentIndex < 0);
        }

        void Update()
        {
            AimDirection = input.GetAimDirection(gunPivot.position);
            UpdateGunVisual();

            if (!InputBlocked)
            {
                int hotkey = input.WeaponHotkey;
                if (hotkey >= 0 && hotkey < weapons.Count) Equip(hotkey);
                int cycle = input.CycleWeapon;
                if (cycle != 0 && weapons.Count > 1) Equip((CurrentIndex + cycle + weapons.Count) % weapons.Count);

                var current = Current;
                if (current != null && (current.data.automatic ? input.FireHeld : input.FirePressed))
                    TryFire(current);
            }

            if (CanReload)
                foreach (var w in weapons) w.TickReload(Time.deltaTime);
        }

        public bool HasWeapon(WeaponData data) => weapons.Exists(w => w.data == data);

        public void AddWeapon(WeaponData data, bool equip)
        {
            int index = weapons.FindIndex(w => w.data == data);
            if (index < 0)
            {
                weapons.Add(new WeaponInstance(data));
                index = weapons.Count - 1;
            }
            if (equip) Equip(index);
            else Changed?.Invoke();
        }

        public void Equip(int index)
        {
            if (index < 0 || index >= weapons.Count) return;
            CurrentIndex = index;
            UpdateGunVisual();
            Changed?.Invoke();
        }

        public void RefillAll()
        {
            foreach (var w in weapons) w.Refill();
        }

        void TryFire(WeaponInstance weapon)
        {
            if (!weapon.CanFire) return;
            weapon.ConsumeShot();

            WeaponData d = weapon.data;
            Vector2 aim = AimDirection;
            Vector2 origin = (Vector2)gunPivot.position + aim * muzzleDistance;

            for (int i = 0; i < d.pellets; i++)
            {
                float angle = d.pellets > 1 ? Mathf.Lerp(-d.spreadAngle * 0.5f, d.spreadAngle * 0.5f, (i + 0.5f) / d.pellets) : 0f;
                angle += UnityEngine.Random.Range(-d.spreadJitter, d.spreadJitter);
                Vector2 dir = Quaternion.Euler(0f, 0f, angle) * aim;
                FirePellet(d, origin, dir);
            }

            controller.ApplyRecoil(-aim, d.recoilStrength, d.cancelOpposingVelocity);
            Fired?.Invoke(weapon);
        }

        void FirePellet(WeaponData d, Vector2 origin, Vector2 dir)
        {
            if (d.projectile == null)
            {
                Debug.LogWarning($"[Fog World] {d.displayName} has no Projectile assigned.", d);
                return;
            }
            Projectile.Spawn(d.projectile, origin, dir, hitMask, ownHealth, d.color, tracerMaterial);
        }

        void UpdateGunVisual()
        {
            if (gunPivot == null) return;
            float angle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
            gunPivot.rotation = Quaternion.Euler(0f, 0f, angle);
            // Keep the gun upright when aiming left.
            gunPivot.localScale = new Vector3(1f, AimDirection.x < 0f ? -1f : 1f, 1f);

            if (gunRenderer == null) return;
            var current = Current;
            gunRenderer.enabled = current != null;
            if (current == null) return;
            gunRenderer.color = current.data.color;
            gunRenderer.transform.localScale = new Vector3(current.data.gunSize.x, current.data.gunSize.y, 1f);
            gunRenderer.transform.localPosition = new Vector3(current.data.gunSize.x * 0.5f + 0.15f, 0f, 0f);
        }
    }
}
