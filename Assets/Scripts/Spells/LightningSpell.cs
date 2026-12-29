using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Strikes whatever is under the crosshair at once, then jumps between nearby enemies.
/// Every enemy hit is damaged and stunned.
/// </summary>
public class LightningSpell : SpellBase
{
    [Header("Lightning")]
    [SerializeField] private float damage = 20f;
    [SerializeField] private float stunDuration = 1f;
    [SerializeField] private float chainRadius = 5f;
    [SerializeField] private int maxTargets = 4;

    [Header("Bolt")]
    [SerializeField] private Material boltMaterial;
    [SerializeField] private Color boltColor = new Color(0.6f, 0.8f, 1f);
    [SerializeField] private float boltWidth = 0.15f;
    [SerializeField] private float boltLifetime = 0.15f;

    protected override void ExecuteCast()
    {
        Vector3 from = spellManager.CastOrigin.position;
        Vector3 aim = spellManager.GetAimPoint(out EnemyBase target);
        Vector3 reach = Vector3.ClampMagnitude(aim - from, castRange);

        if (target == null || (aim - from).magnitude > castRange)
        {
            Strike(from, from + reach);
            return;
        }

        List<EnemyBase> struck = new List<EnemyBase>();
        while (target != null && struck.Count < maxTargets)
        {
            Vector3 center = target.Center;
            Strike(from, center);
            struck.Add(target);
            target.Stun(stunDuration);
            target.TakeDamage(damage, center, (from - center).normalized);

            from = center;
            target = NextTarget(from, struck);
        }
    }

    private EnemyBase NextTarget(Vector3 from, List<EnemyBase> struck)
    {
        EnemyBase nearest = null;
        float best = chainRadius;

        foreach (Collider hit in Physics.OverlapSphere(from, chainRadius))
        {
            EnemyBase enemy = hit.GetComponentInParent<EnemyBase>();
            if (enemy == null || struck.Contains(enemy)) continue;

            float distance = Vector3.Distance(from, enemy.Center);
            if (distance >= best || EnemyBase.HitsLevel(from, enemy.Center - from, out _)) continue;

            best = distance;
            nearest = enemy;
        }

        return nearest;
    }

    private void Strike(Vector3 from, Vector3 to)
    {
        LineRenderer bolt = new GameObject("LightningBolt").AddComponent<LineRenderer>();
        bolt.sharedMaterial = boltMaterial;
        bolt.startColor = bolt.endColor = boltColor;
        bolt.widthMultiplier = boltWidth;

        const int points = 10;
        bolt.positionCount = points;
        for (int i = 0; i < points; i++)
        {
            Vector3 point = Vector3.Lerp(from, to, i / (points - 1f));
            if (i > 0 && i < points - 1) point += Random.insideUnitSphere * 0.25f;
            bolt.SetPosition(i, point);
        }

        Destroy(bolt.gameObject, boltLifetime);
        PlayImpactVFX(to);
        PlayImpactSFX(to);
    }
}
