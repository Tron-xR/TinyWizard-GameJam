using UnityEngine;

/// <summary>
/// Camera-relative character movement on a kinematic Rigidbody.
///
/// Layering: this class never reads an InputAction. It asks
/// <see cref="PlayerInputRouter"/> for an intent vector and produces motion.
/// Keeping the two apart means binding changes cannot alter movement code, and
/// movement code cannot bypass the router.
///
/// Physics: the body is kinematic and integrated with <c>MovePosition</c> in
/// FixedUpdate, which is the architecture this project already used. A kinematic
/// body is not integrated by the solver, so horizontal and vertical velocity are
/// owned here and reported through <see cref="GetVelocity"/>. The obsolete
/// <c>Rigidbody.velocity</c> property is never used.
///
/// Grounding is delegated to <see cref="GroundChecker"/>, which was already
/// reliable, rather than duplicating a second raycast here.
///
/// All references are explicit. Nothing is resolved by scene-wide search, so a
/// missing reference is a wiring bug that the static validator reports, not
/// something this script papers over at runtime.
/// </summary>
public class PlayerController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Rigidbody rb;
    [SerializeField] private Animator animator;
    [SerializeField] private GroundChecker groundChecker;
    [SerializeField] private PlayerInputRouter input;

    [Tooltip("Yaw-only reference for movement direction. Should be the CameraPivot, " +
             "not the camera itself, so pitch does not tilt the movement basis.")]
    [SerializeField] private Transform cameraTransform;

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float sprintSpeed = 8f;
    [Tooltip("How quickly horizontal speed reaches the target while grounded.")]
    [SerializeField] private float acceleration = 20f;
    [Tooltip("How quickly horizontal speed falls to zero while grounded.")]
    [SerializeField] private float deceleration = 15f;
    [Tooltip("Multiplier on acceleration and deceleration while airborne. 0 gives no air steering.")]
    [SerializeField, Range(0f, 1f)] private float airControl = 0.4f;

    [Header("Rotation")]
    [Tooltip("Degrees per second the body turns toward the movement direction.")]
    [SerializeField] private float rotationSpeed = 720f;
    [SerializeField] private bool rotateToFaceMovement = true;

    [Header("Jump & Gravity")]
    [SerializeField] private float jumpForce = 7f;
    [Tooltip("Multiplier on Physics.gravity. Higher falls faster.")]
    [SerializeField] private float gravity = 1f;

    [Header("Collision")]
    [SerializeField] private LayerMask obstacleMask = -1;

    private CapsuleCollider capsuleCollider;

    private Vector3 horizontalVelocity = Vector3.zero;
    private float verticalVelocity = 0f;
    private bool groundedLastStep;
    private Vector3 faceDirection;
    private float faceUntil = -1f;

    /// <summary>Whether the player is touching ground, from <see cref="GroundChecker"/>.</summary>
    public bool IsGrounded => groundChecker != null && groundChecker.IsGrounded;

    /// <summary>
    /// Body size. Every speed here is in body units, so a smaller wizard moves and jumps in
    /// proportion and the animations still match.
    /// </summary>
    private float Scale => transform.lossyScale.y;

    /// <summary>Current planar speed in m/s at full size. Consumed by <see cref="PlayerAnimation"/>.</summary>
    public float CurrentSpeed => horizontalVelocity.magnitude;

    /// <summary>True when the last FixedUpdate produced any horizontal movement.</summary>
    public bool IsMoving => horizontalVelocity.sqrMagnitude > 0.0001f;

    /// <summary>True while sprint is held and the player is grounded.</summary>
    public bool IsSprinting => input != null && input.SprintHeld && IsGrounded;

    private void Awake()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (groundChecker == null) groundChecker = GetComponent<GroundChecker>();
        if (input == null) input = GetComponent<PlayerInputRouter>();
        if (capsuleCollider == null) capsuleCollider = GetComponent<CapsuleCollider>();

        // Kinematic body: movement is integrated by MovePosition below.
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
    }

    private void OnEnable()
    {
        verticalVelocity = 0f;
        horizontalVelocity = Vector3.zero;
    }

    private void FixedUpdate()
    {
        groundChecker.UpdateGroundCheck();
        bool grounded = groundChecker.IsGrounded;

        // Landing clears downward velocity so gravity does not accumulate while
        // standing, which would launch the player on the next jump.
        if (grounded && verticalVelocity <= 0f) verticalVelocity = 0f;
        groundedLastStep = grounded;

        UpdateHorizontalVelocity(grounded);
        UpdateRotation();
        ApplyGravity(grounded);
        ApplyJump(grounded);
        ApplyMovement();
    }

    // ==================================================================
    // MOVEMENT
    // ==================================================================

    private void UpdateHorizontalVelocity(bool grounded)
    {
        Vector2 move = input != null ? input.MoveInput : Vector2.zero;
        bool sprinting = input != null && input.SprintHeld;

        if (move.sqrMagnitude < 0.0004f)
        {
            Decelerate(grounded);
            return;
        }

        Vector3 direction = CameraRelativeDirection(move);
        float targetSpeed = sprinting ? sprintSpeed : walkSpeed;

        float rate = acceleration * (grounded ? 1f : airControl);
        horizontalVelocity = Vector3.MoveTowards(
            horizontalVelocity,
            direction * targetSpeed,
            rate * Time.fixedDeltaTime);
    }

    private void Decelerate(bool grounded)
    {
        float rate = deceleration * (grounded ? 1f : airControl);
        horizontalVelocity = Vector3.MoveTowards(
            horizontalVelocity,
            Vector3.zero,
            rate * Time.fixedDeltaTime);
    }

    /// <summary>
    /// Projects the input vector onto the camera's yaw-only basis. Pitch is
    /// flattened out so looking down does not drive the player into the floor.
    /// </summary>
    private Vector3 CameraRelativeDirection(Vector2 move)
    {
        Vector3 forward;
        Vector3 right;

        if (cameraTransform != null)
        {
            forward = cameraTransform.forward;
            right = cameraTransform.right;
        }
        else
        {
            // The builder always assigns this. A guard here keeps the player from
            // sliding in an arbitrary direction on a partially wired scene.
            forward = transform.forward;
            right = transform.right;
        }

        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        Vector3 direction = forward * move.y + right * move.x;
        if (direction.sqrMagnitude > 1f) direction.Normalize();
        return direction;
    }

    private void UpdateRotation()
    {
        bool facing = Time.time < faceUntil;
        if (!facing && (!rotateToFaceMovement || horizontalVelocity.sqrMagnitude < 0.0004f)) return;

        Vector3 direction = facing ? faceDirection : horizontalVelocity;
        direction.y = 0f;
        float targetAngle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float angle = Mathf.MoveTowardsAngle(
            transform.eulerAngles.y, targetAngle, rotationSpeed * (facing ? 3f : 1f) * Time.fixedDeltaTime);

        // MoveRotation, not transform.rotation: the body owns its orientation.
        rb.MoveRotation(Quaternion.Euler(0f, angle, 0f));
    }

    // ==================================================================
    // VERTICAL
    // ==================================================================

    private void ApplyGravity(bool grounded)
    {
        if (grounded) return;
        verticalVelocity += Physics.gravity.y * gravity * Time.fixedDeltaTime;
    }

    private void ApplyJump(bool grounded)
    {
        if (input == null || !grounded) return;
        if (!input.ConsumeJump()) return;

        verticalVelocity = jumpForce;

        if (HasValidAnimator()) animator.SetTrigger("JumpTrigger");
    }

    private void ApplyMovement()
    {
        float dt = Time.fixedDeltaTime;

        Vector3 horizontalStep = horizontalVelocity * (dt * Scale);
        Vector3 resolvedHorizontal = SlideMove(horizontalStep);

        // If sliding reduced the horizontal step, correct the stored velocity so it
        // does not keep claiming speed the player is not actually achieving.
        float achieved = resolvedHorizontal.magnitude / Mathf.Max(dt * Scale, 0.0001f);
        if (achieved < horizontalVelocity.magnitude)
        {
            Vector3 dir = horizontalVelocity.sqrMagnitude > 0.0001f
                ? horizontalVelocity.normalized
                : Vector3.zero;
            horizontalVelocity = dir * achieved;
        }

        Vector3 position = rb.position + resolvedHorizontal;
        rb.MovePosition(position + Vector3.up * SweepVertical(position, verticalVelocity * dt * Scale));
    }

    /// <summary>
    /// Stops vertical motion at floors and ceilings. A kinematic body is not stopped
    /// by the solver, so without this the player falls through anything it lands on.
    /// </summary>
    private float SweepVertical(Vector3 position, float step)
    {
        if (Mathf.Abs(step) < 1e-6f || capsuleCollider == null) return step;

        GetCapsule(position, out Vector3 top, out Vector3 bottom, out float radius);

        if (!Physics.CapsuleCast(top, bottom, radius, Vector3.up * Mathf.Sign(step), out RaycastHit hit,
                Mathf.Abs(step) + 0.02f, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            return step;
        }

        verticalVelocity = 0f;
        return Mathf.Sign(step) * Mathf.Max(hit.distance - 0.02f, 0f);
    }

    private void GetCapsule(Vector3 position, out Vector3 top, out Vector3 bottom, out float radius)
    {
        radius = capsuleCollider.radius * Scale;
        Vector3 center = position + capsuleCollider.center * Scale;
        float halfHeight = Mathf.Max(capsuleCollider.height * 0.5f * Scale - radius, 0f);
        top = center + Vector3.up * halfHeight;
        bottom = center - Vector3.up * halfHeight;
    }

    /// <summary>
    /// Capsule-cast sweep that stops at walls and slides along them. Walkable
    /// surfaces are slid along too, which is what carries the capsule up over the
    /// rim of a ledge it has landed on.
    /// </summary>
    private Vector3 SlideMove(Vector3 step)
    {
        if (step.sqrMagnitude < 1e-8f) return Vector3.zero;
        if (capsuleCollider == null) return step;

        GetCapsule(rb.position, out Vector3 top, out Vector3 bottom, out float radius);

        Vector3 dir = step.normalized;
        float castDistance = step.magnitude + 0.02f;

        if (!Physics.CapsuleCast(top, bottom, radius, dir, out RaycastHit hit,
                castDistance, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            return step;
        }

        // Treat an overhang as a wall. Sliding along its underside would push the player
        // down through the floor; only gravity moves the player down.
        Vector3 normal = hit.normal;
        if (normal.y < 0f) normal = new Vector3(normal.x, 0f, normal.z).normalized;

        float safe = Mathf.Clamp(hit.distance - 0.02f, 0f, step.magnitude);
        Vector3 moved = dir * safe;
        Vector3 slideDir = Vector3.ProjectOnPlane(dir, normal);
        if (normal == Vector3.zero || slideDir.sqrMagnitude < 0.0001f) return moved;

        slideDir.Normalize();
        float remaining = step.magnitude - safe;
        if (Physics.CapsuleCast(top + moved, bottom + moved, radius, slideDir, out hit,
                remaining + 0.02f, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            remaining = Mathf.Clamp(hit.distance - 0.02f, 0f, remaining);
        }

        return moved + slideDir * remaining;
    }

    // ==================================================================
    // ANIMATION
    // ==================================================================

    private bool HasValidAnimator()
    {
        return animator != null && animator.runtimeAnimatorController != null;
    }

    // ==================================================================
    // PUBLIC API
    // ==================================================================

    /// <summary>Planar speed in m/s. Preserved for <see cref="PlayerAnimation"/>.</summary>
    public float GetCurrentSpeed() => horizontalVelocity.magnitude;

    /// <summary>Turns the body toward a direction briefly, even while moving another way.</summary>
    public void Face(Vector3 direction)
    {
        faceDirection = direction;
        faceUntil = Time.time + 0.4f;
    }

    /// <summary>
    /// Applies an external impulse, e.g. a <c>PushableObject</c>. The upward
    /// component is only applied when it would lift the player, so a sideways
    /// shove cannot cause a floaty hop.
    /// </summary>
    public void Launch(Vector3 velocity)
    {
        horizontalVelocity = new Vector3(velocity.x, 0f, velocity.z);
        if (velocity.y > 0f) verticalVelocity = velocity.y;
    }

    /// <summary>Changes body size with the feet kept in place, so growing does not sink into the floor.</summary>
    public void SetSize(float size)
    {
        float feet = capsuleCollider.height * 0.5f - capsuleCollider.center.y;
        float lift = (size - Scale) * feet;
        transform.localScale = Vector3.one * size;
        Teleport(rb.position + Vector3.up * lift);
    }

    /// <summary>
    /// Moves the player instantly and stops all motion. Both positions are set because
    /// assigning only the transform is undone by the next MovePosition.
    /// </summary>
    public void Teleport(Vector3 position)
    {
        rb.position = position;
        transform.position = position;
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;
    }

    /// <summary>Full velocity including vertical. Preserved for external readers.</summary>
    public Vector3 GetVelocity()
    {
        Vector3 v = horizontalVelocity;
        v.y = verticalVelocity;
        return v;
    }

    /// <summary>True if the last completed FixedUpdate was grounded.</summary>
    public bool WasGroundedLastStep => groundedLastStep;
}
