using UnityEngine;

public class SpellProjectile : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float lifetime = 3f;
    [SerializeField] private float hitRadius = 0.15f;

    [Header("VFX")]
    [SerializeField] private ParticleSystem trailVFX;

    private Vector3 velocity;
    private Transform caster;
    private System.Action<Vector3> onHit;

    public void Launch(Vector3 launchVelocity, Transform launchedBy, System.Action<Vector3> hitCallback)
    {
        velocity = launchVelocity;
        caster = launchedBy;
        onHit = hitCallback;

        if (trailVFX != null)
            trailVFX.Play();

        Destroy(gameObject, lifetime);
    }

    /// <summary>
    /// Sweeps the whole step. A trigger only tests where the projectile is at each physics
    /// tick, which at this speed skips over small enemies.
    /// </summary>
    private void Update()
    {
        Vector3 step = velocity * Time.deltaTime;
        float nearest = float.MaxValue;

        foreach (RaycastHit hit in Physics.SphereCastAll(transform.position, hitRadius, step.normalized,
                     step.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (caster != null && hit.transform.IsChildOf(caster)) continue;
            nearest = Mathf.Min(nearest, hit.distance);
        }

        if (nearest == float.MaxValue)
        {
            transform.position += step;
            return;
        }

        transform.position += step.normalized * nearest;
        onHit?.Invoke(transform.position);
        Destroy(gameObject);
    }
}
