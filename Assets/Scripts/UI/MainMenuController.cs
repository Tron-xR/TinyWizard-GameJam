using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuController : MonoBehaviour
{
    [Header("Menu Panels")]
    [SerializeField] private GameObject mainPanel;
    [SerializeField] private GameObject settingsPanel;

    [Header("Buttons")]
    [SerializeField] private GameObject continueButton;

    [Header("Scene")]
    [SerializeField] private string gameSceneName = "Level1";

    private void OnEnable()
    {
        // Cursor state is owned by CursorController so it is not set independently
        // here. The gameplay scene re-locks on load, so this does not need to undo
        // anything on the way back.
        CursorController.UnlockForMenu();

        if (continueButton != null)
            continueButton.SetActive(SaveManager.HasSave());
    }

    /// <summary>
    /// Latches gameplay input before the scene finishes loading, so the first frame
    /// of gameplay already has the cursor locked and movement accepted.
    /// </summary>
    public static void OnGameplaySceneLoading()
    {
        Time.timeScale = 1f;
        CursorController.LockForGameplay();
    }

    public void Play()
    {
        SceneManager.sceneLoaded += OnGameplaySceneEntered;
        SceneManager.LoadScene(gameSceneName);
    }

    public void Continue()
    {
        SaveManager.SaveData data = SaveManager.Load();

        // Always latch the cursor, even with no save to restore. Leaving it unlocked
        // because there was nothing to load is a real bug, not a shortcut.
        SceneManager.sceneLoaded += OnGameplaySceneEntered;

        if (data != null) SceneManager.sceneLoaded += OnSceneLoadedForContinue;
        else Debug.Log("[MainMenuController] No save found. Starting a new game.");

        // Saves written before there were several levels carry no scene name.
        string savedScene = data != null && string.IsNullOrEmpty(data.sceneName) ? "TinyWizard" : data?.sceneName;
        SceneManager.LoadScene(savedScene ?? gameSceneName);
    }

    private static void OnGameplaySceneEntered(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnGameplaySceneEntered;
        OnGameplaySceneLoading();
    }

    private void OnSceneLoadedForContinue(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnSceneLoadedForContinue;
        SaveManager.SaveData data = SaveManager.Load();
        SaveManager.ApplySave(data);
    }

    public void OpenSettings()
    {
        if (mainPanel != null) mainPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);
    }

    public void CloseSettings()
    {
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (mainPanel != null) mainPanel.SetActive(true);
    }

    public void Quit()
    {
        Application.Quit();
    }
}
