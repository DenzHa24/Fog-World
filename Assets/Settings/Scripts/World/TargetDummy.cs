using FogWorld.Core;
using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Stationary practice enemy: takes hits and disappears when its health runs out.</summary>
    [RequireComponent(typeof(Health))]
    public class TargetDummy : MonoBehaviour
    {
        Health health;

        void Awake() => health = GetComponent<Health>();
        void OnEnable() => health.Died += OnDied;
        void OnDisable() => health.Died -= OnDied;

        // Deactivated rather than destroyed, so Room can still check its Health to see if the room is cleared.
        void OnDied() => gameObject.SetActive(false);
    }
}
