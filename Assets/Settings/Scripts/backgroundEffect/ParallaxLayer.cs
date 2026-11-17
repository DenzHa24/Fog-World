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

    // Awake, not Start: every layer must measure from the SAME camera position. RoomCamera snaps to the player in
    // its own Start, and Start order between objects isn't fixed, so recording in Start let some layers see the
    // camera before the snap and some after, leaving layers (and stacked copies) misaligned. All Awakes run before
    // any Start, so here every layer sees the camera where it was saved in the scene.
    void Awake()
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
