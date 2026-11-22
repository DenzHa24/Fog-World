using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// Marks a collider that blocks bullets and the grappling hook's impact damage for whoever carries it.
    /// Bullets still stop on it (and clear fog there), they just don't hurt. Used by the Shield Bearer.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class Shield : MonoBehaviour { }
}
