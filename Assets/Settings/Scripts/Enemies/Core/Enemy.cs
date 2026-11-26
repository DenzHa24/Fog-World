using FogWorld.Core;
using FogWorld.Fog;
using FogWorld.Player;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Base class for every enemy. Handles what all of them share:
    /// - Waking up when the player comes within Wake Radius (and can be seen), giving up beyond Give Up Radius.
    /// - Sight: walls always block it; fog blocks it too if Fog Blocks View is ticked (lanterns cancel that).
    /// - Pausing the AI while stunned by a hit or hooked by the grappling hook, then resuming (subclasses replan).
    /// - Optional contact damage, weight-scaled recoil/impulses, death and resetting when the player respawns.
    /// Subclasses only write their behaviour in Tick, which runs every physics step while not paused.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public abstract class Enemy : MonoBehaviour
    {
        // How often sight lines are re-checked, in seconds (raycasts and fog samples aren't free).
        const float SightCheckInterval = 0.1f;
        // Spacing of fog samples along a sight line, in world units.
        const float FogSampleSpacing = 0.5f;
        // Fog thicker than this at any sample point hides the player.
        protected const float FogBlockThreshold = 0.5f;
        // Weight used when the enemy has no type (or a zero weight), so impulses never divide by zero.
        const float MinWeight = 0.1f;

        [Tooltip("Allies share a group: their bullets pass through each other. Empty = no allies.")]
        public EnemyGroup group;

        [Header("Awareness")]
        [Tooltip("Wakes up when the player is within this distance and can be seen.")]
        [Min(0f)] public float wakeRadius = 10f;
        [Tooltip("Gives up and goes back to idling once the player is further than this.")]
        [Min(0f)] public float giveUpRadius = 16f;
        [Tooltip("Fog between this enemy and the player hides the player (walls always do).")]
        public bool fogBlocksView;
        [Tooltip("What blocks sight lines. Usually just Ground.")]
        public LayerMask sightBlockers;

        [Header("Contact Damage")]
        [Tooltip("Hurts the player on touch.")]
        public bool contactDamage = true;
        [Min(0)] public int contactDamageAmount = 1;

        [Header("Getting Hit")]
        [Tooltip("Seconds the AI pauses after taking damage, letting knockback play out.")]
        [Min(0f)] public float stunTime = 0.2f;

        [Header("Reset")]
        [Tooltip("Return to the starting position with full health when the player dies. Dead enemies come back too, unless their room was cleared.")]
        public bool resetOnPlayerDeath = true;

        // ------------------------------------------------------------------ State shared with subclasses

        protected Health Health { get; private set; }
        /// <summary>Null for enemies that don't move (target dummies).</summary>
        protected Rigidbody2D Body { get; private set; }
        protected Grappleable Grapple { get; private set; }
        protected Collider2D MainCollider { get; private set; }

        /// <summary>True while chasing / attacking. Enemies that ignore the player are always awake.</summary>
        public bool IsAwake { get; private set; }
        public bool CanSeePlayer { get; private set; }
        public bool IsStunned => Time.time < stunnedUntil;
        public bool IsHooked => Grapple != null && Grapple.IsHooked;
        public bool IsPaused => IsStunned || IsHooked;
        /// <summary>Weight from the Enemy Type (via Grappleable). Scales how much recoil and pushes move this enemy.</summary>
        public float Weight => Grapple != null && Grapple.type != null ? Mathf.Max(MinWeight, Grapple.type.weight) : 1f;

        /// <summary>Where the enemy started, for resets and returning home.</summary>
        protected Vector2 HomePosition { get; private set; }
        protected Vector2 Position => Body != null ? Body.position : (Vector2)transform.position;

        /// <summary>The player, or null if there isn't one in the loaded scenes.</summary>
        protected static PlayerLife Player { get; private set; }
        protected static Vector2 PlayerPosition => Player != null ? (Vector2)Player.transform.position : Vector2.zero;
        protected static Vector2 PlayerVelocity => playerBody != null ? playerBody.linearVelocity : Vector2.zero;
        protected float DistanceToPlayer => Player != null ? Vector2.Distance(Position, PlayerPosition) : float.PositiveInfinity;
        protected Vector2 DirectionToPlayer => Player != null ? (PlayerPosition - Position).normalized : Vector2.right;

        /// <summary>False for enemies that ignore the player completely (path walkers, dummies): always awake.</summary>
        protected virtual bool ReactsToPlayer => true;

        static Rigidbody2D playerBody;

        float stunnedUntil = float.NegativeInfinity;
        float nextSightCheck;
        bool wasPaused;
        Quaternion homeRotation;

        // ------------------------------------------------------------------ Lifecycle

        protected virtual void Awake()
        {
            Health = GetComponent<Health>();
            Body = GetComponent<Rigidbody2D>();
            Grapple = GetComponent<Grappleable>();
            MainCollider = GetComponent<Collider2D>();
            HomePosition = transform.position;
            homeRotation = transform.rotation;
            if (sightBlockers == 0) sightBlockers = LayerMask.GetMask("Ground");

            Health.Damaged += OnDamagedInternal;
            Health.Died += OnDiedInternal;
            // Subscribed for the enemy's whole life (not just while active), so dead, switched-off enemies still reset.
            PlayerLife.Respawned += OnPlayerRespawned;
        }

        protected virtual void OnDestroy()
        {
            if (Health != null)
            {
                Health.Damaged -= OnDamagedInternal;
                Health.Died -= OnDiedInternal;
            }
            PlayerLife.Respawned -= OnPlayerRespawned;
        }

        protected virtual void FixedUpdate()
        {
            if (Health.IsDead) return;
            FindPlayer();
            UpdateAwareness();

            if (IsPaused)
            {
                wasPaused = true;
                return; // Let knockback / the rope move us; no steering.
            }
            if (wasPaused)
            {
                wasPaused = false;
                OnResumed();
            }
            Tick(Time.fixedDeltaTime);
        }

        /// <summary>The enemy's behaviour, run every physics step while alive and not stunned or hooked.</summary>
        protected abstract void Tick(float dt);

        /// <summary>Called on the first step after a stun or grapple ends. Replan paths here.</summary>
        protected virtual void OnResumed() { }
        protected virtual void OnWake() { }
        protected virtual void OnGiveUp() { }
        /// <summary>Called when the player respawns, after position, velocity and health are restored.</summary>
        protected virtual void OnReset() { }
        /// <summary>Called on death, just before the enemy switches itself off.</summary>
        protected virtual void OnDeath() { }
        protected virtual void OnDamaged(int amount, Vector2 source) { }

        // ------------------------------------------------------------------ Awareness

        static void FindPlayer()
        {
            if (Player != null) return;
            Player = FindAnyObjectByType<PlayerLife>();
            playerBody = Player != null ? Player.GetComponent<Rigidbody2D>() : null;
        }

        void UpdateAwareness()
        {
            if (!ReactsToPlayer)
            {
                IsAwake = true;
                return;
            }

            if (Time.time >= nextSightCheck)
            {
                nextSightCheck = Time.time + SightCheckInterval;
                CanSeePlayer = Player != null && CanSee(PlayerPosition);
            }

            float distance = DistanceToPlayer;
            if (!IsAwake && distance <= wakeRadius && CanSeePlayer)
            {
                IsAwake = true;
                OnWake();
            }
            else if (IsAwake && distance > giveUpRadius)
            {
                IsAwake = false;
                OnGiveUp();
            }
        }

        /// <summary>
        /// True if nothing blocks the line from this enemy to <paramref name="point"/>: no walls, and (if Fog Blocks
        /// View) no thick fog, unless a Lantern Bearer is lighting the point up.
        /// </summary>
        public bool CanSee(Vector2 point)
        {
            Vector2 eye = Position;
            if (Physics2D.Linecast(eye, point, sightBlockers)) return false;
            if (!fogBlocksView || LanternBearer.Lights(point)) return true;
            return !FogBetween(eye, point);
        }

        /// <summary>True if thick fog lies anywhere on the line between two points.</summary>
        public static bool FogBetween(Vector2 from, Vector2 to)
        {
            if (FogOfWar.Instance == null) return false;
            float length = Vector2.Distance(from, to);
            int samples = Mathf.Max(1, Mathf.CeilToInt(length / FogSampleSpacing));
            for (int i = 0; i <= samples; i++)
                if (FogOfWar.Instance.FogAt(Vector2.Lerp(from, to, (float)i / samples)) > FogBlockThreshold) return true;
            return false;
        }

        // ------------------------------------------------------------------ Physics helpers

        /// <summary>Adds a velocity change scaled by weight: heavier enemies are pushed less. Used for gun recoil.</summary>
        public void ApplyImpulse(Vector2 velocityChange)
        {
            if (Body == null || Body.bodyType != RigidbodyType2D.Dynamic) return;
            Body.linearVelocity += velocityChange / Weight;
        }

        /// <summary>Pauses the AI for <paramref name="seconds"/> (extends an existing stun, never shortens it).</summary>
        public void Stun(float seconds) => stunnedUntil = Mathf.Max(stunnedUntil, Time.time + seconds);

        // ------------------------------------------------------------------ Contact damage

        // "Stay" so a player standing in the enemy is hurt again once their i-frames end (same as Hazard).
        void OnCollisionStay2D(Collision2D collision) => TryContactDamage(collision.collider);
        void OnTriggerStay2D(Collider2D other) => TryContactDamage(other);

        void TryContactDamage(Collider2D other)
        {
            if (!contactDamage || contactDamageAmount <= 0 || Health.IsDead) return;
            var player = other.GetComponentInParent<PlayerLife>();
            if (player != null) player.Health.TakeDamage(contactDamageAmount, Position);
        }

        // ------------------------------------------------------------------ Damage, death, reset

        /// <summary>Starts chasing / attacking now, without needing to see the player (e.g. a freshly split half).</summary>
        public void WakeUp()
        {
            if (!ReactsToPlayer || IsAwake) return;
            IsAwake = true;
            OnWake();
        }

        void OnDamagedInternal(int amount, Vector2 source)
        {
            if (stunTime > 0f) Stun(stunTime);
            WakeUp(); // Being shot always wakes an enemy up, even from out of sight.
            OnDamaged(amount, source);
        }

        void OnDiedInternal()
        {
            OnDeath();
            // Deactivated rather than destroyed, so Room can still check its Health to see if the room is cleared.
            gameObject.SetActive(false);
        }

        void OnPlayerRespawned()
        {
            if (!resetOnPlayerDeath) return;

            // Enemies of a cleared room stay dead, or clearing it would be undone. Not just dead ones: a room
            // restored as cleared after streaming back in switches its enemies off without killing them.
            Room room = Room.Holding(Health);
            if (room != null && room.IsCleared) return;
            ResetEnemy();
        }

        /// <summary>Back to the start: position, health, at rest, asleep.</summary>
        public void ResetEnemy()
        {
            gameObject.SetActive(true);
            if (Body != null)
            {
                Body.position = HomePosition;
                Body.rotation = homeRotation.eulerAngles.z;
                Body.linearVelocity = Vector2.zero;
                Body.angularVelocity = 0f;
            }
            transform.SetPositionAndRotation(HomePosition, homeRotation);
            Health.ResetHealth();
            stunnedUntil = float.NegativeInfinity;
            IsAwake = false;
            CanSeePlayer = false;
            wasPaused = false;
            OnReset();
        }

        protected virtual void OnDrawGizmosSelected()
        {
            if (!ReactsToPlayer) return;
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, wakeRadius);
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.2f);
            Gizmos.DrawWireSphere(transform.position, giveUpRadius);
        }
    }
}
