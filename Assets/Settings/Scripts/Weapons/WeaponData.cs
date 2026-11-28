using UnityEngine;

namespace FogWorld.Weapons
{
    /// <summary>Something that draws a gun from WeaponData and can redraw it in the editor (outside Play mode).</summary>
    public interface IGunPreview
    {
        /// <summary>Redraws the gun for edit mode. Only called by the editor.</summary>
        void RefreshGunPreview();
    }

    /// <summary>
    /// Tunable stats for one gun. Create more via Assets > Create > Fog World > Weapon.
    /// What each bullet does (speed, damage, fog, etc.) lives on the ProjectileData it fires.
    /// This is data only; WeaponInstance holds the per-gun runtime state (ammo, reload progress).
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Weapon", fileName = "NewWeapon")]
    public class WeaponData : ScriptableObject
    {
        [Tooltip("Name shown in the HUD and weapon wheel.")]
        public string displayName = "Weapon";
        [Tooltip("Color for bullets (unless the projectile overrides it), UI, and the placeholder gun when no Gun Sprite is set.")]
        public Color color = Color.white;

        [Header("Ammo")]
        public int magazineSize = 6;
        [Tooltip("Seconds to reload (per shell if Reload One At A Time). Reloading progresses while grounded (plus a short grace period after leaving the ground) and keeps going while shooting.")]
        public float reloadTime = 1f;
        [Tooltip("Load one round per Reload Time (shotgun shells) instead of the whole magazine at once.")]
        public bool reloadOneAtATime;

        [Header("Firing")]
        [Tooltip("The bullet this gun fires.")]
        public ProjectileData projectile;
        [Tooltip("Minimum seconds between shots.")]
        public float fireCooldown = 0.2f;
        [Tooltip("Hold the trigger to keep firing.")]
        public bool automatic;
        [Tooltip("Bullets fired per shot.")]
        public int pellets = 1;
        [Tooltip("Total spread cone in degrees, pellets are spread evenly across it.")]
        public float spreadAngle = 0f;
        [Tooltip("Random extra angle per pellet, in degrees.")]
        public float spreadJitter = 0f;

        [Header("Recoil")]
        [Tooltip("Velocity pushed onto the player opposite the aim direction.")]
        public float recoilStrength = 8f;
        [Tooltip("Remove velocity fighting the recoil first, so it acts like a dash.")]
        public bool cancelOpposingVelocity;

        [Header("Audio")]
        [Tooltip("Sound played when this weapon fires.")]
        public AudioClip fireSound;
        [Tooltip("Sound played when trying to fire while empty.")]
        public AudioClip emptySound;
        [Tooltip("Sound played when this weapon finishes reloading (or loads a shell).")]
        public AudioClip reloadSound;

        [Header("Visuals")]
        [Tooltip("The gun's art, drawn pointing right. Leave empty to use the placeholder rectangle tinted with Color.")]
        public Sprite gunSprite;
        [Tooltip("Tint the Gun Sprite with Color. Off = draw the art in its own colors.")]
        public bool tintGunSprite;
        [Tooltip("Length (x) and thickness (y) of the gun, in world units. With a Gun Sprite only the length is used; " +
                 "its height follows the art's proportions.")]
        public Vector2 gunSize = new Vector2(0.7f, 0.18f);
        [Tooltip("Nudges the gun from its default spot (back end at the hand, centered on the aim line), in world units. " +
                 "Use it to line the grip up with the hand.")]
        public Vector2 gunOffset;

        /// <summary>Color to draw the held gun with: white for untinted art, otherwise the weapon's Color.</summary>
        public Color GunTint => gunSprite == null || tintGunSprite ? color : Color.white;

        /// <summary>
        /// Shows this gun on <paramref name="gunRenderer"/> (a child of the aim pivot): its Gun Sprite, or
        /// <paramref name="placeholder"/> stretched to Gun Size if it has none. The back end of the gun sits
        /// <paramref name="holdOffset"/> in front of the pivot. Doesn't touch the renderer's color (see GunTint).
        /// </summary>
        public void ApplyGunVisual(SpriteRenderer gunRenderer, Sprite placeholder, float holdOffset)
        {
            Transform gunTransform = gunRenderer.transform;
            if (gunSprite == null)
            {
                gunRenderer.sprite = placeholder;
                gunTransform.localScale = new Vector3(gunSize.x, gunSize.y, 1f);
                // Shift forward so the back end sits at the hold offset instead of the center.
                gunTransform.localPosition = new Vector3(gunSize.x * 0.5f + holdOffset + gunOffset.x, gunOffset.y, 0f);
                return;
            }

            gunRenderer.sprite = gunSprite;
            // Uniform scale so the art keeps its proportions; works whatever the sprite's pivot or pixels per unit.
            Bounds bounds = gunSprite.bounds;
            float scale = bounds.size.x > 0.0001f ? gunSize.x / bounds.size.x : 1f;
            gunTransform.localScale = new Vector3(scale, scale, 1f);
            gunTransform.localPosition = new Vector3(holdOffset - bounds.min.x * scale + gunOffset.x,
                                                     -bounds.center.y * scale + gunOffset.y, 0f);
        }

        /// <summary>
        /// Angle in degrees of pellet <paramref name="index"/> relative to the aim, spread evenly across Spread Angle
        /// (each pellet centered in its slice). No jitter: the caller adds that, so recorded shots replay the same.
        /// </summary>
        public float PelletAngle(int index) =>
            pellets > 1 ? Mathf.Lerp(-spreadAngle * 0.5f, spreadAngle * 0.5f, (index + 0.5f) / pellets) : 0f;

        /// <summary>
        /// Call from a gun holder's OnValidate: redraws its gun shortly after, so the sprite shows in the editor.
        /// Skipped in Play mode and on prefab assets in the Project window (scene objects and Prefab Mode only).
        /// Delayed because changing renderers inside OnValidate itself triggers Unity warnings.
        /// </summary>
        public static void ScheduleGunPreview(MonoBehaviour owner)
        {
#if UNITY_EDITOR
            if (Application.isPlaying || UnityEditor.EditorUtility.IsPersistent(owner)) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (owner == null || Application.isPlaying) return; // Deleted, or Play mode started meanwhile.
                ((IGunPreview)owner).RefreshGunPreview();
                UnityEditor.SceneView.RepaintAll();
            };
#endif
        }

#if UNITY_EDITOR
        // Editing a weapon (e.g. assigning its Gun Sprite) redraws every gun in the open scenes and Prefab Mode.
        void OnValidate()
        {
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += RefreshAllGunPreviews;
        }

        // Also redraw after scripts reload and whenever a scene or prefab is opened, so previews never go stale.
        [UnityEditor.InitializeOnLoadMethod]
        static void RegisterGunPreviewRefresh()
        {
            UnityEditor.EditorApplication.delayCall += RefreshAllGunPreviews;
            UnityEditor.SceneManagement.EditorSceneManager.sceneOpened +=
                (scene, mode) => UnityEditor.EditorApplication.delayCall += RefreshAllGunPreviews;
            UnityEditor.SceneManagement.PrefabStage.prefabStageOpened +=
                stage => UnityEditor.EditorApplication.delayCall += RefreshAllGunPreviews;
        }

        static void RefreshAllGunPreviews()
        {
            if (Application.isPlaying || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                if (behaviour is IGunPreview preview) preview.RefreshGunPreview();
            var prefabStage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null)
                foreach (var preview in prefabStage.prefabContentsRoot.GetComponentsInChildren<IGunPreview>(true))
                    preview.RefreshGunPreview();
            UnityEditor.SceneView.RepaintAll();
        }
#endif
    }
}
