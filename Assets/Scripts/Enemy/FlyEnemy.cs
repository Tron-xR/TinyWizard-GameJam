using UnityEngine;

/// <summary>
/// Fly enemy type.
///
/// Circles the player out of reach, hangs still for a moment as a warning, then dives at
/// the player and climbs away again.
/// </summary>
public class FlyEnemy : EnemyBase
{
    [Header("=== FLY SPECIFIC ===")]

    [Header("Flight Settings")]
    [Tooltip("Height of the body above the ground while cruising.")]
    [SerializeField] private float flyHeight = 2.2f;
    [SerializeField] private float hoverAmplitude = 0.3f;
    [SerializeField] private float hoverFrequency = 2f;
    [SerializeField] private float circleRadius = 2.5f;
    [SerializeField] private float circleSpeed = 2f;

    [Header("Dive Attack")]
    [Tooltip("Pause before the dive that gives the player time to react.")]
    [SerializeField] private float windupDuration = 0.4f;
    [SerializeField] private float diveSpeed = 9f;
    [Tooltip("A dive that has not connected after this long is abandoned.")]
    [SerializeField] private float diveDuration = 0.6f;
    [SerializeField] private float minDiveCooldown = 2f;

    private FlyingEnemyMovement flight;
    private float circleAngle;
    private float phaseTimer;
    private bool isDiving;
    private float nextDiveTime;

    protected override void Awake()
    {
        base.Awake();

        flight = GetComponent<FlyingEnemyMovement>();
        if (flight == null) flight = gameObject.AddComponent<FlyingEnemyMovement>();
    }

    protected override void Start()
    {
        flight.Initialize(this, flyHeight, hoverAmplitude, hoverFrequency);
        base.Start();

        if (audioHandler != null)
            audioHandler.StartIdleLoop();
    }

    protected override void Update()
    {
        if (CanAct && !isDiving) flight.Hover();
        base.Update();
    }

    protected override void HandleEnterChase()
    {
        base.HandleEnterChase();
        StopAgent();

        if (playerTransform != null)
        {
            Vector3 fromPlayer = cachedTransform.position - playerTransform.position;
            circleAngle = Mathf.Atan2(fromPlayer.z, fromPlayer.x);
        }

        if (audioHandler != null)
            audioHandler.StartChaseLoop();
    }

    protected override void UpdateChase()
    {
        if (playerTransform == null)
        {
            stateMachine.TransitionTo(EnemyStateMachine.EnemyState.Idle);
            return;
        }

        circleAngle += circleSpeed * Time.deltaTime;
        Vector3 orbit = new Vector3(Mathf.Cos(circleAngle), 0f, Mathf.Sin(circleAngle)) * circleRadius;
        flight.FlyTo(playerTransform.position + orbit, chaseSpeed);
        RotateTowards(playerTransform.position);

        Vector3 flat = playerTransform.position - cachedTransform.position;
        flat.y = 0f;
        if (Time.time >= nextDiveTime && flat.magnitude <= circleRadius + 1f)
        {
            stateMachine.TransitionTo(EnemyStateMachine.EnemyState.Attack);
            return;
        }

        if (detection != null && !detection.IsPlayerInChaseRange(playerTransform))
            stateMachine.TransitionTo(EnemyStateMachine.EnemyState.ReturnToPatrol);
    }

    protected override void HandleEnterAttack()
    {
        base.HandleEnterAttack();

        isDiving = false;
        phaseTimer = 0f;

        if (audioHandler != null)
            audioHandler.PlayAttackSound();
    }

    protected override void UpdateAttack()
    {
        if (playerTransform == null || attack == null)
        {
            EndDive();
            return;
        }

        phaseTimer += Time.deltaTime;
        RotateTowards(playerTransform.position);

        if (!isDiving)
        {
            if (phaseTimer < windupDuration) return;

            isDiving = true;
            phaseTimer = 0f;
            attack.BeginAttack();
        }

        flight.DiveAt(playerTransform.position, diveSpeed);

        if (Vector3.Distance(Center, playerTransform.position) <= attack.AttackRange)
        {
            attack.OnAttackHit();
            EndDive();
        }
        else if (phaseTimer >= diveDuration || !attack.IsAttacking)
        {
            EndDive();
        }
    }

    private void EndDive()
    {
        isDiving = false;
        nextDiveTime = Time.time + minDiveCooldown;
        if (attack != null) attack.OnAttackFinished();
        stateMachine.TransitionTo(EnemyStateMachine.EnemyState.Chase);
    }

    protected override void HandleEnterReturnToPatrol()
    {
        base.HandleEnterReturnToPatrol();

        if (audioHandler != null)
            audioHandler.StartIdleLoop();
    }

    protected override void HandleEnterDead()
    {
        base.HandleEnterDead();

        if (audioHandler != null)
            audioHandler.StopLoopingSounds();
    }
}
