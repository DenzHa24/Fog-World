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
    public class PlayerWeapons : MonoBehaviour, IGunPreview
    {
        // Small gap between the back end of the gun sprite and the pivot (player's center).
        const float GunHoldOffset = 0.15f;

        public List<WeaponData> startingWeapons = new List<WeaponData>();
        [Tooltip("What bullets can hit (ground and enemies).")]
        public LayerMask hitMask;
        [Tooltip("Rotates to face the aim direction; the gun sprite is its child.")]
        public Transform gunPivot;
        public SpriteRenderer gunRenderer;
        [Tooltip("Plain sprite drawn (sized and colored) for guns without their own Gun Sprite. " +
                 "Filled in automatically from the Gun Renderer.")]
        [SerializeField] Sprite placeholderGunSprite;
        [Tooltip("Distance from the pivot to where bullets spawn.")]
        public float muzzleDistance = 0.75f;
        [Tooltip("Material for bullet trails.")]
        public Material tracerMaterial;

        [Header("Firing")]
        [Tooltip("Seconds a click is remembered if the gun can't fire yet (cooldown, or waiting on a shell). " +
                 "The shot goes off the moment it's ready, so clicking slightly early isn't ignored. 0 = no buffer.")]
        public float fireBufferTime = 0.15f;

        [Header("Reload")]
        [Tooltip("Seconds reloading keeps progressing after leaving the ground (jumping, falling or recoil) before it pauses.")]
        public float reloadCoyoteTime = 0.15f;

        [Header("Audio")]
        [SerializeField] AudioSource audioSource;

        readonly List<WeaponInstance> weapons = new List<WeaponInstance>();
        PlayerController controller;
        PlayerInputReader input;
        Health ownHealth; // Passed to bullets so the player can't shoot themselves.
        GrapplingHook grapplingHook; // Takes over firing while a grappling hook is equipped.

        // Fire buffer, same idea as the jump buffer in PlayerController: remember WHEN fire was pressed,
        // and treat it as still pressed for fireBufferTime seconds. Cleared once a shot actually fires.
        float lastFirePressedTime = float.NegativeInfinity;

        public IReadOnlyList<WeaponInstance> Weapons => weapons;
        /// <summary>Index into Weapons of the equipped gun, or -1 if none.</summary>
        public int CurrentIndex { get; private set; } = -1;
        public WeaponInstance Current => CurrentIndex >= 0 && CurrentIndex < weapons.Count ? weapons[CurrentIndex] : null;
        public Vector2 AimDirection { get; private set; } = Vector2.right;
        /// <summary>Where shots (and the grappling hook) leave the gun.</summary>
        public Vector2 MuzzlePosition => (Vector2)gunPivot.position + AimDirection * muzzleDistance;
        /// <summary>Set by the weapon wheel: no shooting or switching while true.</summary>
        public bool InputBlocked { get; set; }
        /// <summary>True while reloads are allowed to progress (grounded or within the reload grace period).</summary>
        public bool CanReload => controller.TimeSinceGrounded <= reloadCoyoteTime;

        /// <summary>Raised when weapons are added or the equipped weapon changes.</summary>
        public event Action Changed;
        public event Action<WeaponInstance> Fired;

        /// <summary>The plain sprite drawn for guns with no Gun Sprite (and reused for the grapple head and tutorial shadow).</summary>
        public Sprite PlaceholderGunSprite =>
            placeholderGunSprite != null ? placeholderGunSprite : gunRenderer != null ? gunRenderer.sprite : null;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            ownHealth = GetComponent<Health>();
            if (placeholderGunSprite == null && gunRenderer != null) placeholderGunSprite = gunRenderer.sprite;
            grapplingHook = GetComponent<GrapplingHook>();
            // Added on demand so a grappling hook weapon works on any player, even one set up before the hook existed.
            if (grapplingHook == null) grapplingHook = gameObject.AddComponent<GrapplingHook>();

            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;

            // Give every starting weapon; the first valid one is equipped.
            foreach (var weaponData in startingWeapons)
                if (weaponData != null) AddWeapon(weaponData, equip: CurrentIndex < 0);
        }

        void Update()
        {
            AimDirection = input.GetAimDirection(gunPivot.position);
            UpdateGunVisual();

            if (!InputBlocked)
            {
                // Switching: number keys pick a slot directly; cycle input (scroll / shoulders) wraps around.
                int hotkeySlot = input.WeaponHotkey;
                if (hotkeySlot >= 0 && hotkeySlot < weapons.Count) Equip(hotkeySlot);
                int cycleDirection = input.CycleWeapon;
                if (cycleDirection != 0 && weapons.Count > 1) Equip((CurrentIndex + cycleDirection + weapons.Count) % weapons.Count);

                // Firing: automatic guns fire while held; others fire once per press, with the press buffered
                // so a click during the cooldown fires as soon as the gun is ready instead of being lost.
                if (input.FirePressed) lastFirePressedTime = Time.time;

                var current = Current;
                if (current != null)
                {
                    bool fireBuffered = Time.time - lastFirePressedTime <= fireBufferTime;
                    if (current.data is GrapplingHookData hookData)
                    {
                        // The hook is held rather than clicked: it handles press, hold and release itself.
                        if (grapplingHook.Tick(hookData, fireBuffered, input.FireHeld))
                            lastFirePressedTime = float.NegativeInfinity;
                    }
                    else
                    {
                        if (input.FirePressed && current.Ammo <= 0)
                            PlayWeaponSound(current.data.emptySound);

                        bool triggerPulled = current.data.automatic ? input.FireHeld : fireBuffered;
                        if (triggerPulled && TryFire(current))
                            lastFirePressedTime = float.NegativeInfinity; // One click = one shot.
                    }
                }
            }
            else
            {
                // Don't let a click made while the weapon wheel is open fire the moment it closes.
                lastFirePressedTime = float.NegativeInfinity;
                // Letting go of fire still lets go of the hook.
                if (!input.FireHeld) grapplingHook.Release();
            }

            // Every owned gun reloads, not just the equipped one.
            if (CanReload)
            {
                foreach (var weapon in weapons)
                {
                    if (weapon.TickReload(Time.deltaTime) && weapon == Current)
                        PlayWeaponSound(weapon.data.reloadSound);
                }
            }
        }

        /// <summary>Adds the weapon if it isn't owned yet. Picking up a gun you already have just (optionally) equips it.</summary>
        public void AddWeapon(WeaponData data, bool equip)
        {
            int index = weapons.FindIndex(w => w.data == data);
            if (index < 0)
            {
                weapons.Add(new WeaponInstance(data));
                index = weapons.Count - 1;
            }
            if (equip) Equip(index);
            else Changed?.Invoke(); // Equip raises Changed itself.
        }

        public void Equip(int index)
        {
            if (index < 0 || index >= weapons.Count) return;
            CurrentIndex = index;
            // Switching away from the hook lets go of it.
            if (!(Current?.data is GrapplingHookData)) grapplingHook.Release();
            UpdateGunVisual();
            Changed?.Invoke();
        }

        /// <summary>
        /// Replaces the owned guns with <paramref name="owned"/> (fresh, full ammo) and equips <paramref name="equipIndex"/>.
        /// Only for ShadowRecorder's room reset, so a retake doesn't start with guns picked up on the failed attempt.
        /// </summary>
        public void SetLoadoutForRecording(IReadOnlyList<WeaponData> owned, int equipIndex)
        {
            weapons.Clear();
            foreach (var data in owned)
                if (data != null) weapons.Add(new WeaponInstance(data));
            CurrentIndex = -1;
            if (equipIndex >= 0 && equipIndex < weapons.Count) Equip(equipIndex);
            else { UpdateGunVisual(); Changed?.Invoke(); }
        }

        public void RefillAll()
        {
            foreach (var weapon in weapons) weapon.Refill();
        }

        /// <returns>True if a shot was actually fired.</returns>
        bool TryFire(WeaponInstance weapon)
        {
            if (!weapon.CanFire) return false; // Empty or still on cooldown.
            weapon.ConsumeShot();

            WeaponData stats = weapon.data;
            PlayWeaponSound(stats.fireSound);
            Vector2 aim = AimDirection;
            Vector2 muzzlePosition = MuzzlePosition;

            for (int i = 0; i < stats.pellets; i++)
            {
                float angle = stats.PelletAngle(i) + UnityEngine.Random.Range(-stats.spreadJitter, stats.spreadJitter);
                Vector2 pelletDirection = Quaternion.Euler(0f, 0f, angle) * aim;
                FirePellet(stats, muzzlePosition, pelletDirection);
            }

            // Recoil pushes the player opposite to where they aimed.
            controller.ApplyRecoil(-aim, stats.recoilStrength, stats.cancelOpposingVelocity);
            Fired?.Invoke(weapon);
            return true;
        }

        void PlayWeaponSound(AudioClip clip)
        {
            if (clip != null && audioSource != null)
                audioSource.PlayOneShot(clip);
        }

        void FirePellet(WeaponData stats, Vector2 origin, Vector2 direction)
        {
            if (stats.projectile == null)
            {
                Debug.LogWarning($"[Fog World] {stats.displayName} has no Projectile assigned.", stats);
                return;
            }
            Projectile.Spawn(stats.projectile, origin, direction, hitMask, ownHealth, stats.color, tracerMaterial);
        }

        void OnValidate() => WeaponData.ScheduleGunPreview(this);

        /// <summary>Edit mode: shows the first starting weapon in the player's hand.</summary>
        public void RefreshGunPreview()
        {
            if (gunRenderer == null) return;
            WeaponData preview = startingWeapons.Find(w => w != null);
            // Remember the plain sprite before it's ever swapped for art.
            if (placeholderGunSprite == null && (preview == null || gunRenderer.sprite != preview.gunSprite))
                placeholderGunSprite = gunRenderer.sprite;
            if (preview == null) return;
            gunRenderer.color = preview.GunTint;
            preview.ApplyGunVisual(gunRenderer, PlaceholderGunSprite, GunHoldOffset);
        }

        /// <summary>Points the gun at the aim direction and shows the equipped weapon's sprite (or the sized, colored placeholder).</summary>
        void UpdateGunVisual()
        {
            if (gunPivot == null) return;
            float aimAngle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
            gunPivot.rotation = Quaternion.Euler(0f, 0f, aimAngle);
            // Keep the gun upright when aiming left.
            gunPivot.localScale = new Vector3(1f, AimDirection.x < 0f ? -1f : 1f, 1f);

            if (gunRenderer == null) return;
            var current = Current;
            gunRenderer.enabled = current != null; // Hide the gun when nothing is equipped.
            if (current == null) return;
            gunRenderer.color = current.data.GunTint;
            current.data.ApplyGunVisual(gunRenderer, PlaceholderGunSprite, GunHoldOffset);
        }
    }
}
