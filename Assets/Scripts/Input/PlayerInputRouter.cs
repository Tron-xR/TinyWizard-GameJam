using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The single gameplay input abstraction. Translates Input System actions into
/// plain C# state and events, and nothing else.
///
/// Layering (do not invert):
///
///     Input Actions -> PlayerInputRouter -> PlayerController
///                                     \-> ThirdPersonCamera
///                                     \-> SpellManager / InteractionController
///                                     \-> PauseManager
///
/// Rules this class obeys:
///   * It produces no gameplay behaviour. No movement, no camera, no cursor, no UI.
///   * Consumers never see an InputAction, so gameplay code cannot couple itself
///     to the Input System binding layout.
///   * Required references are never resolved by scene-wide searching. A missing
///     reference is logged once and disables this subsystem; the static validator
///     is expected to catch it.
///
/// Pause: the actions are driven by Input System callbacks, which are pumped by the
/// input system itself and are therefore unaffected by Time.timeScale. That is why
/// Esc still works while the game is paused. <see cref="SetGameplayInputEnabled"/>
/// disables every gameplay action except Pause for the same reason.
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class PlayerInputRouter : MonoBehaviour
{
    public const string GameplayActionMap = "Player";

    private const string MoveAction = "Move";
    private const string LookAction = "Look";
    private const string ZoomAction = "Zoom";
    private const string JumpAction = "Jump";
    private const string SprintAction = "Sprint";
    private const string InteractAction = "Interact";
    private const string CastSpellAction = "CastSpell";
    private const string PauseAction = "Pause";
    private const string SpellSlot1Action = "SpellSlot1";
    private const string SpellSlot2Action = "SpellSlot2";
    private const string SpellSlot3Action = "SpellSlot3";

    [Header("Input Actions Asset")]
    [Tooltip("PlayerInput that owns the action asset. Must be on the same GameObject.")]
    [SerializeField] private PlayerInput playerInput;

    [Tooltip("Action map holding the gameplay actions.")]
    [SerializeField] private string actionMapName = GameplayActionMap;

    [Header("Diagnostics")]
    [SerializeField] private bool logBindingSummary = false;

    // ===== CONTINUOUS STATE =====

    /// <summary>WASD / left stick, Vector2 in [-1,1].</summary>
    public Vector2 MoveInput { get; private set; }

    /// <summary>Mouse delta / right stick.</summary>
    public Vector2 LookInput { get; private set; }

    /// <summary>
    /// True when <see cref="LookInput"/> is pointer travel for this frame, false when it
    /// is a held stick position.
    /// </summary>
    public bool LookIsPointerDelta { get; private set; }

    /// <summary>Mouse wheel axis. Consumed by the camera for zoom.</summary>
    public float ZoomInput { get; private set; }

    /// <summary>True while sprint is held.</summary>
    public bool SprintHeld { get; private set; }

    // ===== ONE-SHOT EVENTS =====

    public event Action JumpPressed;
    public event Action InteractPressed;
    public event Action CastSpellPressed;
    public event Action PausePressed;
    public event Action<int> SpellSlotPressed;

    private InputActionMap map;
    private InputAction moveAction;
    private InputAction lookAction;
    private InputAction zoomAction;
    private InputAction jumpAction;
    private InputAction sprintAction;
    private InputAction interactAction;
    private InputAction castSpellAction;
    private InputAction pauseAction;
    private InputAction slot1Action;
    private InputAction slot2Action;
    private InputAction slot3Action;

    /// <summary>Every action except Pause, so pausing can disable input without losing Esc.</summary>
    private InputAction[] gameplayActions;

    private bool initialised;
    private bool gameplayInputEnabled = true;
    private const float JumpBufferSeconds = 0.15f;
    private float jumpQueuedAt = float.NegativeInfinity;

    /// <summary>True when the router resolved its action asset successfully.</summary>
    public bool IsReady => initialised;

    /// <summary>True while gameplay actions are accepting input.</summary>
    public bool GameplayInputEnabled => gameplayInputEnabled;

    private void OnEnable()
    {
        if (playerInput == null) playerInput = GetComponent<PlayerInput>();

        if (playerInput == null)
        {
            Fail("no PlayerInput component assigned or present on the same GameObject");
            return;
        }

        if (playerInput.actions == null)
        {
            Fail($"PlayerInput has no actions asset. Assign 'Assets/InputSystem_Actions.inputactions'.");
            return;
        }

        if (!TryResolveActions())
        {
            Fail("required gameplay action missing from the action asset");
            return;
        }

        Subscribe();
        EnableAllActions();
        initialised = true;

        if (logBindingSummary) LogBindings();
    }

    private void OnDisable()
    {
        Unsubscribe();
        initialised = false;
        ResetState();
    }

    // ==================================================================
    // RESOLUTION
    // ==================================================================

    private bool TryResolveActions()
    {
        map = playerInput.actions.FindActionMap(actionMapName, throwIfNotFound: false);
        if (map == null) return false;

        moveAction = Find(MoveAction);
        lookAction = Find(LookAction);
        zoomAction = Find(ZoomAction);
        jumpAction = Find(JumpAction);
        sprintAction = Find(SprintAction);
        interactAction = Find(InteractAction);
        castSpellAction = Find(CastSpellAction);
        pauseAction = Find(PauseAction);
        slot1Action = Find(SpellSlot1Action);
        slot2Action = Find(SpellSlot2Action);
        slot3Action = Find(SpellSlot3Action);

        gameplayActions = new[]
        {
            moveAction, lookAction, zoomAction, jumpAction, sprintAction,
            interactAction, castSpellAction, slot1Action, slot2Action, slot3Action,
        };

        // A null here means the asset is missing an action, which is a wiring bug the
        // static validator reports. Never guess a substitute binding.
        foreach (InputAction action in gameplayActions)
            if (action == null) return false;

        return pauseAction != null;
    }

    private InputAction Find(string actionName)
    {
        return map.FindAction(actionName, throwIfNotFound: false);
    }

    private void Fail(string reason)
    {
        if (initialised) Unsubscribe();
        initialised = false;
        Debug.LogError(
            $"[PlayerInputRouter] Disabled. {reason}. Gameplay input is unavailable. " +
            $"Run 'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera' " +
            $"and 'Tiny Wizard/Verify Vertical Slice' to resolve this.", this);
        enabled = false;
    }

    // ==================================================================
    // ENABLE / DISABLE
    // ==================================================================

    private void EnableAllActions()
    {
        // PlayerInput normally enables its default map, but doing it here makes the
        // router independent of component ordering within this GameObject.
        foreach (InputAction action in gameplayActions) action.Enable();
        pauseAction.Enable();
    }

    /// <summary>
    /// Enables or disables every gameplay action. Pause is deliberately left enabled
    /// so the player can always un-pause. State is cleared on disable so a stale
    /// MoveInput cannot keep the player sliding.
    /// </summary>
    public void SetGameplayInputEnabled(bool value)
    {
        if (!initialised || value == gameplayInputEnabled) return;

        gameplayInputEnabled = value;

        foreach (InputAction action in gameplayActions)
        {
            if (value) action.Enable();
            else action.Disable();
        }

        if (!value) ResetState();
    }

    private void ResetState()
    {
        MoveInput = Vector2.zero;
        LookInput = Vector2.zero;
        ZoomInput = 0f;
        SprintHeld = false;
        jumpQueuedAt = float.NegativeInfinity;
    }

    // ==================================================================
    // SUBSCRIPTIONS
    // ==================================================================

    private void Subscribe()
    {
        moveAction.performed += OnMove;
        moveAction.canceled += OnMoveCanceled;

        lookAction.performed += OnLook;
        lookAction.canceled += OnLookCanceled;

        zoomAction.performed += OnZoom;
        zoomAction.canceled += OnZoomCanceled;

        sprintAction.performed += OnSprint;
        sprintAction.canceled += OnSprintCanceled;

        jumpAction.performed += OnJump;
        interactAction.performed += OnInteract;
        castSpellAction.performed += OnCastSpell;
        pauseAction.performed += OnPause;

        slot1Action.performed += OnSlot1;
        slot2Action.performed += OnSlot2;
        slot3Action.performed += OnSlot3;
    }

    private void Unsubscribe()
    {
        if (moveAction != null)
        {
            moveAction.performed -= OnMove;
            moveAction.canceled -= OnMoveCanceled;
        }
        if (lookAction != null)
        {
            lookAction.performed -= OnLook;
            lookAction.canceled -= OnLookCanceled;
        }
        if (zoomAction != null)
        {
            zoomAction.performed -= OnZoom;
            zoomAction.canceled -= OnZoomCanceled;
        }
        if (sprintAction != null)
        {
            sprintAction.performed -= OnSprint;
            sprintAction.canceled -= OnSprintCanceled;
        }
        if (jumpAction != null) jumpAction.performed -= OnJump;
        if (interactAction != null) interactAction.performed -= OnInteract;
        if (castSpellAction != null) castSpellAction.performed -= OnCastSpell;
        if (pauseAction != null) pauseAction.performed -= OnPause;
        if (slot1Action != null) slot1Action.performed -= OnSlot1;
        if (slot2Action != null) slot2Action.performed -= OnSlot2;
        if (slot3Action != null) slot3Action.performed -= OnSlot3;
    }

    // ==================================================================
    // CALLBACKS
    // ==================================================================

    private void OnMove(InputAction.CallbackContext ctx) => MoveInput = ctx.ReadValue<Vector2>();
    private void OnMoveCanceled(InputAction.CallbackContext ctx) => MoveInput = Vector2.zero;

    private void OnLook(InputAction.CallbackContext ctx)
    {
        LookInput = ctx.ReadValue<Vector2>();
        LookIsPointerDelta = ctx.control.device is Pointer;
    }

    private void OnLookCanceled(InputAction.CallbackContext ctx) => LookInput = Vector2.zero;

    private void OnZoom(InputAction.CallbackContext ctx) => ZoomInput = ctx.ReadValue<float>();
    private void OnZoomCanceled(InputAction.CallbackContext ctx) => ZoomInput = 0f;

    private void OnSprint(InputAction.CallbackContext ctx) => SprintHeld = true;
    private void OnSprintCanceled(InputAction.CallbackContext ctx) => SprintHeld = false;

    private void OnJump(InputAction.CallbackContext ctx)
    {
        // Queued rather than fired directly so a consumer in FixedUpdate cannot miss a
        // press that landed between physics steps.
        jumpQueuedAt = Time.time;
        JumpPressed?.Invoke();
    }

    private void OnInteract(InputAction.CallbackContext ctx) => InteractPressed?.Invoke();
    private void OnCastSpell(InputAction.CallbackContext ctx) => CastSpellPressed?.Invoke();
    private void OnPause(InputAction.CallbackContext ctx) => PausePressed?.Invoke();

    private void OnSlot1(InputAction.CallbackContext ctx) => SpellSlotPressed?.Invoke(0);
    private void OnSlot2(InputAction.CallbackContext ctx) => SpellSlotPressed?.Invoke(1);
    private void OnSlot3(InputAction.CallbackContext ctx) => SpellSlotPressed?.Invoke(2);

    /// <summary>
    /// Returns true once per jump press and clears it. Call from FixedUpdate. A press
    /// older than the buffer is dropped, so one made high in the air does not fire on
    /// landing.
    /// Preferred over the <see cref="JumpPressed"/> event for physics-timed actions.
    /// </summary>
    public bool ConsumeJump()
    {
        bool fresh = Time.time - jumpQueuedAt <= JumpBufferSeconds;
        jumpQueuedAt = float.NegativeInfinity;
        return fresh;
    }

    // ==================================================================
    // VERIFICATION SEAM
    // ==================================================================
    //
    // The binding -> action leg cannot be driven from the headless runner.
    // InputSystem.AddDevice<Keyboard>() binds to the real platform input, so the
    // dynamic update overwrites queued synthetic state with whatever the hardware
    // actually reports, which in a batchmode session is "nothing pressed". Manual
    // pumping does apply the state but never evaluates actions, so a queued key press
    // leaves every action at zero and every consumer idle. That failure is
    // indistinguishable from a broken binding, which is how it was first misread.
    //
    // The asset side of that leg is covered instead by two things: the static binding
    // checks in VerticalSliceInspector, and a live control-resolution check in the
    // runtime harness. What these entry points cover is everything downstream of the
    // action, which is where the rewrite actually lives: the router -> PlayerController
    // -> ThirdPersonCamera -> CameraShake chain, and router -> PauseManager.
    //
    // Each one routes through the same private handler the action callback uses, so a
    // test exercises the production path rather than a parallel copy of it. They are
    // internal so no gameplay code can reach them by accident, and they add no new
    // state: if the handler changes, these change with it.

    internal void InjectMove(Vector2 value) => MoveInput = value;
    internal void InjectLook(Vector2 value, bool pointer = false)
    {
        LookInput = value;
        LookIsPointerDelta = pointer;
    }

    internal void InjectZoom(float value) => ZoomInput = value;
    internal void InjectSprint(bool value) => SprintHeld = value;

    internal void InjectJump() => OnJump(default);
    internal void InjectInteract() => OnInteract(default);
    internal void InjectCastSpell() => OnCastSpell(default);
    internal void InjectPause() => OnPause(default);
    internal void InjectSpellSlot(int index) => SpellSlotPressed?.Invoke(index);

    // ==================================================================
    // DIAGNOSTICS
    // ==================================================================

    private void LogBindings()
    {
        Debug.Log($"[PlayerInputRouter] map '{actionMapName}' from '{playerInput.actions.name}'", this);
        foreach (InputAction action in map.actions)
        {
            int count = action.bindings.Count;
            if (count == 0)
            {
                Debug.LogWarning($"[PlayerInputRouter]   {action.name}: NO BINDINGS", this);
                continue;
            }

            foreach (InputBinding binding in action.bindings)
            {
                if (binding.isComposite) continue;
                Debug.Log($"[PlayerInputRouter]   {action.name}: {binding.path}", this);
            }
        }
    }
}
