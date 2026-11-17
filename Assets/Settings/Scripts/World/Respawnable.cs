using UnityEngine;

namespace FogWorld.World
{
    /// <summary>
    /// Puts an object (like a box) back where it started when it falls into a KillZone,
    /// so props knocked out of the level don't fall forever.
    /// </summary>
    public class Respawnable : MonoBehaviour
    {
        Vector3 startPosition;
        Quaternion startRotation;
        Rigidbody2D body;

        void Awake()
        {
            startPosition = transform.position;
            startRotation = transform.rotation;
            body = GetComponent<Rigidbody2D>();
        }

        /// <summary>Back to the starting position, at rest.</summary>
        public void Respawn()
        {
            if (body != null)
            {
                // Move the physics body too, or physics would put the object back where it was on the next step.
                body.position = startPosition;
                body.rotation = startRotation.eulerAngles.z;
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            }
            transform.SetPositionAndRotation(startPosition, startRotation);
        }
    }
}
