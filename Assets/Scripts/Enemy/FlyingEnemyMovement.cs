using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Moves an airborne enemy. The NavMeshAgent keeps it over walkable ground and its
/// baseOffset carries the height; writing the agent's Y position has no effect, because
/// the agent snaps back onto the NavMesh.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class FlyingEnemyMovement : MonoBehaviour
{
    [SerializeField] private float climbSpeed = 3f;

    private NavMeshAgent agent;
    private EnemyBase enemy;
    private float cruiseHeight;
    private float hoverAmplitude;
    private float hoverFrequency;
    private float hoverPhase;

    public void Initialize(EnemyBase owner, float height, float amplitude, float frequency)
    {
        enemy = owner;
        agent = owner.Agent;
        cruiseHeight = height;
        hoverAmplitude = amplitude;
        hoverFrequency = frequency;
        hoverPhase = Random.Range(0f, Mathf.PI * 2f);

        if (agent != null) agent.baseOffset = height - BodyOffset;
    }

    /// <summary>The body sits above the root, so heights are measured to the body.</summary>
    private float BodyOffset => enemy.Center.y - enemy.transform.position.y;

    /// <summary>Holds cruising height with a gentle bob.</summary>
    public void Hover()
    {
        float bob = Mathf.Sin(Time.time * hoverFrequency + hoverPhase) * hoverAmplitude;
        ClimbTo(cruiseHeight + bob - BodyOffset, climbSpeed);
    }

    /// <summary>Flies level toward a point.</summary>
    public void FlyTo(Vector3 point, float speed)
    {
        if (agent == null || !agent.isOnNavMesh) return;

        Vector3 flat = point - transform.position;
        flat.y = 0f;
        agent.Move(Vector3.ClampMagnitude(flat, speed * Time.deltaTime));
    }

    /// <summary>Flies straight at a point, so that height and distance close together.</summary>
    public void DiveAt(Vector3 point, float speed)
    {
        if (agent == null || !agent.isOnNavMesh) return;

        Vector3 step = Vector3.ClampMagnitude(point - enemy.Center, speed * Time.deltaTime);
        agent.Move(new Vector3(step.x, 0f, step.z));
        agent.baseOffset += step.y;
    }

    private void ClimbTo(float offset, float speed)
    {
        if (agent != null) agent.baseOffset = Mathf.MoveTowards(agent.baseOffset, offset, speed * Time.deltaTime);
    }
}
