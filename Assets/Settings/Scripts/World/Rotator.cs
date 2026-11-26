using UnityEngine;

namespace FogWorld.World
{
    /// <summary>Turns this object: not at all, round and round (sawblades), or back and forth across an arc (spot lights).</summary>
    public class Rotator : MonoBehaviour
    {
        public enum Mode { Fixed, Spin, Sweep }

        public Mode mode = Mode.Spin;
        [Tooltip("Spin: degrees per second (negative = clockwise).")]
        public float spinSpeed = 360f;
        [Tooltip("Sweep: total arc in degrees, centered on the starting angle.")]
        [Range(0f, 360f)] public float sweepArc = 90f;
        [Tooltip("Sweep: seconds for one full there-and-back.")]
        [Min(0.1f)] public float sweepPeriod = 4f;

        float startAngle;

        void Awake() => startAngle = transform.localEulerAngles.z;

        void Update()
        {
            switch (mode)
            {
                case Mode.Spin:
                    transform.Rotate(0f, 0f, spinSpeed * Time.deltaTime);
                    break;
                case Mode.Sweep:
                    // Sine eases in and out at each end of the arc, like a searchlight.
                    float angle = startAngle + Mathf.Sin(Time.time * 2f * Mathf.PI / sweepPeriod) * sweepArc * 0.5f;
                    transform.localRotation = Quaternion.Euler(0f, 0f, angle);
                    break;
            }
        }
    }
}
