using Brutal.GlfwApi;
using HarmonyLib;
using KSA;
using RenderCore.Input;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The drive keys (docs/rovers/integration.md, "Keys"; "Hooks" rows for <c>Vehicle.OnKey</c> and
/// <c>Vehicle.PrepareWorker</c>). Keys reach the controlled vehicle through <c>Vehicle.OnKey</c>, a test's
/// <c>vehicle.input</c> through <c>Vehicle.ProcessInput</c>; both are read here into our own record of held keys,
/// because the game drops held vehicle keys above 30x. While a switched-on rover with a core is controlled and has a
/// wheel on the ground (or stands parked), its drive keys never reach the thrusters; with every wheel in the air W, S,
/// A, D, Q and E go on to the vehicle too. Main thread.
/// </summary>
internal static class KeyHooks
{
    /// <summary>The keys held now (our record).</summary>
    public static DriveKey Held { get; private set; }

    // One-shot keys waiting for the next frame: T, X, H, N.
    private static bool _toggle, _zero;
    private static int _steps;

    private static AccessTools.FieldRef<Vehicle, ManualControlInputs>? _inputs;

    // Every thruster flag a drive key can set.
    private const ThrusterMapFlags DriveFlags = ThrusterMapFlags.PitchDown | ThrusterMapFlags.PitchUp | ThrusterMapFlags.YawLeft
        | ThrusterMapFlags.YawRight | ThrusterMapFlags.RollLeft | ThrusterMapFlags.RollRight | ThrusterMapFlags.TranslateForward
        | ThrusterMapFlags.TranslateBackward | ThrusterMapFlags.TranslateDown | ThrusterMapFlags.TranslateUp
        | ThrusterMapFlags.TranslateLeft | ThrusterMapFlags.TranslateRight;

    public static void Resolve() => _inputs = AccessTools.FieldRefAccess<Vehicle, ManualControlInputs>("_manualControlInputs");

    /// <summary>Forgets every held key (control lost, another vehicle, keyboard taken by a text field).</summary>
    public static void Clear()
    {
        Held = DriveKey.None;
        _toggle = _zero = false;
        _steps = 0;
    }

    /// <summary>The one-shot keys pressed since the last call: T, X, and H minus N.</summary>
    public static (bool Toggle, bool Zero, int Steps) TakeOneShots()
    {
        var result = (_toggle, _zero, _steps);
        _toggle = _zero = false;
        _steps = 0;
        return result;
    }

    /// <summary>Prefix on <c>Vehicle.OnKey</c>: false (and handled) when the key drives the rover.</summary>
    public static bool BeforeOnKey(Vehicle __instance, GlfwKeyEvent keyEvent, ref bool __result)
    {
        try
        {
            if (keyEvent.IsMouse || keyEvent.Action == GlfwKeyAction.Repeat) return true;
            if (RoverControl.Taking(__instance) is not { } taking) return true;
            bool press = keyEvent.Action == GlfwKeyAction.Press;
            // In the air every key is the craft's; a release still clears what the rover held.
            if (taking.InAir)
            {
                if (!press) foreach (var (action, key) in Bound) if (Input.Matches(in keyEvent, action)) Set(key, false);
                return true;
            }
            // Direct keys.
            switch (keyEvent.Key)
            {
                case GlfwKey.T:
                    if (press) _toggle = true;
                    return Handled(ref __result);
                case GlfwKey.LeftShift:
                    Set(DriveKey.Fast, press);
                    return true;
            }
            if (!taking.On) return true;
            switch (keyEvent.Key)
            {
                case GlfwKey.Space:
                    Set(DriveKey.Brake, press);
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
            foreach (var (action, key) in Bound)
            {
                if (!Input.Matches(in keyEvent, action)) continue;
                Set(key, press);
                // A release always goes on, so a flag the vehicle took in the air is cleared.
                if (!press || (taking.InAir && key <= DriveKey.CrabRight)) return true;
                return Handled(ref __result);
            }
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
            if (keyAction == GlfwKeyAction.Repeat || RoverControl.Taking(__instance) is not { } taking) return true;
            bool press = keyAction == GlfwKeyAction.Press;
            if (taking.InAir)
            {
                if (!press) foreach (var (bound, key) in Bound) if (bound == action) Set(key, false);
                return true;
            }
            switch (action)
            {
                case InputAction.ToggleStabilization:
                    if (press) _toggle = true;
                    return false;
                case InputAction.Sprint:
                    Set(DriveKey.Fast, press);
                    return false;
            }
            if (!taking.On) return true;
            switch (action)
            {
                case InputAction.CameraUp:
                    Set(DriveKey.Brake, press);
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
                Set(key, press);
                return !press || (taking.InAir && key <= DriveKey.CrabRight);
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

    private static void Set(DriveKey key, bool press) => Held = press ? Held | key : Held & ~key;

    private static bool Handled(ref bool result)
    {
        result = true;
        return false;
    }
}
