using UnityEngine;

/// <summary>
/// Temporary additive camera shake. Owns nothing but the offset.
///
/// The problem this replaces: the old version did <c>transform.position += noise</c>
/// and hoped the follow camera would overwrite it next frame. Anything that wrote
/// the camera transform in between made the shake accumulate without bound and
/// eventually threw the camera across the level.
///
/// The fix is an explicit ownership order inside one frame:
///
///     ThirdPersonCamera (order 0)   publishes BaseLocalPosition / BaseLocalRotation
///     CameraShake      (order 100)  writes base + decaying offset
///
/// Shake never caches a "base" of its own. It reads the base the camera just
/// published, so the result is always base + offset and the offset cannot drift.
/// When no shake is playing it writes the base back unchanged, which makes this
/// component harmless if it is ever the only thing touching the transform.
///
/// Position and rotation are both supported, since a spell impact that only
/// rattles the view reads as a bug next to one that also rolls it.
/// </summary>
[DefaultExecutionOrder(100)]
public class CameraShake : MonoBehaviour
{
    [Header("References (required)")]
    [Tooltip("Supplies the base transform this offsets. Must be on the same GameObject.")]
    [SerializeField] private ThirdPersonCamera thirdPersonCamera;

    [Header("Defaults")]
    [SerializeField] private float defaultDuration = 0.2f;
    [SerializeField] private float defaultPositionMagnitude = 0.15f;
    [SerializeField] private float defaultRotationMagnitude = 0.6f;

    [Header("Noise")]
    [Tooltip("Shake frequency. Higher is jitterier and less like a single impact.")]
    [SerializeField] private float frequency = 28f;
    [Tooltip("Position offset is clamped to this so a bad magnitude cannot eject the camera.")]
    [SerializeField] private float maxPositionOffset = 0.5f;
    [SerializeField] private float maxRotationOffset = 5f;

    public static CameraShake Instance { get; private set; }

    private float remaining;
    private float activeDuration;
    private float positionMagnitude;
    private float rotationMagnitude;
    private float noiseSeed;
    private bool ready;

    /// <summary>True while a shake is playing. Verification uses this.</summary>
    public bool IsShaking => remaining > 0f;

    /// <summary>Current shake strength, 0 at rest and 1 at the instant of the hit.</summary>
    public float NormalizedStrength =>
        activeDuration > 0f ? Mathf.Clamp01(remaining / activeDuration) : 0f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        if (thirdPersonCamera == null) thirdPersonCamera = GetComponent<ThirdPersonCamera>();

        if (thirdPersonCamera == null)
        {
            ready = false;
            Debug.LogError(
                "[CameraShake] Disabled. No ThirdPersonCamera assigned or present on the same " +
                "GameObject. Shake must be a sibling of the camera, not a separate system that " +
                "guesses where the camera is.", this);
            return;
        }

        ready = true;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void LateUpdate()
    {
        if (!ready || !thirdPersonCamera.IsReady) return;

        Vector3 basePosition = thirdPersonCamera.BaseLocalPosition;
        Quaternion baseRotation = thirdPersonCamera.BaseLocalRotation;

        if (remaining <= 0f)
        {
            // No shake: write the base back so the transform is always the sum of
            // the two owners, never the sum of a base plus a stale offset.
            transform.localPosition = basePosition;
            transform.localRotation = baseRotation;
            return;
        }

        float decay = NormalizedStrength;
        float time = Time.time * frequency;

        // Squaring the decay biases the shake toward the start of the window, so
        // the impact lands hard and eases away rather than ramping up.
        float envelope = decay * decay;

        float nx = (Mathf.PerlinNoise(time, noiseSeed) - 0.5f) * 2f;
        float ny = (Mathf.PerlinNoise(time, noiseSeed + 17.3f) - 0.5f) * 2f;
        float nz = (Mathf.PerlinNoise(time, noiseSeed + 41.7f) - 0.5f) * 2f;

        Vector3 positionOffset = new Vector3(nx, ny, nz) * (positionMagnitude * envelope);
        positionOffset = Vector3.ClampMagnitude(positionOffset, maxPositionOffset);

        // Clamped for the same reason as position: a magnitude typo must not be able
        // to roll the view far enough to disorient the player.
        float roll = Mathf.Min(rotationMagnitude, maxRotationOffset);

        float rx = (Mathf.PerlinNoise(noiseSeed + 61.1f, time) - 0.5f) * 2f;
        float ry = (Mathf.PerlinNoise(noiseSeed + 83.5f, time) - 0.5f) * 2f;
        Quaternion rotationOffset = Quaternion.Euler(
            rx * roll * envelope,
            ry * roll * envelope,
            0f);

        transform.localPosition = basePosition + positionOffset;
        transform.localRotation = baseRotation * rotationOffset;

        remaining -= Time.deltaTime;
    }

    // ==================================================================
    // PUBLIC API
    // ==================================================================

    /// <summary>Shake using the serialized defaults.</summary>
    public void Shake() => Shake(defaultDuration, defaultPositionMagnitude, defaultRotationMagnitude);

    /// <summary>Shake with a custom duration and position magnitude. Rotation uses the default.</summary>
    public void Shake(float duration, float magnitude) =>
        Shake(duration, magnitude, defaultRotationMagnitude);

    /// <summary>Full control. A stronger shake replaces a weaker one rather than stacking.</summary>
    public void Shake(float duration, float positionMagnitude, float rotationMagnitude)
    {
        activeDuration = Mathf.Max(duration, 0.01f);
        remaining = activeDuration;
        this.positionMagnitude = Mathf.Max(positionMagnitude, 0f);
        this.rotationMagnitude = Mathf.Max(rotationMagnitude, 0f);
        noiseSeed = Random.Range(0f, 1000f);
    }

    /// <summary>Cancels an in-progress shake immediately.</summary>
    public void Stop()
    {
        remaining = 0f;
    }
}
