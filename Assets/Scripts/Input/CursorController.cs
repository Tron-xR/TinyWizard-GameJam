using UnityEngine;

/// <summary>
/// Single owner of cursor lock state. Nothing else in the project should touch
/// <see cref="Cursor.lockState"/> or <see cref="Cursor.visible"/>.
///
/// States:
///   Gameplay - locked and hidden, first person aiming
///   Menu     - free and visible, buttons are clickable
///
/// Static by design: cursor state is global, not per-object, and a scene component
/// would be one more serialized reference that could be left unwired.
/// The current mode is tracked so verification can assert it.
/// </summary>
public static class CursorController
{
    public enum Mode
    {
        /// <summary>Locked to the viewport and hidden. Gameplay.</summary>
        Gameplay,

        /// <summary>Free and visible. Main menu, settings, pause.</summary>
        Menu,
    }

    private static Mode _current = Mode.Menu;
    private static bool _applied = false;

    /// <summary>The mode last requested. Gameplay input starts here until told otherwise.</summary>
    public static Mode CurrentMode => _current;

    /// <summary>True when the cursor is locked and hidden.</summary>
    public static bool IsLockedForGameplay =>
        _applied && _current == Mode.Gameplay &&
        Cursor.lockState == CursorLockMode.Locked && !Cursor.visible;

    /// <summary>True when the cursor is free and visible.</summary>
    public static bool IsVisibleForMenu =>
        _applied && _current == Mode.Menu &&
        Cursor.lockState == CursorLockMode.None && Cursor.visible;

    /// <summary>Locks and hides the cursor for gameplay.</summary>
    public static void LockForGameplay() => Apply(Mode.Gameplay);

    /// <summary>Unlocks and shows the cursor for menus and pause.</summary>
    public static void UnlockForMenu() => Apply(Mode.Menu);

    /// <summary>Routes to <see cref="LockForGameplay"/> or <see cref="UnlockForMenu"/>.</summary>
    public static void SetMode(Mode mode) => Apply(mode);

    /// <summary>Re-applies the current mode. Used after a scene load, because the
    /// cursor is not part of scene state and a load does not reset it reliably.</summary>
    public static void Reapply() => Apply(_current);

    private static void Apply(Mode mode)
    {
        _current = mode;

        if (mode == Mode.Gameplay)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        _applied = true;
    }
}
