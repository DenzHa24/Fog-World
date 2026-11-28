using FogWorld.Core;
using FogWorld.Fog;
using FogWorld.Player;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>
    /// The grappling hook's behaviour. PlayerWeapons calls Tick every frame while a GrapplingHookData weapon is equipped;
    /// this script owns the hook's state, the rope, and deciding who gets pulled.
    ///
    /// Flow: press fire -> the hook flies out -> it sticks to a block or an entity -> hold fire to stay attached
    /// -> hold jump to reel in -> let go of fire (or reach what you're hooked to) and it retracts -> short cooldown.
    ///
    /// Who moves: the lighter side. Player Weight is compared with the hooked entity's EnemyType weight; a tie pulls
    /// the player. Blocks (anything without a Grappleable) never move, so the player always swings from them.
    ///
    /// The rope is a one-way length limit, like a DistanceJoint2D with Max Distance Only, but done in code:
    /// - Player being pulled: PlayerController passes its final velocity through ConstrainPlayer every physics step.
    ///   Only the part of the motion that would stretch the rope is removed; the sideways part is kept, which is what
    ///   turns falling into swinging.
    /// - Enemy being pulled: the enemy is moved back to rope length (DragTarget), stopping at walls.
    /// </summary>
    [RequireComponent(typeof(PlayerController), typeof(PlayerInputReader), typeof(PlayerWeapons))]
    public class GrapplingHook : MonoBehaviour
    {
        // A retracting hook counts as back once it's this close to the muzzle.
        const float ReturnedDistance = 0.3f;
        // Colliders this close (or overlapping) count as touching.
        const float TouchDistance = 0.05f;
        // Pulled enemies are swept with a slightly smaller box so resting against something doesn't count as blocked.
        const float DragProbeScale = 0.9f;
        // Draw the hook and rope just above characters.
        const int RopeSortingOrder = 5;

        public enum HookState { Idle, Flying, Attached, Retracting }

        [Tooltip("Compared with a hooked enemy's type weight. The lighter side gets pulled; a tie pulls the player.")]
        [Min(0f)] public float playerWeight = 1f;

        public HookState State { get; private set; }
        /// <summary>Current rope length (only meaningful while attached).</summary>
        public float RopeLength { get; private set; }
        /// <summary>True while attached to something at least as heavy as the player (the player is the one pulled).</summary>
        public bool PullsPlayer { get; private set; }

        PlayerController controller;
        PlayerInputReader input;
        PlayerWeapons weapons;
        Rigidbody2D body;
        Collider2D playerCollider;
        Health ownHealth;

        GrapplingHookData data;   // Stats of the hook weapon (refreshed every Tick).
        Vector2 headPosition;     // Where the hook's head is drawn and checked from.
        Vector2 flyDirection;
        float flownDistance;
        float readyTime = float.NegativeInfinity; // Time.time from which the hook may fire again.
        bool cooldownOnReturn;    // A miss: the cooldown starts once the hook is back, not when it turns around.
        Vector2 lastFogPosition;  // Where the hook last cleared fog, so each frame clears the line since then.

        // What the hook is stuck to.
        Transform target;          // The anchor moves with it.
        Vector2 localAnchor;       // Hit point in the target's local space.
        Collider2D targetCollider;
        Grappleable targetEntity;  // Null for blocks.
        Health targetHealth;       // So hooking an enemy without a Grappleable still lets go when it dies.
        Rigidbody2D targetBody;    // A pulled entity driven by physics (e.g. a box) is pulled by velocity, not moved directly.

        LineRenderer rope;
        SpriteRenderer head;

        /// <summary>World position of the hook's head (follows what it's stuck to). Only meaningful while State isn't Idle.</summary>
        public Vector2 HeadPosition => State == HookState.Attached && target != null ? AnchorPosition : headPosition;

        /// <summary>True when hooked to a creature (detach on touching it) rather than a block (detach at the hook point).</summary>
        bool HookedToEntity => targetEntity != null || targetHealth != null;
        /// <summary>World position of the hook point. Follows the target if it moves.</summary>
        Vector2 AnchorPosition => target != null ? (Vector2)target.TransformPoint(localAnchor) : headPosition;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            weapons = GetComponent<PlayerWeapons>();
            body = GetComponent<Rigidbody2D>();
            playerCollider = GetComponent<Collider2D>();
            ownHealth = GetComponent<Health>();
            CreateVisuals();
        }

        // Dying or being sent back to a checkpoint (respawn, kill zone) drops the hook on the spot.
        void OnEnable()
        {
            if (ownHealth != null) ownHealth.Died += ResetHook;
            controller.Teleported += ResetHook;
        }

        void OnDisable()
        {
            if (ownHealth != null) ownHealth.Died -= ResetHook;
            controller.Teleported -= ResetHook;
            ClearAttachment();
            State = HookState.Idle;
            SetVisualsVisible(false);
        }

        /// <summary>
        /// Called by PlayerWeapons each frame while the hook is equipped.
        /// <paramref name="fireRequested"/> is a (buffered) fresh press; <paramref name="fireHeld"/> is the button state.
        /// Returns true if the hook was fired, so PlayerWeapons can clear its buffered press.
        /// </summary>
        public bool Tick(GrapplingHookData hookData, bool fireRequested, bool fireHeld)
        {
            data = hookData;
            switch (State)
            {
                case HookState.Idle:
                    if (fireRequested && Time.time >= readyTime)
                    {
                        Launch();
                        return true;
                    }
                    break;
                case HookState.Flying:
                case HookState.Attached:
                    if (!fireHeld) Release();
                    break;
            }
            return false;
        }

        /// <summary>Lets go: the hook stops pulling and flies back. Safe to call any time.</summary>
        public void Release()
        {
            if (State == HookState.Flying || State == HookState.Attached) BeginRetract(cooldownStartsNow: true);
        }

        /// <summary>
        /// Instantly takes the hook back (no flight back to the gun), e.g. on death or respawn: the player has just
        /// been moved, so a rope or a returning hook stretched across the level would only look broken.
        /// The normal cooldown still applies.
        /// </summary>
        public void ResetHook()
        {
            if (State == HookState.Idle) return;
            ClearAttachment();
            State = HookState.Idle;
            SetVisualsVisible(false);
            if (data != null) readyTime = Time.time + data.cooldown;
        }

        void Launch()
        {
            headPosition = weapons.MuzzlePosition;
            flyDirection = weapons.AimDirection;
            flownDistance = 0f;
            lastFogPosition = headPosition;
            State = HookState.Flying;
        }

        // The flying and returning hook are visual projectiles, so they move per frame.
        void Update()
        {
            if (data == null) return;
            if (State == HookState.Flying) Fly(Time.deltaTime);
            else if (State == HookState.Retracting) Retract(Time.deltaTime);
        }

        void Fly(float dt)
        {
            // Raycast the distance covered this frame so a fast hook can't skip through thin walls.
            float step = Mathf.Min(data.hookSpeed * dt, data.maxRange - flownDistance);
            RaycastHit2D hit = Physics2D.Raycast(headPosition, flyDirection, step, data.attachMask);
            if (hit.collider != null)
            {
                Attach(hit);
                return;
            }

            headPosition += flyDirection * step;
            flownDistance += step;
            ClearFogAlongPath();
            if (flownDistance >= data.maxRange) BeginRetract(cooldownStartsNow: false); // Missed.
        }

        void Attach(RaycastHit2D hit)
        {
            target = hit.collider.transform;
            targetCollider = hit.collider;
            localAnchor = target.InverseTransformPoint(hit.point);
            targetEntity = hit.collider.GetComponentInParent<Grappleable>();
            targetHealth = hit.collider.GetComponentInParent<Health>();
            targetBody = targetEntity != null ? targetEntity.GetComponent<Rigidbody2D>() : null;
            if (targetEntity != null) targetEntity.IsHooked = true;
            headPosition = hit.point;
            ClearFogAlongPath();
            if (data.fogImpactRadius > 0f)
                FogOfWar.ClearCircleEverywhere(hit.point, data.fogImpactRadius, data.fogClearStrength);

            // The hook hits like a bullet: damage what it sticks into, with knockback away from the player.
            // If that kills it, the enemy switches off and FixedUpdate retracts the hook on the next step.
            // A shield takes the hit for whoever carries it.
            bool shielded = hit.collider.GetComponent<FogWorld.Enemies.Shield>() != null;
            if (data.impactDamage > 0 && !shielded && targetHealth != null && targetHealth != ownHealth)
                targetHealth.TakeDamage(data.impactDamage, body.position);

            // Blocks, and anything without a type, are immovable (infinite weight).
            float targetWeight = targetEntity != null ? targetEntity.Weight : float.PositiveInfinity;
            PullsPlayer = targetWeight >= playerWeight;

            // The rope locks at however far away the player is at the moment it sticks.
            RopeLength = Vector2.Distance(body.position, hit.point);
            State = HookState.Attached;
            if (PullsPlayer) controller.RopeConstraint = ConstrainPlayer;
        }

        // Rope logic runs with physics so it stays in step with the player's movement.
        void FixedUpdate()
        {
            if (State != HookState.Attached) return;

            // What we were hooked to is gone (destroyed, or an enemy died and was switched off).
            if (target == null || !target.gameObject.activeInHierarchy || (targetHealth != null && targetHealth.IsDead))
            {
                BeginRetract(cooldownStartsNow: true);
                return;
            }

            Vector2 anchor = AnchorPosition;
            headPosition = anchor;
            float distance = Vector2.Distance(body.position, anchor);

            // Far past the rope's length can only mean a teleport (respawn): snap rather than yank the player across the map.
            if (distance > RopeLength + data.breakDistance || TouchingTarget(anchor))
            {
                BeginRetract(cooldownStartsNow: true);
                return;
            }

            float dt = Time.fixedDeltaTime;
            if (input.JumpHeld) Reel(distance, dt);
            if (!PullsPlayer) DragTarget(anchor, distance, dt);
        }

        /// <summary>Shortens the rope at reelSpeed. Slack is taken up first, so holding jump always pulls straight away.</summary>
        void Reel(float distance, float dt)
        {
            float reeled = Mathf.Min(RopeLength, distance) - data.reelSpeed * dt;
            // If whatever's being pulled is stuck behind something, don't keep reeling in rope it can't follow,
            // or it would be yanked all at once when it comes free.
            float stuckLimit = distance - 2f * data.reelSpeed * dt;
            RopeLength = Mathf.Max(0f, reeled, stuckLimit);
        }

        /// <summary>Contact ends the grapple: touching the entity, or reaching the point where the hook hit a block.</summary>
        bool TouchingTarget(Vector2 anchor)
        {
            if (HookedToEntity)
            {
                ColliderDistance2D gap = Physics2D.Distance(playerCollider, targetCollider);
                return gap.isValid && gap.distance <= TouchDistance;
            }

            // Blocks are all one big tilemap collider, so "touching it" would include the floor.
            // Measure from the hook point instead.
            return Vector2.Distance(playerCollider.ClosestPoint(anchor), anchor) <= data.blockContactDistance;
        }

        /// <summary>The player is heavier: pull the hooked thing back to rope length, stopping at walls.</summary>
        void DragTarget(Vector2 anchor, float distance, float dt)
        {
            if (distance <= Mathf.Epsilon) return;
            Vector2 towardPlayer = (body.position - anchor) / distance;

            // Physics objects (boxes) get the same one-way rope limit as the player, applied to their velocity,
            // so they slide, swing and collide naturally instead of being teleported along the rope.
            if (targetBody != null && targetBody.bodyType == RigidbodyType2D.Dynamic)
            {
                targetBody.linearVelocity = LimitToRope(targetBody.linearVelocity, -towardPlayer, distance, targetBody.gravityScale, dt);
                return;
            }

            if (distance <= RopeLength) return;
            float move = Mathf.Min(distance - RopeLength, data.maxPullSpeed * dt);

            // Sweep the target's shape toward the player, ignoring its own colliders (it may be on a solid layer itself).
            Bounds bounds = targetCollider.bounds;
            foreach (RaycastHit2D hit in Physics2D.BoxCastAll(bounds.center, bounds.size * DragProbeScale, 0f, towardPlayer, move, data.solidMask))
            {
                if (hit.collider.transform.IsChildOf(targetEntity.transform)) continue;
                move = Mathf.Max(0f, hit.distance);
                break; // BoxCastAll returns hits nearest first.
            }

            targetEntity.transform.position += (Vector3)(towardPlayer * move);
            // If a wall stopped it, the rope stays as long as the gap it actually covers.
            RopeLength = Mathf.Max(RopeLength, distance - move);
        }

        /// <summary>
        /// Called by PlayerController with the velocity it wants this step. If that velocity would carry the player past
        /// the rope's length, remove just the outward part (and, while reeling, pull them back in, capped at maxPullSpeed).
        /// </summary>
        Vector2 ConstrainPlayer(Vector2 velocity)
        {
            if (State != HookState.Attached || !PullsPlayer) return velocity;

            Vector2 fromAnchor = body.position - AnchorPosition;
            float distance = fromAnchor.magnitude;
            if (distance < Mathf.Epsilon) return velocity;
            return LimitToRope(velocity, fromAnchor / distance, distance, body.gravityScale, Time.fixedDeltaTime);
        }

        /// <summary>
        /// The rope's one-way limit on whichever end is being pulled: removes the part of <paramref name="velocity"/>
        /// that would stretch the rope past RopeLength next step (and, while reeling, pulls back in, capped at maxPullSpeed).
        /// <paramref name="outward"/> points from the fixed end toward the pulled end.
        /// </summary>
        Vector2 LimitToRope(Vector2 velocity, Vector2 outward, float distance, float gravityScale, float dt)
        {
            // Physics adds gravity after we hand the velocity back, so include it in the check.
            Vector2 predicted = velocity + Physics2D.gravity * gravityScale * dt;
            float outwardSpeed = Vector2.Dot(predicted, outward);
            // The outward speed that lands exactly on the rope's length next step (negative = must move inward).
            float allowedOutwardSpeed = Mathf.Max((RopeLength - distance) / dt, -data.maxPullSpeed);

            if (outwardSpeed > allowedOutwardSpeed) velocity += outward * (allowedOutwardSpeed - outwardSpeed);
            return velocity;
        }

        void BeginRetract(bool cooldownStartsNow)
        {
            ClearAttachment();
            lastFogPosition = headPosition; // Start the return trip's light from wherever the hook is now.
            State = HookState.Retracting;
            cooldownOnReturn = !cooldownStartsNow;
            if (cooldownStartsNow && data != null) readyTime = Time.time + data.cooldown;
        }

        void Retract(float dt)
        {
            Vector2 muzzle = weapons.MuzzlePosition;
            headPosition = Vector2.MoveTowards(headPosition, muzzle, data.retractSpeed * dt);
            ClearFogAlongPath();
            if (Vector2.Distance(headPosition, muzzle) > ReturnedDistance) return;

            State = HookState.Idle;
            if (cooldownOnReturn) readyTime = Time.time + data.cooldown;
        }

        /// <summary>
        /// The hook's light: weakly clears fog along the line the head moved since last time (like a bullet, but
        /// at fogClearStrength, so it only thins the fog). Lines rather than single circles so a fast hook leaves no gaps.
        /// </summary>
        void ClearFogAlongPath()
        {
            if (data.fogLightRadius > 0f)
                FogOfWar.ClearLineEverywhere(lastFogPosition, headPosition, data.fogLightRadius, data.fogClearStrength);
            lastFogPosition = headPosition;
        }

        void ClearAttachment()
        {
            if (controller != null && controller.RopeConstraint == (System.Func<Vector2, Vector2>)ConstrainPlayer)
                controller.RopeConstraint = null;
            target = null;
            targetCollider = null;
            if (targetEntity != null) targetEntity.IsHooked = false;
            targetEntity = null;
            targetHealth = null;
            targetBody = null;
            PullsPlayer = false;
        }

        // --- Visuals: a line from the muzzle to a small square head. ---

        void CreateVisuals()
        {
            var ropeObject = new GameObject("Grapple Rope");
            ropeObject.transform.SetParent(transform, false);
            rope = ropeObject.AddComponent<LineRenderer>();
            rope.useWorldSpace = true;
            rope.positionCount = 2;
            rope.numCapVertices = 2;
            rope.sharedMaterial = weapons.tracerMaterial;
            rope.sortingOrder = RopeSortingOrder;

            var headObject = new GameObject("Grapple Head");
            headObject.transform.SetParent(ropeObject.transform, false);
            head = headObject.AddComponent<SpriteRenderer>();
            head.sprite = weapons.PlaceholderGunSprite; // Plain shape, not whichever gun art happens to be equipped.
            head.sortingOrder = RopeSortingOrder + 1;

            SetVisualsVisible(false);
        }

        void SetVisualsVisible(bool visible)
        {
            if (rope != null) rope.enabled = visible;
            if (head != null) head.enabled = visible;
        }

        // LateUpdate: after the player and any pulled enemy have moved this frame.
        void LateUpdate()
        {
            bool visible = State != HookState.Idle && data != null;
            SetVisualsVisible(visible);
            if (!visible) return;

            if (State == HookState.Attached && target != null) headPosition = AnchorPosition;

            rope.startWidth = rope.endWidth = data.ropeWidth;
            rope.startColor = rope.endColor = data.color;
            rope.SetPosition(0, weapons.MuzzlePosition);
            rope.SetPosition(1, headPosition);

            head.color = data.color;
            head.transform.position = headPosition;
            head.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(flyDirection.y, flyDirection.x) * Mathf.Rad2Deg);
            head.transform.localScale = Vector3.one * data.headSize;
        }
    }
}
