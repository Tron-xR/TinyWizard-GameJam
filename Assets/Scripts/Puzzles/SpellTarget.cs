using UnityEngine;

/// <summary>Turns on when a spell hits it. With a duration it turns itself off again.</summary>
public class SpellTarget : PuzzleSwitch, IDamageable
{
    [Header("Target")]
    [Tooltip("Seconds it stays on. 0 keeps it on.")]
    [SerializeField] private float duration = 0f;

    [Tooltip("Shown only while on. Shrinks as the time runs out.")]
    [SerializeField] private Transform litVisual;

    [SerializeField] private float spinSpeed = 120f;

    private Vector3 litScale;
    private float offAt;

    private void Awake()
    {
        if (litVisual == null) return;
        litScale = litVisual.localScale;
        litVisual.gameObject.SetActive(false);
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal)
    {
        offAt = Time.time + duration;
        SetState(true);
    }

    public void TurnOff() => SetState(false);

    private void Update()
    {
        if (!IsOn) return;

        transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        if (duration <= 0f) return;

        float left = offAt - Time.time;
        if (litVisual != null)
            litVisual.localScale = litScale * Mathf.Lerp(0.3f, 1f, left / duration);
        if (left <= 0f) TurnOff();
    }

    protected override void ShowState(bool on)
    {
        if (litVisual == null) return;
        litVisual.localScale = litScale;
        litVisual.gameObject.SetActive(on);
    }
}
