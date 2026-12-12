using System;
using System.Diagnostics;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.FloatyMcFloatface.Core;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>
/// The window's RCS puff buttons: while one is held, the chosen Floaty vessel's RCS translates it that way (as the
/// seated kittens see it), so what floats in the cabin drifts. Fires through the flight computer as the translation
/// keys do, and leaves its settings as it found them.
/// </summary>
/// <remarks>
/// <para>The window (every frame a button is held) and the harness only ask, with a time the puff lasts until.
/// A prefix on <c>Universe.ExecuteNextVehicleSolvers</c> decides, before the game copies each vessel's manual inputs
/// for its physics step: it picks the translate flag in the flight computer's control frame
/// (<c>FlightComputer.Ctrl2Asmb</c>), from the kittens' direction carried through the pod part's place in the vessel,
/// and for the puff switches the flight computer's RCS on and its manual thrust mode to Direct (fire for as long as
/// held, not 0.15 s pulses). Both settings go back to what they were in the step the puff ends.</para>
/// <para>A postfix on <c>Vehicle.PrepareWorker</c> ORs the flag into the copy of the manual inputs the physics
/// step reads (<c>VehicleUpdateState.ManualControlInputs</c>, where the H, N, I, K, J and L keys' flags land), so the
/// player's own held keys are never touched. Writing the vessel's own inputs instead does not work: PrepareWorker
/// clears them for the controlled vessel while ImGui wants the keyboard.</para>
/// </remarks>
internal sealed class RcsPuffer
{
    /// <summary>How long one frame of a held button keeps the RCS firing: a little more than a frame, so a held
    /// button fires without gaps and a click still gives a short puff.</summary>
    public const double UiHoldSeconds = 0.12;

    /// <summary>The longest puff the harness may ask for.</summary>
    public const double MaxSeconds = 10.0;

    private static readonly AccessTools.FieldRef<Vehicle, VehicleUpdateState>? Worker =
        typeof(Vehicle).GetField("_threadWorkerUpdateState", BindingFlags.Instance | BindingFlags.NonPublic) != null
            ? AccessTools.FieldRefAccess<Vehicle, VehicleUpdateState>("_threadWorkerUpdateState")
            : null;

    private static MethodInfo? _target;
    private static MethodInfo? _prepare;
    private static RcsPuffer? _instance;
    private static bool _faultLogged;

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private Vehicle? _wantPod;
    private PuffDirection _wantDirection;
    private double _until;

    private Vehicle? _firing;
    private ThrusterMapFlags _applied;
    private FlightComputerRCSMode _savedRcs;
    private FlightComputerManualThrustMode _savedThrustMode;

    /// <summary>Whether the puff hook is in place.</summary>
    public static bool IsAvailable => Worker != null && _instance != null;

    /// <summary>The vessel firing now, or null.</summary>
    public Vehicle? Firing => _firing;

    /// <summary>The direction firing now (meaningful while <see cref="Firing"/> is set).</summary>
    public PuffDirection Direction => _wantDirection;

    /// <summary>The translate flag firing now.</summary>
    public ThrusterMapFlags Flag => _applied;

    /// <summary>Puffs started since the game started (for the harness).</summary>
    public int PuffCount { get; private set; }

    /// <summary>Physics steps that fired (for the harness).</summary>
    public long FiredSteps { get; private set; }

    /// <summary>Why the last puff did not fire, or empty.</summary>
    public string Problem { get; private set; } = "";

    public void Apply(Harmony harmony)
    {
        if (Worker == null)
            throw new MissingFieldException("KSA.Vehicle._threadWorkerUpdateState not found");
        _target = AccessTools.Method(typeof(Universe), nameof(Universe.ExecuteNextVehicleSolvers))
                  ?? throw new MissingMethodException("KSA.Universe.ExecuteNextVehicleSolvers not found");
        _prepare = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.PrepareWorker))
                   ?? throw new MissingMethodException("KSA.Vehicle.PrepareWorker not found");
        harmony.Patch(_target, prefix: new HarmonyMethod(typeof(RcsPuffer), nameof(BeforeVehicleSolvers)));
        harmony.Patch(_prepare, postfix: new HarmonyMethod(typeof(RcsPuffer), nameof(AfterPrepareWorker)));
        _instance = this;
    }

    public void Remove(Harmony harmony)
    {
        _until = 0;
        try { Stop(); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: RCS puff stop: {ex.Message}"); }
        if (_target != null)
            harmony.Unpatch(_target, HarmonyPatchType.Prefix, harmony.Id);
        if (_prepare != null)
            harmony.Unpatch(_prepare, HarmonyPatchType.Postfix, harmony.Id);
        _target = null;
        _prepare = null;
        _instance = null;
    }

    /// <summary>Whether this vessel has RCS thrusters at all.</summary>
    public static bool HasRcs(Vehicle vehicle) => vehicle.FlightComputer?.VehicleConfig?.HasRcs == true;

    /// <summary>False while the comms rules lock the vessel's translation out: since KSA 2026.12.7.6067 a vessel
    /// flown by a probe (no kitten able to fly) that has lost its signal, with the Require Signal rule on, keeps
    /// attitude control or only its uploaded burns (<c>Vehicle.Authority</c> <c>AttitudeOnly</c> or
    /// <c>UploadedBurnsOnly</c>), and the game refuses the translation keys
    /// (<c>Vehicle.ControlsLockout.AlertIfTranslateThrusterLockedOut</c>). The puff follows that rule. A vessel with
    /// no control at all (<c>ControlAuthority.None</c>, such as an uncrewed pod without a probe core) still puffs,
    /// as before that build: the harness's test vehicles spawn uncrewed.</summary>
    public static bool CanTranslate(Vehicle vehicle) =>
        vehicle.Authority is not (ControlAuthority.AttitudeOnly or ControlAuthority.UploadedBurnsOnly);

    /// <summary>Why <see cref="CanTranslate"/> is false, for the window and the harness.</summary>
    public static string NoControlText(Vehicle vehicle) =>
        $"{vehicle.Id} has no signal: its probe keeps attitude control only, so it cannot translate.";

    /// <summary>Keep <paramref name="pod"/> puffing <paramref name="direction"/> for <paramref name="seconds"/> more
    /// (the window calls this every frame its button is held).</summary>
    public void Hold(Vehicle pod, PuffDirection direction, double seconds = UiHoldSeconds)
    {
        _wantPod = pod;
        _wantDirection = direction;
        _until = Now + Math.Clamp(seconds, 0.0, MaxSeconds);
    }

    /// <summary>Stop at the next physics step.</summary>
    public void Release() => _until = 0;

    private double Now => _clock.Elapsed.TotalSeconds;

    private static void BeforeVehicleSolvers()
    {
        var puffer = _instance;
        if (puffer == null)
            return;
        try
        {
            puffer.Step();
        }
        catch (Exception ex)
        {
            puffer._until = 0;
            puffer.Problem = "Failed: " + ex.Message;
            if (_faultLogged)
                return;
            _faultLogged = true;
            Console.WriteLine($"floaty-mcfloatface: RCS puff hook failed (logged once): {ex}");
        }
    }

    /// <summary>After the game copied <paramref name="__instance"/>'s manual inputs for the physics step: adds the
    /// puff's flag to the copy.</summary>
    private static void AfterPrepareWorker(Vehicle __instance)
    {
        var puffer = _instance;
        if (puffer == null || puffer._applied == ThrusterMapFlags.None || !ReferenceEquals(__instance, puffer._firing))
            return;
        if (Worker!(__instance) is { } state)
            state.ManualControlInputs.ThrusterCommandFlags |= puffer._applied;
    }

    /// <summary>The thruster flags the vessel's last physics step read (for the harness).</summary>
    public static ThrusterMapFlags WorkerFlags(Vehicle vehicle) =>
        Worker?.Invoke(vehicle)?.ManualControlInputs.ThrusterCommandFlags ?? ThrusterMapFlags.None;

    private void Step()
    {
        var pod = _wantPod is { IsDisposed: false } p && Now < _until ? p : null;
        if (_firing != null && !ReferenceEquals(_firing, pod))
            Stop();
        if (pod == null)
            return;
        string? refusal = null;
        if (pod.FlightComputer == null || !HasRcs(pod))
            refusal = $"{pod.Id} has no RCS thrusters.";
        else if (!CanTranslate(pod))
            refusal = NoControlText(pod);
        if (refusal != null || pod.FlightComputer is not { } computer || Pods.FindPod(pod) is not { } podPart)
        {
            // The signal can go mid-puff: stop at once.
            if (_firing != null)
                Stop();
            if (refusal != null)
                Problem = refusal;
            _until = 0;
            return;
        }
        if (_firing == null)
        {
            _savedRcs = computer.RCSMode;
            _savedThrustMode = computer.ManualThrustMode;
            _firing = pod;
            PuffCount++;
            Problem = "";
        }
        computer.RCSMode = FlightComputerRCSMode.Enabled;
        computer.ManualThrustMode = FlightComputerManualThrustMode.Direct;

        _applied = FlagFor(computer, podPart, _wantDirection);
        FiredSteps++;
    }

    /// <summary>Stops adding the flag and gives the firing vessel's flight computer back its settings.</summary>
    private void Stop()
    {
        var vehicle = _firing;
        _firing = null;
        _applied = ThrusterMapFlags.None;
        if (vehicle == null || vehicle.IsDisposed)
            return;
        if (vehicle.FlightComputer is { } computer)
        {
            computer.RCSMode = _savedRcs;
            computer.ManualThrustMode = _savedThrustMode;
        }
    }

    /// <summary>The translate flag that pushes the vessel <paramref name="direction"/> as the kittens see it.</summary>
    private static ThrusterMapFlags FlagFor(FlightComputer computer, Part podPart, PuffDirection direction)
    {
        var (x, y, z) = Puff.PodVector(direction);
        var asmb = new double3(x, y, z).Transform(podPart.Asmb2VehicleAsmb);
        var ctrl = asmb.Transform(doubleQuat.Inverse(computer.Ctrl2Asmb));
        var (axis, sign) = Puff.DominantAxis(ctrl.X, ctrl.Y, ctrl.Z);
        // ThrusterController.ComputeControlMap: forward +X, right +Y, down +Z of the control frame.
        return axis switch
        {
            0 => sign > 0 ? ThrusterMapFlags.TranslateForward : ThrusterMapFlags.TranslateBackward,
            1 => sign > 0 ? ThrusterMapFlags.TranslateRight : ThrusterMapFlags.TranslateLeft,
            _ => sign > 0 ? ThrusterMapFlags.TranslateDown : ThrusterMapFlags.TranslateUp,
        };
    }
}
