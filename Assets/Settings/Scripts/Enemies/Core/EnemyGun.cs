using System;
using FogWorld.Core;
using FogWorld.Weapons;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// A gun held by an enemy. It uses the same WeaponData as the player's guns, so it fires the same bullets with the
    /// same magazine, cooldown, reload, spread, sound and recoil. Only damage is tuned separately (Damage).
    /// Before each shot the gun flashes red (Telegraph Time) as a warning, then fires at where the target will be
    /// (leading its movement) plus some random spread. Recoil pushes the holder, less the heavier it is.
    /// If the enemy has an AimLaser, a red aiming line is also drawn while telegraphing (turrets).
    /// </summary>
    public class EnemyGun : MonoBehaviour, IGunPreview
    {
        // Small gap between the pivot's end of the gun sprite and the pivot (same look as the player's gun).
        const float GunHoldOffset = 0.15f;
        // Shots of an automatic gun closer together than this count as one burst: only the first is telegraphed.
        const float BurstGap = 0.5f;
        // How fast the warning pulses while telegraphing, in flashes per second.
        const float WarningPulseRate = 12f;

        [Tooltip("Any gun the player can carry.")]
        public WeaponData weapon;
        [Tooltip("Draw the gun sprite. Off = the gun still aims and fires, it just isn't drawn " +
                 "(for enemies whose art already includes their weapon).")]
        public bool showGun = true;
        [Tooltip("Damage per bullet. 0 = the bullet's own damage.")]
        [Min(0)] public int damage = 1;
        [Tooltip("Only shoots at targets within this distance.")]
        [Min(0f)] public float range = 12f;

        [Header("Aim")]
        [Tooltip("Seconds of red warning flash before each shot (or burst).")]
        [Min(0f)] public float telegraphTime = 0.35f;
        [Tooltip("Extra pause after each shot on top of the gun's own cooldown, so enemies don't fire as fast as the player can.")]
        [Min(0f)] public float pauseBetweenShots = 0.4f;
        [Tooltip("How much it leads a moving target. 0 = aims where the target is, 1 = where it will be.")]
        [Range(0f, 1f)] public float leadAccuracy = 0.8f;
        [Tooltip("Random extra angle per shot, in degrees (on top of the gun's own spread).")]
        [Min(0f)] public float aimSpread = 4f;

        [Header("Reload")]
        [Tooltip("Only reload while standing on the ground, like the player. Set by grounded enemies.")]
        public bool reloadOnlyWhenGrounded;

        [Header("Setup")]
        [Tooltip("What bullets hit: ground, the player and enemies (allies are skipped automatically).")]
        public LayerMask hitMask;
        [Tooltip("Rotates to face the aim; the gun sprite is its child.")]
        public Transform pivot;
        public SpriteRenderer gunRenderer;
        [Tooltip("Plain sprite drawn (sized and colored) for weapons without their own Gun Sprite. " +
                 "Filled in automatically from the Gun Renderer.")]
        [SerializeField] Sprite placeholderGunSprite;
        [Tooltip("Red overlay shown while telegraphing. Drawn above the fog so warnings are always visible.")]
        public SpriteRenderer warningRenderer;
        [Tooltip("Distance from the pivot to where bullets spawn.")]
        public float muzzleDistance = 0.8f;
        public Material tracerMaterial;
        public AudioSource audioSource;

        public WeaponInstance Instance { get; private set; }
        public Vector2 AimDirection { get; private set; } = Vector2.right;
        public bool IsTelegraphing => telegraphEndsAt >= 0f;
        /// <summary>Shows the red warning even when not telegraphing (enemies with their own wind-up, like the Echo).</summary>
        public bool ShowWarning { get; set; }
        bool Warning => IsTelegraphing || ShowWarning;
        public Vector2 MuzzlePosition => (Vector2)PivotPosition + AimDirection * muzzleDistance;
        Vector3 PivotPosition => pivot != null ? pivot.position : transform.position;

        /// <summary>Raised after every shot with the aim direction.</summary>
        public event Action<Vector2> Fired;
        /// <summary>Set by the holder for Reload Only When Grounded.</summary>
        public Func<bool> IsGrounded { get; set; }

        Enemy owner;
        Health ownerHealth;
        AimLaser laser;          // Optional: shown while telegraphing.
        bool laserShownByGun;
        float telegraphEndsAt = -1f;
        float nextShotAllowed;
        float lastShotTime = float.NegativeInfinity;

        void Awake()
        {
            owner = GetComponentInParent<Enemy>();
            ownerHealth = GetComponentInParent<Health>();
            laser = GetComponentInParent<AimLaser>();
            if (audioSource == null) audioSource = GetComponentInParent<AudioSource>();
            if (placeholderGunSprite == null && gunRenderer != null) placeholderGunSprite = gunRenderer.sprite;
            SetWeapon(weapon);
            if (warningRenderer != null) warningRenderer.enabled = false;
        }

        void OnValidate() => WeaponData.ScheduleGunPreview(this);

        /// <summary>Edit mode: shows this gun's weapon.</summary>
        public void RefreshGunPreview()
        {
            if (gunRenderer == null) return;
            // Remember the plain sprite before it's ever swapped for art.
            if (placeholderGunSprite == null && (weapon == null || gunRenderer.sprite != weapon.gunSprite))
                placeholderGunSprite = gunRenderer.sprite;
            gunRenderer.enabled = weapon != null && showGun;
            if (weapon == null) return;
            gunRenderer.color = weapon.GunTint;
            weapon.ApplyGunVisual(gunRenderer, placeholderGunSprite, GunHoldOffset);
        }

        /// <summary>Swaps the gun (fully loaded).</summary>
        public void SetWeapon(WeaponData data)
        {
            weapon = data;
            Instance = data != null ? new WeaponInstance(data) : null;
            UpdateGunVisual();
        }

        void Update()
        {
            if (Instance != null && (!reloadOnlyWhenGrounded || IsGrounded == null || IsGrounded()))
                if (Instance.TickReload(Time.deltaTime)) PlaySound(Instance.data.reloadSound);

            if (warningRenderer != null)
                warningRenderer.enabled = Warning && Mathf.Repeat(Time.time * WarningPulseRate, 1f) < 0.6f;

            // Aim laser (if the enemy has one) while preparing a shot. Only hide it if we drew it,
            // so enemies that drive the laser themselves (the Fog Sniper) aren't overridden.
            if (laser != null)
            {
                if (IsTelegraphing)
                {
                    laser.Show(MuzzlePosition, AimDirection, range);
                    laserShownByGun = true;
                }
                else if (laserShownByGun)
                {
                    laser.Hide();
                    laserShownByGun = false;
                }
            }
            if (gunRenderer != null && weapon != null) gunRenderer.color = Warning ? Color.red : weapon.GunTint;
        }

        /// <summary>Points the gun (visual only).</summary>
        public void AimAt(Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.0001f) return;
            AimDirection = direction.normalized;
            UpdateGunVisual();
        }

        public bool InRange(Vector2 point) => Vector2.Distance(PivotPosition, point) <= range;

        /// <summary>
        /// Call every step while the enemy wants to shoot the target. Aims, telegraphs, then fires when ready.
        /// Returns true on the step a shot is fired.
        /// </summary>
        public bool Attack(Vector2 targetPosition, Vector2 targetVelocity)
        {
            if (Instance == null) return false;
            Vector2 aim = AimFor(targetPosition, targetVelocity);
            AimAt(aim);

            if (!IsTelegraphing)
            {
                if (!Instance.CanFire || Time.time < nextShotAllowed) return false;
                // Mid-burst automatic fire isn't re-telegraphed.
                bool inBurst = weapon.automatic && Time.time - lastShotTime <= BurstGap;
                if (inBurst || telegraphTime <= 0f) return FireWithSpread(aim);
                telegraphEndsAt = Time.time + telegraphTime;
                return false;
            }

            if (Time.time < telegraphEndsAt) return false;
            telegraphEndsAt = -1f;
            return Instance.CanFire && FireWithSpread(aim);
        }

        /// <summary>Stops a shot being prepared (target lost).</summary>
        public void CancelAttack() => telegraphEndsAt = -1f;

        bool FireWithSpread(Vector2 aim)
        {
            float jitter = UnityEngine.Random.Range(-aimSpread, aimSpread);
            bool fired = Fire(Quaternion.Euler(0f, 0f, jitter) * aim, useAmmo: true);
            if (fired && !weapon.automatic) nextShotAllowed = Time.time + pauseBetweenShots;
            if (fired && weapon.automatic && Instance.Ammo == 0) nextShotAllowed = Time.time + pauseBetweenShots;
            return fired;
        }

        /// <summary>
        /// Fires right now in <paramref name="direction"/>, skipping the warning. With useAmmo the gun must be ready
        /// (ammo and cooldown) and uses a round; without, it fires regardless (an Echo copying the player's shot).
        /// </summary>
        public bool Fire(Vector2 direction, bool useAmmo)
        {
            if (Instance == null || direction.sqrMagnitude < 0.0001f) return false;
            if (useAmmo)
            {
                if (!Instance.CanFire) return false;
                Instance.ConsumeShot();
            }

            WeaponData stats = Instance.data;
            AimAt(direction);
            Vector2 aim = AimDirection;
            Vector2 muzzle = MuzzlePosition;
            PlaySound(stats.fireSound);

            if (stats.projectile != null)
            {
                for (int i = 0; i < stats.pellets; i++)
                {
                    float angle = stats.PelletAngle(i) + UnityEngine.Random.Range(-stats.spreadJitter, stats.spreadJitter);
                    Vector2 pelletDirection = Quaternion.Euler(0f, 0f, angle) * aim;
                    Projectile.Spawn(stats.projectile, muzzle, pelletDirection, hitMask, ownerHealth, stats.color,
                                     tracerMaterial, owner != null ? owner.group : null, damage);
                }
            }
            else Debug.LogWarning($"[Fog World] {stats.displayName} has no Projectile assigned.", stats);

            // Recoil pushes the holder opposite to the shot, divided by its weight.
            if (owner != null) owner.ApplyImpulse(-aim * stats.recoilStrength);
            lastShotTime = Time.time;
            Fired?.Invoke(aim);
            return true;
        }

        /// <summary>Full magazine, nothing being prepared (used on reset).</summary>
        public void Refill()
        {
            Instance?.Refill();
            telegraphEndsAt = -1f;
            nextShotAllowed = 0f;
        }

        /// <summary>Direction to shoot to hit a target moving at constant velocity, blended by Lead Accuracy.</summary>
        Vector2 AimFor(Vector2 targetPosition, Vector2 targetVelocity)
        {
            Vector2 from = MuzzleOrigin(targetPosition);
            float speed = weapon != null && weapon.projectile != null ? weapon.projectile.speed : 0f;
            Vector2 direct = (targetPosition - from).normalized;
            if (leadAccuracy <= 0f || speed <= 0f) return direct;
            Vector2 led = LeadDirection(from, targetPosition, targetVelocity, speed);
            return Vector2.Lerp(direct, led, leadAccuracy).normalized;
        }

        // Bullets leave from the muzzle, which itself depends on the aim; the pivot's muzzle toward the target is close enough.
        Vector2 MuzzleOrigin(Vector2 target) => (Vector2)PivotPosition + ((Vector2)target - (Vector2)PivotPosition).normalized * muzzleDistance;

        /// <summary>
        /// Unit direction to fire a bullet of <paramref name="bulletSpeed"/> from <paramref name="from"/> so it meets a
        /// target moving in a straight line. Falls back to aiming straight at the target when it can't be caught.
        /// </summary>
        public static Vector2 LeadDirection(Vector2 from, Vector2 target, Vector2 targetVelocity, float bulletSpeed)
        {
            Vector2 toTarget = target - from;
            // Solve |toTarget + v t| = s t for the time t the bullet meets the target:
            // (v.v - s^2) t^2 + 2 (toTarget.v) t + toTarget.toTarget = 0.
            float a = Vector2.Dot(targetVelocity, targetVelocity) - bulletSpeed * bulletSpeed;
            float b = 2f * Vector2.Dot(toTarget, targetVelocity);
            float c = Vector2.Dot(toTarget, toTarget);
            float t;
            if (Mathf.Abs(a) < 0.0001f)
                t = Mathf.Abs(b) > 0.0001f ? -c / b : 0f; // Equal speeds: the equation is linear.
            else
            {
                float discriminant = b * b - 4f * a * c;
                if (discriminant < 0f) return toTarget.normalized;
                float root = Mathf.Sqrt(discriminant);
                float t1 = (-b - root) / (2f * a), t2 = (-b + root) / (2f * a);
                t = t1 > 0f && t2 > 0f ? Mathf.Min(t1, t2) : Mathf.Max(t1, t2);
            }
            if (t <= 0f) return toTarget.normalized;
            return (toTarget + targetVelocity * t).normalized;
        }

        void PlaySound(AudioClip clip)
        {
            if (clip != null && audioSource != null) audioSource.PlayOneShot(clip);
        }

        void UpdateGunVisual()
        {
            if (pivot != null)
            {
                float angle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
                pivot.rotation = Quaternion.Euler(0f, 0f, angle);
                // Undo any parent flip, then keep the gun upright when aiming left.
                Vector3 parentScale = pivot.parent != null ? pivot.parent.lossyScale : Vector3.one;
                pivot.localScale = new Vector3(1f / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
                    (AimDirection.x < 0f ? -1f : 1f) / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)), 1f);
            }
            if (gunRenderer == null) return;
            gunRenderer.enabled = weapon != null && showGun;
            if (weapon == null) return;
            weapon.ApplyGunVisual(gunRenderer, placeholderGunSprite, GunHoldOffset);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.4f);
            Gizmos.DrawWireSphere(PivotPosition, range);
        }
    }
}
