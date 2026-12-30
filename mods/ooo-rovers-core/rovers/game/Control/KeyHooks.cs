using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using RenderCore.Input;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The drive keys (docs/rovers/integration.md, "Keys"). Watch movement at Program.OnKey before UI dispatch.
/// The game drops held vehicle keys above 30x. While a switched-on rover with a core is controlled and has a
/// wheel on the ground (or stands parked), its drive keys never reach the thrusters; with every wheel in the air W, S,
/// A, D, Q and E go on to the vehicle too. Main thread.
/// </summary>
internal static class KeyHooks
{
    /// <summary>The keys held now (our record).</summary>
    public static DriveKey Held => Keys.Held;
    private static readonly HeldDriveKeys Keys = new();
    private static RoverInstance? _hudSpinOwner;
    public static DriveKey HudSpin => Keys.HudSpin;

    // A button or a dragged HUD window can own ImGui's keyboard. Only actual typing should suspend driving.
    private static bool FreeCamera => Program.MainViewport.Mode == CameraMode.Free || Program.InputViewport.Mode == CameraMode.Free;

    public static bool CanDrive => !FreeCamera && Program.IsControlledVehicleActive && !Program.IsEditorOpen
        && !Program.ConsoleWindow.IsOpen && !KSA.Kfs.KfsTextBoxWidget.IsTyping && !ImGui.GetIO().WantTextInput;

    // One-shot keys waiting for the next frame: T, X, H, N.
    private static bool _toggle, _zero;
    private static int _steps;

    private static AccessTools.FieldRef<Vehicle, ManualControlInputs>? _inputs;

    // Every thruster flag a drive key can set.
    private const ThrusterMapFlags DriveFlags = ThrusterMapFlags.PitchDown | ThrusterMapFlags.PitchUp | ThrusterMapFlags.YawLeft
        | ThrusterMapFlags.YawRight | ThrusterMapFlags.RollLeft | ThrusterMapFlags.RollRight | ThrusterMapFlags.TranslateForward
        | ThrusterMapFlags.TranslateBackward | ThrusterMapFlags.TranslateDown | ThrusterMapFlags.TranslateUp
        | ThrusterMapFlags.TranslateLeft | ThrusterMapFlags.TranslateRight;

    internal static string? ThrusterFlags(Vehicle vehicle) =>
        _inputs == null ? null : _inputs(vehicle).ThrusterCommandFlags.ToString();

    public static void Resolve() => _inputs = AccessTools.FieldRefAccess<Vehicle, ManualControlInputs>("_manualControlInputs");

    /// <summary>Forgets every held key (control lost, another vehicle, keyboard taken by a text field).</summary>
    public static void Clear()
    {
        Keys.Clear();
        _hudSpinOwner = null;
        _toggle = _zero = false;
        _steps = 0;
    }

    /// <summary>The spin shortcuts take the same movement keys as J/L, but only while the HUD is available.</summary>
    public static bool CanHudSpin(RoverInstance rover) => Program.DrawUI && Universe.SimulationSpeed > 0 && CanDrive
        && RoverControl.Taking(rover.Vehicle) is { On: true, InAir: false } taking && ReferenceEquals(taking.Rover, rover);

    public static bool HoldHudSpin(RoverInstance rover, DriveKey direction, bool pressed)
    {
        if (!CanHudSpin(rover)) return false;
        if (pressed && (direction is DriveKey.SpinLeft or DriveKey.SpinRight))
        {
            _hudSpinOwner = rover;
            Keys.SetHudSpin(direction);
        }
        return ReferenceEquals(_hudSpinOwner, rover) && Keys.HudSpin == direction;
    }

    public static void ClearHudSpin()
    {
        _hudSpinOwner = null;
        Keys.SetHudSpin(DriveKey.None);
    }

    /// <summary>Clear before processing inputs even on frames where the HUD will not be drawn.</summary>
    public static void RefreshHudSpin()
    {
        if (_hudSpinOwner is { } rover && (!CanHudSpin(rover) || !ImGui.IsMouseDown(ImGuiMouseButton.Left)))
            ClearHudSpin();
    }

    /// <summary>The one-shot keys pressed since the last call: T, X, and H minus N.</summary>
    public static (bool Toggle, bool Zero, int Steps) TakeOneShots()
    {
        var result = (_toggle, _zero, _steps);
        _toggle = _zero = false;
        _steps = 0;
        return result;
    }

    public static void BeforeFocus(GlfwFocusEvent focusEvent)
    {
        if (focusEvent == GlfwFocusEvent.LostFocus)
        {
            Clear();
            CrabAssist.Clear();
        }
    }

    /// <summary>Observe both edges before KSA checks ImGui capture. Always leave the event to KSA and its UI.</summary>
    public static void BeforeWindowKey(GlfwWindow window, GlfwKey key, GlfwKeyAction action, GlfwModifier mods)
    {
        try
        {
            if (action == GlfwKeyAction.Release)
            {
                Keys.Release((int)key);
                return;
            }
            if (action != GlfwKeyAction.Press || Program.ControlledVehicle is not { } vehicle
                || RoverControl.Taking(vehicle) is not { On: true, InAir: false } || !CanDrive) return;
            if (key == GlfwKey.LeftShift)
            {
                Keys.Press((int)key, DriveKey.Fast);
                return;
            }
            if (key is GlfwKey.Space or GlfwKey.T or GlfwKey.X or GlfwKey.H or GlfwKey.N) return;
            var input = new GlfwKeyEvent(window, action, key, mods);
            DriveKey command = Movement(input);
            // KSA matches modifiers exactly. Prefer a bound chord, then allow our boost with a plain movement key.
            if (command == DriveKey.None && (mods & GlfwModifier.Shift) != 0 && (Held & DriveKey.Fast) != 0)
                command = Movement(new GlfwKeyEvent(window, action, key, mods & ~GlfwModifier.Shift));
            if (command != DriveKey.None) Keys.Press((int)key, command);
        }
        catch (Exception ex)
        {
            RoverControl.Fault(ex);
        }
    }

    private static DriveKey Movement(GlfwKeyEvent input)
    {
        foreach (var (action, key) in Bound)
            if (Input.Matches(in input, action)) return key;
        return DriveKey.None;
    }

    /// <summary>Prefix on <c>Vehicle.OnKey</c>: false (and handled) when the key drives the rover.</summary>
    public static bool BeforeOnKey(Vehicle __instance, GlfwKeyEvent keyEvent, ref bool __result)
    {
        try
        {
            if (FreeCamera || keyEvent.IsMouse || keyEvent.Action == GlfwKeyAction.Repeat) return true;
            if (RoverControl.Taking(__instance) is not { InAir: false } taking) return true;
            bool press = keyEvent.Action == GlfwKeyAction.Press;
            // Direct keys.
            switch (keyEvent.Key)
            {
                case GlfwKey.T:
                    if (press) _toggle = true;
                    return Handled(ref __result);
                case GlfwKey.LeftShift:
                    return true;
            }
            if (!taking.On) return true;
            switch (keyEvent.Key)
            {
                case GlfwKey.Space:
                    if (press) Keys.Press((int)keyEvent.Key, DriveKey.Brake);
                    return Handled(ref __result);
                case GlfwKey.X:
                    if (press) _zero = true;
                    return Handled(ref __result);
                case GlfwKey.H:
                    if (press) _steps++;
                    return Handled(ref __result);
                case GlfwKey.N:
                    if (press) _steps--;
                    return Handled(ref __result);
            }
            // Always pass movement releases to clear any thruster flag the craft took in the air.
            if (press && Keys.Has((int)keyEvent.Key)) return Handled(ref __result);
        }
        catch (Exception ex)
        {
            RoverControl.Fault(ex);
        }
        return true;
    }

    /// <summary>Prefix on <c>Vehicle.ProcessInput</c> (a test's <c>vehicle.input</c>, and keys the vehicle took): the same by action.</summary>
    public static bool BeforeProcessInput(Vehicle __instance, InputAction action, GlfwKeyAction keyAction)
    {
        try
        {
            if (FreeCamera || keyAction == GlfwKeyAction.Repeat || RoverControl.Taking(__instance) is not { } taking) return true;
            bool press = keyAction == GlfwKeyAction.Press;
            if (taking.InAir)
            {
                // The craft takes the event, but an action held at takeoff can end before landing.
                if (!press)
                {
                    if (action == InputAction.Sprint) Keys.Action(DriveKey.Fast, false);
                    if (action == InputAction.CameraUp) Keys.Action(DriveKey.Brake, false);
                    foreach (var (bound, key) in Bound) if (bound == action) Keys.Action(key, false);
                }
                return true;
            }
            switch (action)
            {
                case InputAction.ToggleStabilization:
                    if (press) _toggle = true;
                    return false;
                case InputAction.Sprint:
                    Keys.Action(DriveKey.Fast, press);
                    return false;
            }
            if (!taking.On) return true;
            switch (action)
            {
                case InputAction.CameraUp:
                    Keys.Action(DriveKey.Brake, press);
                    return false;   // Space does not stage
                case InputAction.MainEngineShutdown:
                    if (press) _zero = true;
                    return false;
                case InputAction.TranslateForward:
                    if (press) _steps++;
                    return false;
                case InputAction.TranslateBackward:
                    if (press) _steps--;
                    return false;
            }
            foreach (var (bound, key) in Bound)
            {
                if (bound != action) continue;
                Keys.Action(key, press);
                return !press;
            }
        }
        catch (Exception ex)
        {
            RoverControl.Fault(ex);
        }
        return true;
    }

    /// <summary>Prefix on <c>Vehicle.PrepareWorker</c>: a driven rover's drive keys never reach its thrusters.</summary>
    public static void BeforePrepareWorker(Vehicle __instance)
    {
        try
        {
            if (_inputs == null || RoverControl.Taking(__instance) is not { On: true, InAir: false }) return;
            ref ManualControlInputs inputs = ref _inputs(__instance);
            inputs.ThrusterCommandFlags &= ~DriveFlags;
        }
        catch (Exception ex)
        {
            RoverControl.Fault(ex);
        }
    }

    // The player's own bindings for the game's actions (integration.md, "Keys").
    private static readonly (InputAction, DriveKey)[] Bound =
    [
        (InputAction.Forward, DriveKey.Up), (InputAction.Backward, DriveKey.Down),
        (InputAction.Left, DriveKey.Left), (InputAction.Right, DriveKey.Right),
        (InputAction.RollLeft, DriveKey.CrabLeft), (InputAction.RollRight, DriveKey.CrabRight),
        (InputAction.TranslateLeft, DriveKey.SpinLeft), (InputAction.TranslateRight, DriveKey.SpinRight),
        (InputAction.TranslateDown, DriveKey.Lower), (InputAction.TranslateUp, DriveKey.Higher),
    ];

    private static bool Handled(ref bool result)
    {
        result = true;
        return false;
    }
}
