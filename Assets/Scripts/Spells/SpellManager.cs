using UnityEngine;
using System.Collections.Generic;

public class SpellManager : MonoBehaviour
{
    [Header("Spell List")]
    [SerializeField] private List<SpellBase> spells = new List<SpellBase>();

    [Tooltip("How many spells from the top of the list the player has learned at this level.")]
    [SerializeField] private int unlockedSpells = 3;

    [Header("Mana System")]
    [SerializeField] private bool useMana = false;
    [SerializeField] private float maxMana = 100f;
    [SerializeField] private float manaRegenRate = 10f;

    [Header("References")]
    [SerializeField] private Transform castOrigin;
    [SerializeField] private Animator playerAnimator;

    [Tooltip("Required. The CameraPivot, so spells fly where the player is looking " +
             "instead of where the player body happens to point.")]
    [SerializeField] private Transform castDirectionSource;

    [Header("Aiming")]
    [SerializeField] private float maxAimDistance = 60f;
    [Tooltip("How far off an enemy the crosshair may be and still target it, in metres.")]
    [SerializeField] private float aimAssistRadius = 0.35f;

    public Transform CastOrigin => castOrigin;

    [Header("Input")]
    [SerializeField] private PlayerInputRouter input;

    [Header("Events")]
    public System.Action<int> OnSpellSwitched;
    public System.Action<float> OnManaChanged;
    public System.Action<float> OnCooldownUpdated;

    private int activeSpellIndex = 0;
    private float currentMana;
    private bool warnedMissingDirection;

    public SpellBase ActiveSpell => spells.Count > 0 ? spells[activeSpellIndex] : null;
    public int ActiveSpellIndex => activeSpellIndex;
    public int SpellCount => spells.Count;
    public int UnlockedSpellCount => Mathf.Min(unlockedSpells, spells.Count);
    public float CurrentMana => currentMana;
    public float MaxMana => maxMana;
    public bool HasMana => currentMana > 0f;

    private void OnEnable()
    {
        if (input == null) input = GetComponent<PlayerInputRouter>();

        if (input == null)
        {
            Debug.LogError(
                "[SpellManager] No PlayerInputRouter assigned or present on the same GameObject. " +
                "Spells cannot be cast or switched. Run " +
                "'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera'.", this);
        }
        else
        {
            input.CastSpellPressed += OnCastSpellPressed;
            input.SpellSlotPressed += OnSpellSlotPressed;
        }

        currentMana = maxMana;

        InitializeSpells();
    }

    private void OnDisable()
    {
        if (input == null) return;

        input.CastSpellPressed -= OnCastSpellPressed;
        input.SpellSlotPressed -= OnSpellSlotPressed;
    }

    private void InitializeSpells()
    {
        foreach (SpellBase spell in spells)
        {
            if (spell != null)
                spell.Initialize(this);
        }
    }

    private void Update()
    {
        RegenMana();
    }

    public void SwitchToSpell(int index)
    {
        if (index < 0 || index >= UnlockedSpellCount) return;
        activeSpellIndex = index;
        OnSpellSwitched?.Invoke(activeSpellIndex);
    }

    private void OnSpellSlotPressed(int slotIndex)
    {
        SwitchToSpell(slotIndex);
    }

    private void OnCastSpellPressed()
    {
        if (ActiveSpell == null) return;

        Vector3 origin = castOrigin != null ? castOrigin.position : transform.position;
        Vector3 direction = GetCastDirection();

        if (ActiveSpell.TryCast(origin, direction) && TryGetComponent(out PlayerController body))
            body.Face(direction);
    }

    private Vector3 GetCastDirection()
    {
        if (castDirectionSource != null)
        {
            // From the hand to the aimed point, not parallel to the view, or every shot
            // lands beside the crosshair by the distance between hand and camera.
            Vector3 origin = castOrigin != null ? castOrigin.position : transform.position;
            Vector3 toTarget = GetAimPoint(out _) - origin;
            bool ahead = Vector3.Dot(toTarget, castDirectionSource.forward) > 0.1f;
            return ahead ? toTarget.normalized : castDirectionSource.forward;
        }

        if (!warnedMissingDirection)
        {
            warnedMissingDirection = true;
            Debug.LogError(
                "[SpellManager] No castDirectionSource assigned. Spells will fire along the " +
                "player's facing instead of the camera's look direction. Assign the CameraPivot. " +
                "Run 'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera'.", this);
        }

        Transform fallback = castOrigin != null ? castOrigin : transform;
        return fallback.forward;
    }

    /// <summary>Direction from the cast origin to the point under the crosshair.</summary>
    public Vector3 CastDirection => GetCastDirection();

    /// <summary>
    /// The point under the crosshair, and the enemy there if any. The camera sits behind
    /// the pivot on its forward axis, so a ray from the pivot is the screen centre without
    /// the things between the camera and the player.
    /// </summary>
    public Vector3 GetAimPoint(out EnemyBase target)
    {
        target = null;
        Transform view = castDirectionSource != null ? castDirectionSource : transform;
        Ray ray = new Ray(view.position, view.forward);

        float distance = maxAimDistance;
        foreach (RaycastHit hit in Physics.RaycastAll(ray, maxAimDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= distance || hit.transform.IsChildOf(transform)) continue;
            distance = hit.distance;
            target = hit.collider.GetComponentInParent<EnemyBase>();
        }
        if (target != null) return ray.GetPoint(distance);

        float nearest = distance;
        foreach (RaycastHit hit in Physics.SphereCastAll(ray, aimAssistRadius, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            EnemyBase enemy = hit.collider.GetComponentInParent<EnemyBase>();
            if (enemy == null || hit.distance >= nearest) continue;
            nearest = hit.distance;
            target = enemy;
        }
        return target != null ? target.Center : ray.GetPoint(distance);
    }

    public void TriggerCastAnimation(int spellTypeIndex)
    {
        if (playerAnimator == null) return;

        playerAnimator.SetInteger("SpellType", spellTypeIndex);
        playerAnimator.SetTrigger("CastTrigger");
    }

    private void RegenMana()
    {
        if (!useMana || currentMana >= maxMana) return;

        currentMana = Mathf.Min(maxMana, currentMana + manaRegenRate * Time.deltaTime);
        OnManaChanged?.Invoke(currentMana);
    }

    public void UseMana(float amount)
    {
        if (!useMana) return;

        currentMana = Mathf.Max(0f, currentMana - amount);
        OnManaChanged?.Invoke(currentMana);
    }
}
