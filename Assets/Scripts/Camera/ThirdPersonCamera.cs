using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Third-person orbit camera.
///
/// Ownership, so two systems never fight over the same transform:
///
///     CameraPivot  - follow position and yaw/pitch orientation
///     Main Camera  - the local offset behind the pivot, after collision
///     CameraShake  - a temporary additive offset on top of the above
///
/// This class owns the *base* camera transform and publishes it as
/// <see cref="BaseLocalPosition"/> / <see cref="BaseLocalRotation"/>. <c>CameraShake</c>
/// runs later in the frame and writes base + shake. Nothing here reads an
/// InputAction directly; look and zoom intent arrives via <see cref="PlayerInputRouter"/>.
///
/// Frame independence: look is scaled by deltaTime, so sensitivity is expressed in
/// degrees per second and a slow frame covers the same total rotation as a fast one.
/// Smoothing uses SmoothDamp, which is also frame-rate independent.
///
/// All three references are explicit and required. The previous version searched the
/// scene for "CameraPivot", "CameraTarget" and the player tag, which meant a typo in a
/// scene silently produced a broken camera instead of a validation error.
/// </summary>
[DefaultExecutionOrder(0)]
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("References (required)")]
    [Tooltip("The follow point. Usually the Player's CameraTarget child.")]
    [SerializeField] private Transform target;

    [Tooltip("Transform that carries yaw and pitch. The camera is a child of this.")]
    [SerializeField] private Transform cameraPivot;

    [Tooltip("Supplies Look and Zoom intent.")]
    [SerializeField] private PlayerInputRouter input;

    [Header("Look")]
    [Tooltip("Degrees per pixel of mouse travel. X is horizontal, Y is vertical.")]
    [SerializeField] private Vector2 mouseSensitivity = new Vector2(0.15f, 0.12f);
    [Tooltip("Horizontal stick look speed in degrees per second.")]
    [SerializeField] private float lookSensitivityX = 240f;
    [Tooltip("Vertical stick look speed in degrees per second.")]
    [SerializeField] private float lookSensitivityY = 180f;
    [SerializeField] private bool invertY = false;
    [Tooltip("Most negative pitch, in degrees. Negative looks up.")]
    [SerializeField] private float minPitch = -60f;
    [Tooltip("Most positive pitch, in degrees. Positive looks down.")]
    [SerializeField] private float maxPitch = 70f;

    [Header("Distance")]
    [SerializeField] private float distance = 4f;
    [SerializeField] private float minDistance = 1f;
    [SerializeField] private float maxDistance = 8f;
    [Tooltip("Metres of camera travel per unit of scroll input.")]
    [SerializeField] private float zoomSpeed = 2f;
    [Tooltip("Vertical offset of the pivot above the follow point.")]
    [SerializeField] private float heightOffset = 1.2f;

    [Header("Smoothing")]
    [Tooltip("Seconds for the pivot to catch up to the follow point.")]
    [SerializeField] private float followSmoothTime = 0.12f;
    [Tooltip("Seconds for the camera to reach the requested distance, including collision pull-in.")]
    [SerializeField] private float distanceSmoothTime = 0.15f;

    [Header("Collision")]
    [SerializeField] private LayerMask collisionLayers = -1;
    [SerializeField] private float collisionRadius = 0.25f;
    [Tooltip("Gap kept between the camera and the surface it hit.")]
    [SerializeField] private float collisionBuffer = 0.2f;

    private float yaw;
    private float pitch;
    private float currentDistance;
    private float targetDistance;
    private Vector3 followVelocity;
    private float distanceVelocity;
    private float cameraNear;
    private bool ready;

    /// <summary>
    /// Base local position of the camera relative to the pivot, before shake.
    /// <c>CameraShake</c> reads this so the shake is additive and cannot accumulate.
    /// </summary>
    public Vector3 BaseLocalPosition { get; private set; }

    /// <summary>Base local rotation of the camera relative to the pivot, before shake.</summary>
    public Quaternion BaseLocalRotation { get; private set; } = Quaternion.identity;

    /// <summary>Current orbit angle, exposed so verification can assert look input changed it.</summary>
    public float Yaw => yaw;

    /// <summary>Current pitch, exposed so verification can assert clamping works.</summary>
    public float Pitch => pitch;

    /// <summary>Distance after collision pull-in, exposed for verification.</summary>
    public float CurrentDistance => currentDistance;

    /// <summary>True when references resolved and the camera is updating.</summary>
    public bool IsReady => ready;

    /// <summary>Size of the followed body. Distances scale with it, so framing survives growing.</summary>
    private float Scale => target.lossyScale.y;

    private void Awake()
    {
        Camera cam = GetComponent<Camera>();
        if (cam != null) cameraNear = cam.nearClipPlane;

        currentDistance = distance;
        targetDistance = Mathf.Clamp(distance, minDistance, maxDistance);
    }

    private void OnEnable()
    {
        ValidateReferences();
    }

    private void LateUpdate()
    {
        if (!ready) return;

        HandleLook();
        HandleZoom();
        FollowTarget();
        ResolveCollision();
        ApplyBaseTransform();
    }

    // ==================================================================
    // VALIDATION
    // ==================================================================

    private void ValidateReferences()
    {
        List<string> missing = new List<string>();

        if (target == null) missing.Add("target (the Player's CameraTarget)");
        if (cameraPivot == null) missing.Add("cameraPivot");
        if (input == null) missing.Add("input (PlayerInputRouter)");

        if (missing.Count > 0)
        {
            ready = false;
            Debug.LogError(
                $"[ThirdPersonCamera] Disabled. Missing reference(s): {string.Join(", ", missing)}. " +
                $"Hierarchy must be: Main Camera Rig / CameraPivot / Main Camera, with this script " +
                $"on the camera. Run 'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera'. " +
                $"This script no longer searches the scene for these objects.", this);
            return;
        }

        ready = true;
        TeleportToTarget();
    }

    // ==================================================================
    // LOOK
    // ==================================================================

    private void HandleLook()
    {
        if (input == null) return;

        Vector2 look = input.LookInput;
        if (look.sqrMagnitude <= 0f) return;

        // A mouse delta is already the distance moved this frame. Scaling it by frame
        // time as well would make sensitivity depend on frame rate. A stick is a rate.
        Vector2 scale = input.LookIsPointerDelta
            ? mouseSensitivity
            : new Vector2(lookSensitivityX, lookSensitivityY) * Time.deltaTime;

        yaw += look.x * scale.x;
        // Mouse up is negative Y, and negative pitch looks up, so subtract.
        pitch -= look.y * scale.y * (invertY ? -1f : 1f);
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
    }

    private void HandleZoom()
    {
        if (input == null) return;

        float scroll = input.ZoomInput;
        if (Mathf.Approximately(scroll, 0f)) return;

        targetDistance = Mathf.Clamp(targetDistance - scroll * zoomSpeed, minDistance, maxDistance);
    }

    // ==================================================================
    // FOLLOW
    // ==================================================================

    private void FollowTarget()
    {
        Vector3 desired = target.position + Vector3.up * (heightOffset * Scale);
        cameraPivot.position = Vector3.SmoothDamp(
            cameraPivot.position, desired, ref followVelocity, followSmoothTime);
    }

    /// <summary>
    /// Pulls the camera in when something solid is behind the pivot, and pushes it
    /// back out when the obstruction clears. Instant snapping in feels like a
    /// collision bug, so the resolved distance is smoothed instead.
    /// </summary>
    private void ResolveCollision()
    {
        Quaternion pivotRotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 back = pivotRotation * Vector3.back;

        float allowed = targetDistance * Scale;

        if (Physics.SphereCast(cameraPivot.position, collisionRadius * Scale, back, out RaycastHit hit,
                targetDistance * Scale, collisionLayers, QueryTriggerInteraction.Ignore))
        {
            allowed = Mathf.Max(0f, hit.distance - collisionBuffer * Scale - cameraNear);
        }

        currentDistance = Mathf.SmoothDamp(
            currentDistance, allowed, ref distanceVelocity, distanceSmoothTime);
    }

    // ==================================================================
    // TRANSFORM
    // ==================================================================

    private void ApplyBaseTransform()
    {
        cameraPivot.rotation = Quaternion.Euler(pitch, yaw, 0f);

        // Negative Z puts the camera behind the pivot's forward axis.
        BaseLocalPosition = new Vector3(0f, 0f, -currentDistance);
        BaseLocalRotation = Quaternion.identity;

        transform.localPosition = BaseLocalPosition;
        transform.localRotation = BaseLocalRotation;
    }

    // ==================================================================
    // PUBLIC API
    // ==================================================================

    public void SetTarget(Transform newTarget) => target = newTarget;

    /// <summary>
    /// Snaps the pivot onto the follow point and the camera to its full distance.
    /// Called on enable so a scene load or respawn does not show a camera flying in
    /// from its previous position.
    /// </summary>
    public void TeleportToTarget()
    {
        if (target == null || cameraPivot == null) return;

        followVelocity = Vector3.zero;
        distanceVelocity = 0f;
        currentDistance = targetDistance * Scale;
        cameraPivot.position = target.position + Vector3.up * (heightOffset * Scale);
        ApplyBaseTransform();
    }
}
