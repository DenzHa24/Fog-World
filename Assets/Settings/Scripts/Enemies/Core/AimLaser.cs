using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// A red aiming line drawn above the fog, from a point along an aim until it meets a wall.
    /// Shown by EnemyGun while it telegraphs a shot (turrets), and by the Fog Sniper while it aims.
    /// </summary>
    public class AimLaser : MonoBehaviour
    {
        const int LaserSortingOrder = 108; // Above the fog (100), below bullets (110).

        public Color color = new Color(1f, 0.1f, 0.1f, 0.8f);
        [Tooltip("Line width while aiming.")]
        public float width = 0.04f;
        public Material material;
        [Tooltip("What stops the line. Usually just Ground.")]
        public LayerMask blockers;

        LineRenderer line;

        public bool IsShowing => line != null && line.enabled;

        void Awake()
        {
            if (blockers == 0) blockers = LayerMask.GetMask("Ground");
            var go = new GameObject("Aim Laser");
            go.transform.SetParent(transform, false);
            line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.sharedMaterial = material;
            line.startColor = line.endColor = color;
            line.sortingOrder = LaserSortingOrder;
            line.enabled = false;
        }

        /// <summary>Draws the line from <paramref name="from"/> along <paramref name="direction"/>, up to <paramref name="maxLength"/> or the first wall.</summary>
        /// <param name="widthScale">Multiplies Width (the sniper thickens it just before firing).</param>
        public void Show(Vector2 from, Vector2 direction, float maxLength, float widthScale = 1f)
        {
            if (line == null) return;
            float length = maxLength;
            RaycastHit2D hit = Physics2D.Raycast(from, direction, maxLength, blockers);
            if (hit) length = hit.distance;
            line.enabled = true;
            line.startWidth = line.endWidth = width * widthScale;
            line.SetPosition(0, from);
            line.SetPosition(1, from + direction.normalized * length);
        }

        public void Hide()
        {
            if (line != null) line.enabled = false;
        }

        void OnDisable() => Hide();
    }
}
