using FogWorld.Fog;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FogWorld.World
{
    /// <summary>
    /// The marker on a room's Spawn Point. Translucent until the player first enters its room (which makes it their
    /// respawn point), then fully opaque with a small light that clears the fog around it and glows.
    /// Stays lit for the rest of the session, even if the room unloads and loads again (see UsedOnce).
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class Checkpoint : MonoBehaviour
    {
        [Tooltip("Opacity before the checkpoint is reached.")]
        [Range(0f, 1f)] public float inactiveAlpha = 0.35f;
        [Tooltip("Radius of the light once reached, in world units (fog cleared and glow).")]
        [Min(0f)] public float lightRadius = 2.5f;
        public Color lightColor = new Color(0.56f, 0.87f, 1f);
        [Min(0f)] public float lightIntensity = 0.6f;

        SpriteRenderer sprite;
        Room room;
        FogLight fogLight;
        Light2D glow;

        void Awake()
        {
            sprite = GetComponent<SpriteRenderer>();
            room = GetComponentInParent<Room>();

            // Lights are made here so every marker gets the same ones without wiring them up in each scene.
            fogLight = gameObject.AddComponent<FogLight>();
            fogLight.radius = lightRadius;
            glow = gameObject.AddComponent<Light2D>();
            glow.lightType = Light2D.LightType.Point;
            glow.color = lightColor;
            glow.intensity = lightIntensity;
            glow.pointLightInnerRadius = 0f;
            glow.pointLightOuterRadius = lightRadius;

            SetLit(UsedOnce.IsUsed(this));
        }

        // Polls until reached, then switches itself off.
        void Update()
        {
            var stream = RoomStreamManager.Instance;
            if (room == null || stream == null || stream.CurrentRoom != room) return;
            UsedOnce.MarkUsed(this);
            SetLit(true);
        }

        void SetLit(bool lit)
        {
            Color color = sprite.color;
            color.a = lit ? 1f : inactiveAlpha;
            sprite.color = color;
            fogLight.enabled = lit;
            glow.enabled = lit;
            enabled = !lit; // Nothing left to watch once lit.
        }
    }
}
