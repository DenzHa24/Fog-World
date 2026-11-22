using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Marks something the grappling hook treats as an entity (it pulls or gets pulled) rather than a block.
    /// Its weight comes from its EnemyType, never from this object, so every enemy of a type weighs the same.
    /// Anything the hook hits WITHOUT one of these acts like a block: it never moves, and the player swings from it.
    /// </summary>
    public class Grappleable : MonoBehaviour
    {
        [Tooltip("Which kind of enemy this is. Its weight decides who gets pulled.")]
        public EnemyType type;

        /// <summary>Weight from the enemy type. With no type it can't be moved, so it behaves like a block.</summary>
        public float Weight => type != null ? type.weight : float.PositiveInfinity;

        /// <summary>True while the player's grappling hook is stuck in this. Enemies pause their AI while hooked.</summary>
        public bool IsHooked { get; internal set; }

        void Awake()
        {
            if (type == null)
                Debug.LogWarning($"[Fog World] {name} is Grappleable but has no Enemy Type, so the hook treats it as immovable.", this);
        }
    }
}
