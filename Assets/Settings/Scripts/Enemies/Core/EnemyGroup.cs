using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// A side in a fight. Enemies in the same group are allies: their bullets fly through each other.
    /// Enemies in different groups (or with no group) can shoot each other. The player belongs to no group.
    /// Create via Assets > Create > Fog World > Enemy Group.
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Enemy Group", fileName = "NewEnemyGroup")]
    public class EnemyGroup : ScriptableObject
    {
        /// <summary>True if the collider belongs to an enemy in <paramref name="group"/>. A null group has no allies.</summary>
        public static bool IsAlly(EnemyGroup group, Collider2D collider)
        {
            if (group == null || collider == null) return false;
            var enemy = collider.GetComponentInParent<Enemy>();
            return enemy != null && enemy.group == group;
        }

        /// <summary>True if both enemies share a (non-null) group.</summary>
        public static bool AreAllies(Enemy a, Enemy b) => a != null && b != null && a.group != null && a.group == b.group;
    }
}
