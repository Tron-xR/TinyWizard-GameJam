using UnityEngine;

/// <summary>Slides a gate, bridge or platform to its open position while every switch is on.</summary>
[RequireComponent(typeof(Rigidbody))]
public class PuzzleMover : MonoBehaviour
{
    [SerializeField] private PuzzleSwitch[] switches;
    [SerializeField] private Vector3 openOffset = Vector3.down;
    [SerializeField] private float speed = 6f;

    private Rigidbody rb;
    private Vector3 closedPosition;

    public bool IsFullyOpen => rb.position == closedPosition + openOffset;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        closedPosition = transform.position;
    }

    private void FixedUpdate()
    {
        bool open = true;
        foreach (PuzzleSwitch puzzleSwitch in switches) open &= puzzleSwitch.IsOn;

        Vector3 target = open ? closedPosition + openOffset : closedPosition;
        rb.MovePosition(Vector3.MoveTowards(rb.position, target, speed * Time.fixedDeltaTime));
    }
}
