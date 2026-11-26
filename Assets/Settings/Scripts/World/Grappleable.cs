using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Marks something the grappling hook treats as an entity (it pulls or gets pulled) rather than a block.
    /// Its weight comes from its EnemyType, so every enemy of a type weighs the same. Props with no type (sawblades)
    /// use Own Weight instead.
    /// Anything the hook hits WITHOUT one of these acts like a block: it never moves, and the player swings from it.
    /// </summary>
    public class Grappleable : MonoBehaviour
    {
        [Tooltip("Which kind of enemy this is. Its weight decides who gets pulled.")]
        public EnemyType type;
        [Tooltip("Weight used only when there's no Enemy Type (props like sawblades). 0 = immovable.")]
        [Min(0f)] public float ownWeight;

        /// <summary>Weight from the enemy type, else Own Weight. With neither it can't be moved, so it behaves like a block.</summary>
        public float Weight => type != null ? type.weight : ownWeight > 0f ? ownWeight : float.PositiveInfinity;

        /// <summary>True while the player's grappling hook is stuck in this. Enemies pause their AI while hooked.</summary>
        public bool IsHooked { get; internal set; }

        void Awake()
        {
            if (type == null && ownWeight <= 0f)
                Debug.LogWarning($"[Fog World] {name} is Grappleable but has no Enemy Type or Own Weight, so the hook treats it as immovable.", this);
        }
    }
}
