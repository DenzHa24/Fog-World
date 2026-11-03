using UnityEngine;

public class ParallaxLayer : MonoBehaviour
{
    [Tooltip("Reference to the Main Camera.")]
    public Camera mainCamera;

    [Tooltip("Parallax factor: 1.0 moves with the camera like a far sky, 0.1 moves very little for foreground.")]
    [Range(0f, 1f)]
    public float parallaxFactor = 0.5f;

    private Vector3 startPosition;
    private Vector3 startCameraPosition;

    void Start()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        startPosition = transform.position;
        if (mainCamera != null)
        {
            startCameraPosition = mainCamera.transform.position;
        }
    }

    void LateUpdate()
    {
        if (mainCamera == null)
        {
            return;
        }

        Vector3 cameraDelta = mainCamera.transform.position - startCameraPosition;
        transform.position = new Vector3(
            startPosition.x + cameraDelta.x * parallaxFactor,
            startPosition.y + cameraDelta.y * parallaxFactor,
            startPosition.z
        );
    }
}
