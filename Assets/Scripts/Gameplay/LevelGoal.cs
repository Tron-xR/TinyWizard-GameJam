using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public class LevelGoal : MonoBehaviour
{
    [Header("Level")]
    [SerializeField] private string nextSceneName = "MainMenu";

    [Tooltip("Size the player grows to on finishing. 0 leaves the size alone.")]
    [SerializeField] private float growTo = 0f;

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
        StartCoroutine(WinSequence(other.GetComponent<PlayerController>()));
    }

    private IEnumerator WinSequence(PlayerController player)
    {
        PauseManager pause = FindFirstObjectByType<PauseManager>();
        if (pause != null)
            pause.enabled = false;

        if (winCanvas != null)
            winCanvas.SetActive(true);

        // After the last level there is nothing left to continue.
        if (nextSceneName == "MainMenu") SaveManager.DeleteSave();
        else SaveManager.SaveLevelStart(nextSceneName);

        Time.timeScale = 0.5f;

        if (growTo > 0f && player != null) yield return Grow(player);
        else yield return new WaitForSecondsRealtime(winDelay);

        Time.timeScale = 1f;
        SceneManager.LoadScene(nextSceneName);
    }

    private IEnumerator Grow(PlayerController player)
    {
        if (player.TryGetComponent(out PlayerInputRouter input)) input.SetGameplayInputEnabled(false);

        float from = player.transform.localScale.y;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / winDelay)
        {
            // Done growing at 60% of the delay, which leaves a moment to see the result.
            player.SetSize(Mathf.SmoothStep(from, growTo, t / 0.6f));
            yield return null;
        }
        player.SetSize(growTo);
    }
}
