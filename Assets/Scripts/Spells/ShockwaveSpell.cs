using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Blasts everything around the caster away and lifts the caster, which also makes it the
/// way up onto ledges that a normal jump cannot reach.
/// </summary>
public class ShockwaveSpell : SpellBase
{
    [Header("Shockwave")]
    [SerializeField] private float damage = 15f;
    [SerializeField] private float radius = 5f;
    [SerializeField] private float pushSpeed = 7f;
    [SerializeField] private float liftSpeed = 5f;
    [SerializeField] private float casterLift = 9f;

    protected override void ExecuteCast()
    {
        Vector3 center = spellManager.transform.position;
        PlayImpactVFX(center);
        PlayImpactSFX(center);
        if (CameraShake.Instance != null) CameraShake.Instance.Shake(0.25f, 0.15f);

        HashSet<Component> pushed = new HashSet<Component>();
        foreach (Collider hit in Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(spellManager.transform)) continue;

            Vector3 away = hit.transform.position - center;
            away.y = 0f;
            Vector3 velocity = away.normalized * pushSpeed + Vector3.up * liftSpeed;

            EnemyBase enemy = hit.GetComponentInParent<EnemyBase>();
            if (enemy != null)
            {
                if (!pushed.Add(enemy)) continue;
                enemy.TakeDamage(damage, enemy.Center, away.normalized);
                enemy.Launch(velocity);
                continue;
            }

            Rigidbody body = hit.attachedRigidbody;
            if (body != null && !body.isKinematic && pushed.Add(body))
                body.AddForce(velocity * 0.5f, ForceMode.VelocityChange);
        }

        PlayerController caster = spellManager.GetComponent<PlayerController>();
        if (caster != null)
        {
            Vector3 velocity = caster.GetVelocity();
            caster.Launch(new Vector3(velocity.x, casterLift, velocity.z));
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
