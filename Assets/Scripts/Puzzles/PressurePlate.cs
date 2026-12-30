using UnityEngine;

/// <summary>On while the player or a loose object rests on it.</summary>
public class PressurePlate : PuzzleSwitch
{
    [Header("Plate")]
    [Tooltip("World-space size of the sensed box, centred on this object.")]
    [SerializeField] private Vector3 senseSize = new Vector3(2f, 1f, 2f);
    [SerializeField] private Renderer plateRenderer;
    [SerializeField] private Material offMaterial;
    [SerializeField] private Material onMaterial;

    private void FixedUpdate()
    {
        bool pressed = false;

        // Carried objects are triggers, so they do not count until they are put down.
        foreach (Collider hit in Physics.OverlapBox(transform.position, senseSize * 0.5f, transform.rotation,
                     ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.attachedRigidbody != null) pressed = true;
        }

        SetState(pressed);
    }

    protected override void ShowState(bool on)
    {
        if (plateRenderer != null) plateRenderer.sharedMaterial = on ? onMaterial : offMaterial;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(transform.position, senseSize);
    }
}
