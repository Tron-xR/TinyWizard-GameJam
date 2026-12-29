using UnityEngine;
using System.Collections;

public class TutorialManager : MonoBehaviour
{
    [System.Serializable]
    public class TutorialPrompt
    {
        public string promptId = "tutorial_1";
        public GameObject promptCanvas;
        public float displayDuration = 5f;
        public bool dismissOnMove = false;
        public bool dismissOnInteract = false;
        public bool dismissAfterDelay = true;
    }

    [Header("Prompts")]
    [SerializeField] private TutorialPrompt[] prompts;

    [Header("Settings")]
    [SerializeField] private bool resetOnReload = false;

    [Header("Input")]
    [Tooltip("Required. The builder assigns the Player's router. No scene-wide search.")]
    [SerializeField] private PlayerInputRouter input;

    private int currentPromptIndex = 0;
    private bool isShowing = false;
    private bool interactPressed = false;

    private void OnEnable()
    {
        if (!resetOnReload && PlayerPrefs.GetInt("TutorialDone", 0) == 1)
        {
            Destroy(gameObject);
            return;
        }

        if (input == null) input = GetComponent<PlayerInputRouter>();

        // Subscribe to the Input System instead of polling Input.GetButtonDown,
        // which is legacy input and is not allowed in this project.
        if (input == null)
        {
            Debug.LogError(
                "[TutorialManager] No PlayerInputRouter assigned or present on the same GameObject. " +
                "Move and Interact prompts will never dismiss. Run " +
                "'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera'.", this);
        }
        else
        {
            input.InteractPressed += HandleInteractPressed;
        }

        foreach (TutorialPrompt prompt in prompts)
        {
            if (prompt.promptCanvas != null)
                prompt.promptCanvas.SetActive(false);
        }

        ShowNextPrompt();
    }

    private void Update()
    {
        if (!isShowing || currentPromptIndex >= prompts.Length) return;

        TutorialPrompt current = prompts[currentPromptIndex];
        bool shouldDismiss = false;

        if (current.dismissOnMove && input != null && input.MoveInput.magnitude > 0.1f)
            shouldDismiss = true;

        if (current.dismissOnInteract && interactPressed)
            shouldDismiss = true;

        if (shouldDismiss)
        {
            DismissCurrent();
        }
    }

    private void HandleInteractPressed()
    {
        interactPressed = true;
    }

    public void ShowNextPrompt()
    {
        if (currentPromptIndex >= prompts.Length)
        {
            CompleteTutorial();
            return;
        }

        TutorialPrompt prompt = prompts[currentPromptIndex];
        if (prompt.promptCanvas != null)
        {
            prompt.promptCanvas.SetActive(true);
            isShowing = true;
        }

        if (prompt.dismissAfterDelay)
            StartCoroutine(AutoDismiss(prompt.displayDuration));
    }

    private IEnumerator AutoDismiss(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (isShowing)
            DismissCurrent();
    }

    private void DismissCurrent()
    {
        if (currentPromptIndex >= prompts.Length) return;

        if (prompts[currentPromptIndex].promptCanvas != null)
            prompts[currentPromptIndex].promptCanvas.SetActive(false);

        // Consume the press so it does not also dismiss the next prompt.
        interactPressed = false;

        isShowing = false;
        currentPromptIndex++;
        ShowNextPrompt();
    }

    private void OnDisable()
    {
        if (input != null) input.InteractPressed -= HandleInteractPressed;
    }

    private void CompleteTutorial()
    {
        PlayerPrefs.SetInt("TutorialDone", 1);
        PlayerPrefs.Save();
        Destroy(gameObject);
    }
}
