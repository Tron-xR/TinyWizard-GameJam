using UnityEngine;
using UnityEngine.UI;

/// <summary>Marks where spells land, and changes colour when an enemy is targeted.</summary>
public class CrosshairUI : MonoBehaviour
{
    [SerializeField] private SpellManager spells;
    [SerializeField] private Color idleColor = Color.white;
    [SerializeField] private Color targetColor = new Color(1f, 0.25f, 0.2f);

    private Image[] marks;

    private void Awake()
    {
        marks = GetComponentsInChildren<Image>();
    }

    private void LateUpdate()
    {
        if (spells == null) return;

        spells.GetAimPoint(out EnemyBase target);
        foreach (Image mark in marks) mark.color = target != null ? targetColor : idleColor;
    }
}
