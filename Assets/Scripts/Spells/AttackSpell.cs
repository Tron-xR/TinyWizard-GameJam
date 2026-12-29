using UnityEngine;

public class AttackSpell : SpellBase
{
    [Header("Damage")]
    [SerializeField] private float damageAmount = 30f;
    [SerializeField] private float hitRadius = 1f;

    [Header("Projectile")]
    [SerializeField] private SpellProjectile projectilePrefab;
    [SerializeField] private float projectileSpeed = 25f;

    [Header("Layer")]
    [SerializeField] private LayerMask targetLayers = -1;

    protected override void ExecuteCast()
    {
        if (projectilePrefab == null) return;
        if (spellManager == null) return;

        Transform originTransform = spellManager.CastOrigin;
        Vector3 origin = originTransform != null ? originTransform.position : spellManager.transform.position;
        Vector3 direction = GetCastDirection();

        SpellProjectile proj = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(direction));
        proj.Launch(direction * projectileSpeed, spellManager.transform, OnProjectileHit);
    }

    /// <summary>From the hand toward the point under the crosshair.</summary>
    private Vector3 GetCastDirection()
    {
        if (spellManager != null) return spellManager.CastDirection;
        return transform.forward;
    }


    private void OnProjectileHit(Vector3 hitPoint)
    {
        PlayImpactVFX(hitPoint);
        PlayImpactSFX(hitPoint);
        ApplyHitAt(hitPoint);
    }

    private void ApplyHitAt(Vector3 center)
    {
        Collider[] hits = Physics.OverlapSphere(center, hitRadius, targetLayers);

        foreach (Collider hit in hits)
        {
            if (hit.transform.IsChildOf(spellManager.transform)) continue;

            IDamageable damageable = hit.GetComponentInParent<IDamageable>();
            if (damageable != null)
                damageable.TakeDamage(damageAmount, center, Vector3.up);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, hitRadius);
    }
}
