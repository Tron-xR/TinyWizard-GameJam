using UnityEngine;

/// <summary>
/// Anything a puzzle can wait for: a lit crystal, a weighted plate, a finished sequence.
/// <see cref="PuzzleMover"/> reacts to these without knowing which kind it is.
/// </summary>
public abstract class PuzzleSwitch : MonoBehaviour
{
    [Header("Feedback")]
    [SerializeField] private AudioClip onSound;
    [SerializeField] private AudioClip offSound;

    public System.Action<PuzzleSwitch> OnChanged;

    public bool IsOn { get; private set; }

    protected void SetState(bool on)
    {
        if (IsOn == on) return;
        IsOn = on;

        AudioClip clip = on ? onSound : offSound;
        if (clip != null && Camera.main != null)
            AudioSource.PlayClipAtPoint(clip, Camera.main.transform.position);

        ShowState(on);
        OnChanged?.Invoke(this);
    }

    protected virtual void ShowState(bool on) { }
}
