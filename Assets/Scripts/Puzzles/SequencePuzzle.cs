using UnityEngine;

/// <summary>On once its targets are lit in order. A wrong target puts them all out.</summary>
public class SequencePuzzle : PuzzleSwitch
{
    [Header("Sequence")]
    [Tooltip("In the order they must be hit.")]
    [SerializeField] private SpellTarget[] order;
    [Tooltip("How long a wrong target stays lit, so the player sees what they hit.")]
    [SerializeField] private float resetDelay = 0.5f;

    private int next;
    private bool resetting;

    private void OnEnable()
    {
        foreach (SpellTarget target in order) target.OnChanged += OnTargetChanged;
    }

    private void OnDisable()
    {
        foreach (SpellTarget target in order) target.OnChanged -= OnTargetChanged;
    }

    private void OnTargetChanged(PuzzleSwitch target)
    {
        if (!target.IsOn || resetting || IsOn) return;

        if (target != order[next])
        {
            resetting = true;
            Invoke(nameof(ResetTargets), resetDelay);
            return;
        }

        next++;
        if (next == order.Length) SetState(true);
    }

    private void ResetTargets()
    {
        foreach (SpellTarget target in order) target.TurnOff();
        next = 0;
        resetting = false;
    }
}
