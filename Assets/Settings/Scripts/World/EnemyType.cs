using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Stats shared by every enemy of one kind. Create via Assets > Create > Fog World > Enemy Type.
    /// Values live here rather than on each enemy, so all enemies of a type always match:
    /// an enemy with a different weight is, by definition, a different enemy type.
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Enemy Type", fileName = "NewEnemyType")]
    public class EnemyType : ScriptableObject
    {
        [Tooltip("Name for this kind of enemy.")]
        public string displayName = "Enemy";

        [Tooltip("Compared with the player's weight when grappled: the lighter side gets pulled (a tie pulls the player).")]
        [Min(0f)] public float weight = 1f;
    }
}
