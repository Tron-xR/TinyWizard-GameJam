using UnityEngine;
using UnityEngine.SceneManagement;

public class PauseManager : MonoBehaviour
{
    [Header("UI References")]
    public GameObject pauseCanvas;

    [Header("Input")]
    [Tooltip("Required. Pause subscribes to the router's Pause event instead of " +
             "searching the scene, so two managers cannot fight over Esc.")]
    [SerializeField] private PlayerInputRouter input;

    public static bool IsPaused { get; private set; }
    public System.Action OnPaused;
    public System.Action OnResumed;

    private bool inputEnabledBeforePause = true;

    private void OnEnable()
    {
        if (input == null) input = GetComponent<PlayerInputRouter>();

        if (input == null)
        {
            Debug.LogError(
                "[PauseManager] No PlayerInputRouter assigned or present on the same GameObject. " +
                "Esc will not pause the game. Run " +
                "'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera'.", this);
        }
        else
        {
            input.PausePressed += TogglePause;
        }

        if (pauseCanvas != null) pauseCanvas.SetActive(false);

        // This object lives in the gameplay scene, so entering it means gameplay
        // state. A scene load does not reliably reset the cursor, so the locked
        // state is re-asserted here unless the game is mid-pause.
        if (!IsPaused) CursorController.LockForGameplay();
    }

    private void OnDisable()
    {
        if (input != null) input.PausePressed -= TogglePause;

        // Static, so it would otherwise survive Restart() and MainMenu().
        IsPaused = false;
    }

    public void TogglePause()
    {
        if (IsPaused) Resume();
        else Pause();
    }

    public void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;
        Time.timeScale = 0f;

        if (pauseCanvas != null) pauseCanvas.SetActive(true);

        CursorController.UnlockForMenu();

        // Clear held movement so the player does not keep walking the moment the
        // game resumes. Pause itself stays enabled inside the router so Esc works.
        if (input != null)
        {
            inputEnabledBeforePause = input.GameplayInputEnabled;
            input.SetGameplayInputEnabled(false);
        }

        OnPaused?.Invoke();
    }

    public void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;
        Time.timeScale = 1f;

        if (pauseCanvas != null) pauseCanvas.SetActive(false);

        CursorController.LockForGameplay();

        // Restored rather than forced on, so unpausing does not revive a dead player's controls.
        if (input != null) input.SetGameplayInputEnabled(inputEnabledBeforePause);

        OnResumed?.Invoke();
    }

    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    /// <summary>Saves progress, then leaves. This is what makes Continue available.</summary>
    public void MainMenu()
    {
        SaveManager.Save();
        Time.timeScale = 1f;
        SceneManager.LoadScene("MainMenu");
    }

    public void Quit()
    {
        Time.timeScale = 1f;
        Application.Quit();
    }
}

