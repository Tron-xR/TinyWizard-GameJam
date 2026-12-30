using UnityEngine;

public class GroundChecker : MonoBehaviour
{
    [Header("Ground Detection")]
    [SerializeField] private float checkDistance = 0.3f;
    [SerializeField] private LayerMask groundLayer;

    private Rigidbody rb;
    private CapsuleCollider capsuleCollider;
    private bool isGrounded;
    private float lastGroundDistance;

    private float Scale => transform.lossyScale.y;

    public bool IsGrounded => isGrounded;
    public float GroundDistance => lastGroundDistance;
    public LayerMask GroundLayer => groundLayer;

    private void OnEnable()
    {
        rb = GetComponent<Rigidbody>();
        capsuleCollider = GetComponent<CapsuleCollider>();
        if (groundLayer == 0)
            groundLayer = ~0;
    }

    public void UpdateGroundCheck()
    {
        // A sphere, not a ray from the centre, so the player is still grounded when
        // only the rim of the capsule rests on a ledge. The cast starts inside the
        // player's own capsule, and PhysX skips colliders a cast starts inside.
        float radius = capsuleCollider.radius * 0.9f * Scale;
        Vector3 origin = GetFeetPosition() + Vector3.up * (0.1f * Scale + radius);
        RaycastHit hitInfo;
        isGrounded = Physics.SphereCast(origin, radius, Vector3.down, out hitInfo, checkDistance * Scale,
            groundLayer, QueryTriggerInteraction.Ignore);
        lastGroundDistance = isGrounded ? hitInfo.distance : checkDistance * Scale;
    }

    public Vector3 GetFeetPosition()
    {
        float bottomY = rb.position.y + (capsuleCollider.center.y - capsuleCollider.height * 0.5f) * Scale;
        return new Vector3(rb.position.x, bottomY, rb.position.z);
    }

    public float GetGroundY()
    {
        return isGrounded ? (GetFeetPosition().y + 0.1f * Scale - lastGroundDistance) : float.MinValue;
    }

    private void OnDrawGizmosSelected()
    {
        if (rb == null || capsuleCollider == null) return;
        Vector3 feetPos = GetFeetPosition() + Vector3.up * (0.1f * Scale);
        Gizmos.color = isGrounded ? Color.green : Color.red;
        Gizmos.DrawRay(feetPos, Vector3.down * (checkDistance * Scale));
        Gizmos.DrawWireSphere(feetPos + Vector3.down * (checkDistance * Scale), 0.05f);
    }
}
