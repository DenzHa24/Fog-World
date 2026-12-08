using FogWorld.Player;
using UnityEngine;
using UnityEngine.InputSystem;

public class PauseMenu : MonoBehaviour
{
    public GameObject pauseMenuUI;
    public GameObject mainMenuPanel;

    public static bool isPaused = false;

    private InputSystem_Actions controls;

    private void Awake()
    {
        controls = new InputSystem_Actions();
        PauseGame();
    }

    private void OnEnable()
    {
        controls.Enable();
        controls.UI.Pause.performed += OnPausePressed;
    }

    private void OnDisable()
    {
        controls.UI.Pause.performed -= OnPausePressed;
        controls.Disable();
    }

    private void OnDestroy() => controls.Dispose();

    private void OnPausePressed(InputAction.CallbackContext context)
    {
        Debug.Log("Pause pressed!");

        if (isPaused){
            if (mainMenuPanel.activeSelf){
                ResumeGame();
            }
        }
        else{
            PauseGame();
        }
    }
    
    public void PauseGame()
    {
        Time.timeScale = 0f;
        AudioListener.pause = true;
        pauseMenuUI.SetActive(true);
        SetPlayerInput(false);
        isPaused = true;

    }

    public void ResumeGame()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        pauseMenuUI.SetActive(false);
        SetPlayerInput(true);
        isPaused = false;
    }

    // The player reads its own input actions, so switch those off: menu clicks mustn't fire the gun or open the weapon wheel.
    static void SetPlayerInput(bool on)
    {
        var input = FindAnyObjectByType<PlayerInputReader>();
        if (input != null) input.enabled = on;
    }
}