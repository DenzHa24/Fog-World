using System;
using FogWorld.Fog;
using FogWorld.Weapons;
using FogWorld.World;
using UnityEngine;

namespace FogWorld.Tutorial
{
    /// <summary>
    /// A dark, visual-only copy of the player replaying one room's ShadowClip on loop.
    /// Loop: Spawning (fade in at the Spawn Point) → Playing → Exiting (once it leaves the room: fades out while the
    /// clip keeps playing) → Hidden (Respawn Delay) → back to Spawning.
    /// Drawn unlit (the 2D lights would darken it into the background) with a thin lighter outline so it reads
    /// against dark art. It has no collider, Rigidbody2D or Health, lives on the Ignore Raycast layer and sorts below
    /// the fog, so it can't touch anything and the fog hides it where it's thick.
    /// While the recorded player had the grappling hook out, a rope is drawn from the shadow's gun to the hook's head.
    /// Spawned and removed by ShadowDirector; one per room, each independent.
    /// </summary>
    public class TutorialShadow : MonoBehaviour
    {
        /// <summary>Tunables shared by every shadow. Kept on the ShadowDirector so tuning persists in the scene.</summary>
        [Serializable]
        public class Settings
        {
            [Tooltip("Unlit sprite material, so scene lighting doesn't darken the shadow into the background. Empty = Sprite-Unlit-Default, found by shader name.")]
            public Material material;
            [Tooltip("The shadow's body color. Alpha is its maximum opacity.")]
            public Color tint = new Color(0.24f, 0.07f, 0.09f, 0.8f);
            [Tooltip("How much of each weapon's own color shows on the shadow's gun (0 = gun is the tint color, 1 = weapon color).")]
            [Range(0f, 1f)] public float weaponColorAmount = 0.35f;
            [Tooltip("Outline color around the body and gun. Alpha is its maximum opacity.")]
            public Color outlineColor = new Color(0.85f, 0.32f, 0.3f, 0.7f);
            [Tooltip("Outline width in world units. 1/32 = one art pixel at 32 pixels per unit. 0 = no outline.")]
            [Min(0f)] public float outlineThickness = 0.0625f;
            [Tooltip("Radius of the fog the shadow thins around itself while inside its room, in world units. The player uses 3.5.")]
            [Min(0f)] public float fogClearRadius = 2f;
            [Tooltip("How much the shadow thins fog: 1 = fully clear, lower leaves a sparse dither. Keep it below 1 so the shadow never fully reveals the room.")]
            [Range(0f, 1f)] public float fogClearStrength = 0.35f;
            [Tooltip("Radius of the fog each shadow bullet thins along its path while the shadow is in its room. 0 = none.")]
            [Min(0f)] public float shotFogRadius = 0.5f;
            [Tooltip("How much shadow bullets thin the fog (1 = fully clear).")]
            [Range(0f, 1f)] public float shotFogStrength = 0.3f;
            [Tooltip("Color of the shadow's bullets and their trails.")]
            public Color shotColor = new Color(1f, 0.45f, 0.4f, 0.9f);
            [Tooltip("Shadow bullets are this many times the real bullet's size, so they're easy to see.")]
            [Min(0.1f)] public float shotSizeScale = 1.5f;
            [Tooltip("Shadow bullets are this many times the real bullet's speed. Below 1 makes them easier to follow.")]
            [Min(0.05f)] public float shotSpeedScale = 1f;
            [Tooltip("Shortest trail a shadow bullet gets, in seconds (real bullets' trails are very short).")]
            [Min(0f)] public float shotMinTrailTime = 0.15f;
            [Tooltip("Seconds to fade in at the Spawn Point before moving.")]
            [Min(0f)] public float spawnFadeTime = 0.4f;
            [Tooltip("Seconds to fade out after leaving the room. Should finish within the recorder's Exit Tail (1.5 s).")]
            [Min(0.01f)] public float exitFadeTime = 1f;
            [Tooltip("Seconds hidden between loops.")]
            [Min(0f)] public float respawnDelay = 1f;
            [Tooltip("Seconds to fade out when the director removes the shadow (player went far away).")]
            [Min(0.01f)] public float stopFadeTime = 0.25f;
        }

        /// <summary>One sprite of the shadow plus the offset copies behind it that form its outline.</summary>
        class Part
        {
            public SpriteRenderer main;
            public SpriteRenderer[] outline;
            public SpriteMask mask; // Main sprite's shape; the outline only draws outside it.
        }

        // Same gap PlayerWeapons leaves between the pivot and the back of the gun sprite.
        const float GunHoldOffset = 0.15f;
        // The fog draws at sortingOrder 100 on the same sorting layer; everything here must stay below it.
        const int MaxSortingOrder = 99;
        // Shadow sorting orders sit this far below the player's body so the real player always draws on top.
        const int SortingBelowPlayer = 5;
        // Built-in "Ignore Raycast" layer: nothing queries it, so the shadow can never be hit or detected.
        const int ShadowLayer = 2;
        const string UnlitShaderName = "Universal Render Pipeline/2D/Sprite-Unlit-Default";

        // Eight directions, so square sprites get square (not notched) outline corners.
        static readonly Vector2[] OutlineDirections =
        {
            new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f),
            new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f)
        };

        static Material fallbackMaterial; // Shared by every shadow when Settings.material is empty.

        enum State { Spawning, Playing, Exiting, Hidden, Stopping }

        public Room Room { get; private set; }
        /// <summary>True while the shadow is inside its room and should thin the fog (Spawning and Playing).</summary>
        public bool InRoomPhase => state == State.Spawning || state == State.Playing;

        ShadowClip clip;
        Settings settings;
        Part body;
        Part gun;
        Transform gunPivot;
        Sprite placeholderGunSprite;    // The player's plain gun sprite, for weapons without their own Gun Sprite.
        LineRenderer rope;              // Grappling rope, shown while the recorded hook was out.
        GrapplingHookData hookData;     // The clip's grappling hook (rope width and color), or null if it never had one.
        float muzzleDistance;           // Pivot to muzzle, same as the player's, so the rope leaves the gun's tip.
        Material spriteMaterial;  // Unlit material shared by the shadow's sprites and bullets.
        Material trailMaterial;   // The player's tracer material, for bullet trails.
        int shotSortingOrder;

        State state;
        float stateTime;      // Seconds in the current state.
        float clipTime;       // Playback position in the clip.
        int frameIndex;       // Moving index: frames[frameIndex].time <= clipTime.
        float fade;           // 0..1 opacity multiplier from the fades.
        float stopStartFade;  // Fade value when Stop was called.
        int currentWeapon = -2; // Last weapon index shown, so the gun is only restyled when it changes.
        int shotIndex;          // Next recorded shot to fire this loop.
        bool visible = true;

        /// <summary>Creates a shadow for <paramref name="room"/>, copying the player's sprites.</summary>
        public static TutorialShadow Spawn(Room room, ShadowClip clip, Settings settings, SpriteRenderer playerBody, PlayerWeapons playerWeapons)
        {
            var go = new GameObject($"Tutorial Shadow ({room.name})");
            var shadow = go.AddComponent<TutorialShadow>();
            shadow.Init(room, clip, settings, playerBody, playerWeapons);
            return shadow;
        }

        void Init(Room room, ShadowClip clip, Settings settings, SpriteRenderer playerBody, PlayerWeapons playerWeapons)
        {
            Room = room;
            this.clip = clip;
            this.settings = settings;
            gameObject.layer = ShadowLayer;

            Material material = settings.material != null ? settings.material : FallbackMaterial();
            int baseOrder = Mathf.Min((playerBody != null ? playerBody.sortingOrder : 10) - SortingBelowPlayer, MaxSortingOrder - 3);
            spriteMaterial = material;
            trailMaterial = playerWeapons != null ? playerWeapons.tracerMaterial : null;
            shotSortingOrder = baseOrder + 3; // Same as the gun; its trail one below.

            // Order, back to front: body outline, body, gun outline, gun.
            body = CreatePart("Body", transform, playerBody, material, baseOrder + 1);

            var pivotGo = new GameObject("Gun Pivot") { layer = ShadowLayer };
            gunPivot = pivotGo.transform;
            gunPivot.SetParent(transform, false);
            if (playerWeapons != null && playerWeapons.gunPivot != null)
                gunPivot.localPosition = playerWeapons.gunPivot.localPosition;
            gun = CreatePart("Gun", gunPivot, playerWeapons != null ? playerWeapons.gunRenderer : null, material, baseOrder + 3);
            placeholderGunSprite = playerWeapons != null ? playerWeapons.PlaceholderGunSprite : null;

            muzzleDistance = playerWeapons != null ? playerWeapons.muzzleDistance : 0f;
            foreach (var weapon in clip.weapons)
                if (weapon is GrapplingHookData hookWeapon) hookData = hookWeapon;
            rope = CreateRope(trailMaterial != null ? trailMaterial : material, body.main.sortingLayerID, baseOrder + 2);

            UpdateOutlineOffsets(body);
            BeginLoop();
        }

        LineRenderer CreateRope(Material material, int sortingLayerID, int order)
        {
            var ropeGo = new GameObject("Rope") { layer = ShadowLayer };
            ropeGo.transform.SetParent(transform, false);
            var line = ropeGo.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.numCapVertices = 2;
            if (material != null) line.sharedMaterial = material;
            line.sortingLayerID = sortingLayerID;
            line.sortingOrder = Mathf.Min(order, MaxSortingOrder);
            line.enabled = false;
            return line;
        }

        static Material FallbackMaterial()
        {
            if (fallbackMaterial == null)
            {
                var shader = Shader.Find(UnlitShaderName);
                if (shader != null) fallbackMaterial = new Material(shader) { name = "Tutorial Shadow (Unlit)" };
            }
            return fallbackMaterial;
        }

        /// <summary>
        /// A sprite copying the source's sprite, sorting layer and local transform, plus eight copies behind it
        /// (one order lower) offset by the outline thickness, which together draw the outline.
        /// </summary>
        static Part CreatePart(string name, Transform parent, SpriteRenderer source, Material material, int order)
        {
            var part = new Part { main = CreateRenderer(name, parent, source, material, order) };
            part.outline = new SpriteRenderer[OutlineDirections.Length];
            for (int i = 0; i < OutlineDirections.Length; i++)
            {
                var outline = CreateRenderer($"{name} Outline", part.main.transform, source, material, order - 1);
                outline.transform.localScale = Vector3.one; // Inherits the main sprite's scale.
                // The main sprite is see-through, so the outline copies would show through it and tint its middle.
                // A mask in the main sprite's shape keeps the outline to the outside only.
                outline.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
                part.outline[i] = outline;
            }

            var maskGo = new GameObject($"{name} Mask") { layer = ShadowLayer };
            maskGo.transform.SetParent(part.main.transform, false);
            part.mask = maskGo.AddComponent<SpriteMask>();
            part.mask.sprite = source != null ? source.sprite : null;
            // Limit the mask to this part's two sorting orders so it never cuts into anything else.
            part.mask.isCustomRangeActive = true;
            part.mask.frontSortingLayerID = part.main.sortingLayerID;
            part.mask.backSortingLayerID = part.main.sortingLayerID;
            part.mask.frontSortingOrder = order;
            part.mask.backSortingOrder = order - 2;
            return part;
        }

        static SpriteRenderer CreateRenderer(string name, Transform parent, SpriteRenderer source, Material material, int order)
        {
            var go = new GameObject(name) { layer = ShadowLayer };
            go.transform.SetParent(parent, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            renderer.sortingOrder = Mathf.Min(order, MaxSortingOrder);
            if (source == null) return renderer;

            go.transform.localPosition = source.transform.localPosition;
            go.transform.localScale = source.transform.localScale;
            renderer.sprite = source.sprite;
            renderer.sortingLayerID = source.sortingLayerID;
            return renderer;
        }

        /// <summary>
        /// Places the outline copies Outline Thickness away from the main sprite in world units. They're children
        /// of the main sprite, so the offset is divided by its scale (which changes per weapon for the gun).
        /// </summary>
        void UpdateOutlineOffsets(Part part)
        {
            Vector3 scale = part.main.transform.localScale;
            float sx = Mathf.Abs(scale.x) > 0.0001f ? scale.x : 1f;
            float sy = Mathf.Abs(scale.y) > 0.0001f ? scale.y : 1f;
            float thickness = settings.outlineThickness;
            for (int i = 0; i < part.outline.Length; i++)
            {
                Vector2 d = OutlineDirections[i] * thickness;
                part.outline[i].transform.localPosition = new Vector3(d.x / sx, d.y / sy, 0f);
            }
        }

        /// <summary>Fades out quickly and destroys the shadow. Called by the director.</summary>
        public void Stop()
        {
            if (state == State.Stopping) return;
            stopStartFade = state == State.Hidden ? 0f : fade;
            Enter(State.Stopping);
        }

        void BeginLoop()
        {
            clipTime = 0f;
            frameIndex = 0;
            shotIndex = 0;
            fade = 0f;
            SetVisible(true);
            Enter(State.Spawning);
            ApplyFrame(0f);
            ApplyColors();
        }

        void Enter(State next)
        {
            state = next;
            stateTime = 0f;
        }

        void Update()
        {
            if (Room == null || Room.spawnPoint == null || clip == null)
            {
                Destroy(gameObject); // Room or clip went away (section unloaded, clip removed).
                return;
            }

            // Scaled time: the shadow pauses with the game.
            float deltaTime = Time.deltaTime;
            stateTime += deltaTime;

            switch (state)
            {
                case State.Spawning:
                    fade = settings.spawnFadeTime > 0f ? Mathf.Clamp01(stateTime / settings.spawnFadeTime) : 1f;
                    ApplyFrame(0f);
                    if (stateTime >= settings.spawnFadeTime) Enter(State.Playing);
                    break;

                case State.Playing:
                    clipTime += deltaTime;
                    ApplyFrame(clipTime);
                    FireDueShots();
                    bool leftRoom = !Room.Bounds.Contains((Vector2)transform.position);
                    bool pastExit = clip.exitTime >= 0f && clipTime >= clip.exitTime;
                    if (leftRoom || pastExit || clipTime >= clip.Duration) Enter(State.Exiting);
                    break;

                case State.Exiting:
                    // Keep walking (into the fog) while fading out.
                    clipTime = Mathf.Min(clipTime + deltaTime, clip.Duration);
                    ApplyFrame(clipTime);
                    FireDueShots();
                    fade = 1f - Mathf.Clamp01(stateTime / settings.exitFadeTime);
                    if (stateTime >= settings.exitFadeTime)
                    {
                        SetVisible(false);
                        Enter(State.Hidden);
                    }
                    break;

                case State.Hidden:
                    if (stateTime >= settings.respawnDelay) BeginLoop();
                    break;

                case State.Stopping:
                    clipTime = Mathf.Min(clipTime + deltaTime, clip.Duration);
                    ApplyFrame(clipTime);
                    fade = stopStartFade * (1f - Mathf.Clamp01(stateTime / settings.stopFadeTime));
                    if (stateTime >= settings.stopFadeTime) Destroy(gameObject);
                    break;
            }

            // Thin the fog only while inside the room; once Exiting it walks into the fog without clearing it.
            if (InRoomPhase && settings.fogClearRadius > 0f)
                FogOfWar.ClearCircleEverywhere(transform.position, settings.fogClearRadius, settings.fogClearStrength);

            ApplyColors();
        }

        /// <summary>Poses the shadow at clip time <paramref name="time"/>: interpolated position and aim, stepped flip and weapon.</summary>
        void ApplyFrame(float time)
        {
            var frames = clip.frames;
            // Moving index: playback only goes forward between loops, so step instead of searching from 0.
            if (frameIndex >= frames.Count || frames[frameIndex].time > time) frameIndex = 0;
            while (frameIndex < frames.Count - 1 && frames[frameIndex + 1].time <= time) frameIndex++;

            var a = frames[frameIndex];
            Vector2 position = a.position;
            float aim = a.aimAngle;
            Vector2 hookHead = a.hookHead;
            if (frameIndex < frames.Count - 1)
            {
                var b = frames[frameIndex + 1];
                float span = b.time - a.time;
                float k = span > 0f ? (time - a.time) / span : 0f;
                position = Vector2.Lerp(a.position, b.position, k);
                aim = Mathf.LerpAngle(a.aimAngle, b.aimAngle, k);
                if (b.hookOut) hookHead = Vector2.Lerp(a.hookHead, b.hookHead, k); // Not the frame it went back in.
            }

            Vector2 origin = Room.spawnPoint.position;
            transform.position = origin + position;
            SetFlip(body, a.flipX);
            ApplyGun(a.weapon, aim);
            ApplyRope(a.hookOut, origin + hookHead);
        }

        void ApplyRope(bool hookOut, Vector2 head)
        {
            rope.enabled = visible && hookOut && hookData != null;
            if (!rope.enabled) return;
            rope.startWidth = rope.endWidth = hookData.ropeWidth;
            rope.SetPosition(0, gunPivot.position + gunPivot.right * muzzleDistance);
            rope.SetPosition(1, head);
        }

        /// <summary>Fires every recorded shot whose time has been reached this loop.</summary>
        void FireDueShots()
        {
            var shots = clip.shots;
            while (shotIndex < shots.Count && shots[shotIndex].time <= clipTime)
                Fire(shots[shotIndex++]);
        }

        /// <summary>
        /// Spawns visual-only bullets for one recorded trigger pull, spreading pellets evenly across the weapon's cone
        /// with the same formula as PlayerWeapons.TryFire (minus the random jitter, so every loop looks the same).
        /// </summary>
        void Fire(ShadowClip.Shot shot)
        {
            WeaponData data = Weapon(shot.weapon);
            if (data == null || data.projectile == null) return; // Missing palette entry: skip the bullets.

            Vector2 origin = (Vector2)Room.spawnPoint.position + shot.muzzle;
            float radians = shot.aimAngle * Mathf.Deg2Rad;
            Vector2 aim = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
            for (int i = 0; i < data.pellets; i++)
            {
                Vector2 direction = Quaternion.Euler(0f, 0f, data.PelletAngle(i)) * aim;
                ShadowShot.Spawn(this, data.projectile, origin, direction, settings, spriteMaterial, trailMaterial, shotSortingOrder);
            }
        }

        static void SetFlip(Part part, bool flipX)
        {
            if (part.main.flipX == flipX) return;
            part.main.flipX = flipX;
            foreach (var outline in part.outline) outline.flipX = flipX;
            // SpriteMask has no flipX; mirror its transform instead.
            part.mask.transform.localScale = new Vector3(flipX ? -1f : 1f, 1f, 1f);
        }

        /// <summary>Mirrors PlayerWeapons.UpdateGunVisual: rotate to the aim, keep upright when aiming left, sprite and size per weapon.</summary>
        void ApplyGun(int weaponIndex, float aimAngle)
        {
            gunPivot.rotation = Quaternion.Euler(0f, 0f, aimAngle);
            bool aimingLeft = Mathf.Cos(aimAngle * Mathf.Deg2Rad) < 0f;
            gunPivot.localScale = new Vector3(1f, aimingLeft ? -1f : 1f, 1f);

            if (weaponIndex == currentWeapon) return;
            currentWeapon = weaponIndex;
            WeaponData data = Weapon(weaponIndex);
            SetPartEnabled(gun, visible && data != null);
            if (data == null) return;
            data.ApplyGunVisual(gun.main, placeholderGunSprite, GunHoldOffset);
            // The outline copies and mask take the gun's shape too.
            foreach (var outline in gun.outline) outline.sprite = gun.main.sprite;
            gun.mask.sprite = gun.main.sprite;
            UpdateOutlineOffsets(gun);
        }

        /// <summary>The clip's weapon at <paramref name="index"/>, or null for none / a missing palette entry.</summary>
        public WeaponData Weapon(int index) =>
            index >= 0 && index < clip.weapons.Count ? clip.weapons[index] : null;

        void ApplyColors()
        {
            Color tint = settings.tint;
            Color bodyColor = new Color(tint.r, tint.g, tint.b, tint.a * fade);
            Color outlineColor = new Color(settings.outlineColor.r, settings.outlineColor.g, settings.outlineColor.b, settings.outlineColor.a * fade);

            WeaponData data = Weapon(currentWeapon);
            Color gunRgb = data != null ? Color.Lerp(tint, data.color, settings.weaponColorAmount) : tint;
            Color gunColor = new Color(gunRgb.r, gunRgb.g, gunRgb.b, tint.a * fade);

            SetColors(body, bodyColor, outlineColor);
            SetColors(gun, gunColor, outlineColor);

            if (hookData != null)
            {
                Color ropeRgb = Color.Lerp(tint, hookData.hookColor, settings.weaponColorAmount);
                rope.startColor = rope.endColor = new Color(ropeRgb.r, ropeRgb.g, ropeRgb.b, tint.a * fade);
            }
        }

        void SetColors(Part part, Color main, Color outline)
        {
            part.main.color = main;
            // Hide the outline entirely at zero thickness instead of drawing eight copies under the sprite.
            bool showOutline = settings.outlineThickness > 0f;
            foreach (var copy in part.outline)
            {
                copy.color = outline;
                if (copy.enabled != (showOutline && part.main.enabled)) copy.enabled = showOutline && part.main.enabled;
            }
        }

        void SetVisible(bool show)
        {
            visible = show;
            SetPartEnabled(body, show);
            SetPartEnabled(gun, show && Weapon(currentWeapon) != null);
            if (!show) rope.enabled = false;
        }

        void SetPartEnabled(Part part, bool enabled)
        {
            part.main.enabled = enabled;
            part.mask.enabled = enabled;
            bool showOutline = enabled && settings.outlineThickness > 0f;
            foreach (var copy in part.outline) copy.enabled = showOutline;
        }
    }
}
