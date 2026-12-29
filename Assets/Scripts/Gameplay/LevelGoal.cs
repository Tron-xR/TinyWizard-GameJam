using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public class LevelGoal : MonoBehaviour
{
    [Header("Level")]
    [SerializeField] private string nextSceneName = "MainMenu";

    [Header("UI")]
    [SerializeField] private GameObject winCanvas;

    [Header("Settings")]
    [SerializeField] private float winDelay = 2f;
    [SerializeField] private AudioClip winSFX;

    private bool won;

    private void OnTriggerEnter(Collider other)
    {
        if (won || !other.CompareTag("Player")) return;
        won = true;
        if (winSFX != null && Camera.main != null)
            AudioSource.PlayClipAtPoint(winSFX, Camera.main.transform.position);
        StartCoroutine(WinSequence());
    }

    private IEnumerator WinSequence()
    {
        PauseManager pause = FindFirstObjectByType<PauseManager>();
        if (pause != null)
            pause.enabled = false;

        if (winCanvas != null)
            winCanvas.SetActive(true);

        // The level is finished, so there is nothing left to continue.
        SaveManager.DeleteSave();

        Time.timeScale = 0.5f;

        yield return new WaitForSecondsRealtime(winDelay);

        Time.timeScale = 1f;
        SceneManager.LoadScene(nextSceneName);
    }
}
