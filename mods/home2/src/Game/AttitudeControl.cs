using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>What a drum's flight computer can be told by a button.</summary>
internal enum AttitudeWish { Free, Normal, AntiNormal, Hold }

/// <summary>Where a drum's axis is on its way to.</summary>
/// <param name="Target">What the flight computer tracks; None: nothing turns the drum.</param>
/// <param name="HasAim">False when the game cannot work that target out, such as a burn that is not planned.</param>
/// <param name="ToGo">Rad, and <paramref name="Rate"/> in rad/s.</param>
internal readonly record struct AttitudeView(FlightComputerAttitudeTrackTarget Target, VehicleReferenceFrame Frame, bool HasAim, double ToGo, double Rate, double3 AxisCci)
{
    /// <summary>Rad that count as there.</summary>
    public const double ThereRad = 1e-6;

    public bool IsThere => HasAim && ToGo < ThereRad;
}

/// <summary>
/// Turns a drum's axis to what its flight computer tracks, while it keeps spinning. The mode is the game's own, so the navball shows it, can
/// set it, and saves keep it. The game could only do it by thrusters, which a drum has none of, and its controller would brake the spin first.
/// </summary>
/// <remarks>
/// The whole state is turned about the centre of mass, rates and all, as gyros would do it that push at right angles to the spin. A body that
/// nothing pushes moves the same whichever way it faces, so this makes no wobble and ends exactly on the target, however long the steps are.
/// </remarks>
internal static class AttitudeControl
{
    private readonly record struct Going(double Rate, double Time);

    private static readonly ConcurrentDictionary<Vehicle, Going> Turning = new();
    private static readonly ConcurrentDictionary<Vehicle, AttitudeView> Views = new();

    /// <summary>
    /// The burn plans of drums. It is the one thing a flight computer shares with the solver's copy of it, and it knows its craft by nothing else.
    /// Found anew each frame: a ship that undocks may be the craft that held the drum until then. Never changed once made.
    /// </summary>
    private static volatile HashSet<object> _plans = [];

    public static void Apply(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(FlightComputer), "UpdateActiveControlSystems")
                     ?? throw new MissingMethodException("KSA.FlightComputer.UpdateActiveControlSystems not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(AttitudeControl), nameof(AfterControlSystems)));
        var hold = AccessTools.DeclaredMethod(typeof(Vehicle), "HoldWithoutSignal")
                   ?? throw new MissingMethodException("KSA.Vehicle.HoldWithoutSignal not found");
        harmony.Patch(hold, prefix: new HarmonyMethod(typeof(AttitudeControl), nameof(BeforeHoldWithoutSignal)),
            finalizer: new HarmonyMethod(typeof(AttitudeControl), nameof(AfterHoldWithoutSignal)));
    }

    /// <summary>
    /// Without a radio signal the game lets go of the target of a craft without crew, each frame. A drum has its own people to hold it, so the
    /// game is shown a drum flown by hand for that moment; engines and held keys it still lets go of.
    /// </summary>
    private static void BeforeHoldWithoutSignal(Vehicle __instance, out bool __state)
    {
        __state = __instance.FlightComputer.AttitudeMode == FlightComputerAttitudeMode.Auto && DrumIndex.TryGet(__instance, out _);
        if (!__state) return;
        __instance.FlightComputer.AttitudeMode = FlightComputerAttitudeMode.Manual;
        Hits.Count(ref Hits.DrumHeld);
    }

    private static void AfterHoldWithoutSignal(Vehicle __instance, bool __state)
    {
        if (__state) __instance.FlightComputer.AttitudeMode = FlightComputerAttitudeMode.Auto;
    }

    /// <summary>
    /// The game's controller steers no axis of a drum: it would fire the thrusters of docked ships against the spin until they are empty.
    /// Flown by hand they fire as ever.
    /// </summary>
    private static void AfterControlSystems(FlightComputer __instance)
    {
        try
        {
            if (__instance.AttitudeMode != FlightComputerAttitudeMode.Auto || !_plans.Contains(__instance.BurnPlan)) return;
            __instance.ActiveControlSystem = new PerAxisAttitudeControlSystem(AttitudeControlSystem.None);
            Hits.Count(ref Hits.DrumAxes);
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    // ---- main thread, at the simulation point ---------------------------------------------------------

    public static void Frame()
    {
        _plans = new HashSet<object>(DrumIndex.Vehicles.Select(d => d.FlightComputer.BurnPlan), ReferenceEqualityComparer.Instance);
        foreach (Vehicle known in Views.Keys)
            if (!DrumIndex.TryGet(known, out _)) Forget(known);
    }

    /// <summary>Sets the mode of the drum's flight computer, and the navball to the frame it is meant in.</summary>
    public static void SetNow(Vehicle drum, AttitudeWish wish)
    {
        if (drum.IsDisposed || !DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        FlightComputer computer = drum.FlightComputer;
        switch (wish)
        {
            case AttitudeWish.Free:
                computer.AttitudeMode = FlightComputerAttitudeMode.Manual;
                return;
            case AttitudeWish.Normal or AttitudeWish.AntiNormal:
                computer.TrackTarget(wish == AttitudeWish.Normal ? FlightComputerAttitudeTrackTarget.Normal : FlightComputerAttitudeTrackTarget.AntiNormal);
                computer.AttitudeFrame = VehicleReferenceFrame.VlfBody;
                drum.SetNavBallFrame(VehicleReferenceFrame.VlfBody);
                return;
        }
        ReadOnlyPhysicsStates states = drum.GetPhysicsStates();
        states.GetStatesCci(out _, out _, out doubleQuat body2Cci);
        double3 axis = MeanAxis(in states.Props, drum.BodyRates, info).ToDouble3().Transform(body2Cci);
        doubleQuat frame2Cci = VehicleReferenceFrameEx.GetEclBody2Cci(drum.Parent.GetCce2Cci());
        (Vec3 about, double angle) = AxisSteer.Between(new Vec3(1, 0, 0), axis.Transform(frame2Cci.Inverse()).ToVec3());
        computer.CustomAttitudeTarget = VehicleReferenceFrame.EclBody.QuaternionToEulerAngles(doubleQuat.CreateFromAxisAngle(about.ToDouble3(), angle));
        computer.AttitudeFrame = VehicleReferenceFrame.EclBody;
        computer.TrackTarget(FlightComputerAttitudeTrackTarget.Custom);
        drum.SetNavBallFrame(VehicleReferenceFrame.EclBody);
    }

    public static AttitudeView View(Vehicle drum) => Views.TryGetValue(drum, out AttitudeView view) ? view : default;

    public static void Clear()
    {
        Turning.Clear();
        Views.Clear();
        _plans = [];
    }

    private static void Forget(Vehicle drum)
    {
        Turning.TryRemove(drum, out _);
        Views.TryRemove(drum, out _);
    }

    // ---- the bubble's thread, at the park tick --------------------------------------------------------

    public static void Tick(VehicleUpdateState drum, DrumInfo info, double time)
    {
        Vehicle vehicle = drum.ReadOnlyVehicle;
        FlightComputer computer = drum.FlightComputer;
        if (computer.AttitudeMode != FlightComputerAttitudeMode.Auto || computer.AttitudeTrackTarget == FlightComputerAttitudeTrackTarget.None)
        {
            Forget(vehicle);
            return;
        }
        ReadOnlyPhysicsStates states = drum.GetReadOnlyStates();
        states.GetStatesCci(out _, out _, out doubleQuat body2Cci);
        double3 rates = states.GetBodyRates();
        double3 axis = MeanAxis(in drum.GetReadOnlyProps(), rates, info).ToDouble3().Transform(body2Cci);
        Going going = Turning.TryGetValue(vehicle, out Going last) && time >= last.Time ? last : new Going(0.0, time);
        if (Aim(drum, computer, info) is not { } aim)
        {
            Turning[vehicle] = new Going(0.0, time);
            Views[vehicle] = new AttitudeView(computer.AttitudeTrackTarget, computer.AttitudeFrame, false, 0.0, 0.0, axis);
            return;
        }
        (Vec3 about, double angle) = AxisSteer.Between(axis.ToVec3(), aim.ToVec3());
        (double turn, double rate) = SteerPlan.Advance(angle, going.Rate, time - going.Time);
        Turning[vehicle] = new Going(rate, time);
        Views[vehicle] = new AttitudeView(computer.AttitudeTrackTarget, computer.AttitudeFrame, true, angle - turn, rate, axis);
        // Less than the numbers can hold.
        if (turn < 1e-13) return;
        ref KinematicStates state = ref drum.Kinematic;
        double3 rates0 = state.AngularVelocityPhys.Transform(state.Body2Phys.Inverse());
        state.Body2Phys = doubleQuat.Concatenate(doubleQuat.CreateFromAxisAngle(about.ToDouble3().Transform(body2Cci.Inverse()), turn), state.Body2Phys).NormalizedOrZero();
        state.AngularVelocityPhys = rates0.Transform(state.Body2Phys);
        // On rails the drum turns from these.
        ReadOnlyPhysicsStates turned = drum.GetReadOnlyStates();
        drum.UpdateData.NewBodyRates = turned.GetBodyRates();
        drum.UpdateData.NewBody2Cce = turned.GetBody2Cce();
    }

    /// <summary>Where +X of what the computer tracks points now, or null. Its own answer is as old as its last wake-up.</summary>
    private static double3? Aim(VehicleUpdateState drum, FlightComputer computer, DrumInfo info)
    {
        FlightComputerNavigation nav = FlightComputerNavigation.CreateFromAnalyticStates(drum.CurrentOrbit.Parent, in drum.CurrentStateVectors, drum.CurrentBodyRates, drum.CurrentBody2Cce,
            info.Drum2Body, double3.Zero, drum.ReadOnlyVehicle.Target, drum.ReadOnlyVehicle.TargetPart);
        doubleQuat? target2Cci;
        if (computer.AttitudeTrackTarget == FlightComputerAttitudeTrackTarget.Custom)
            target2Cci = computer.AttitudeFrame.GetFrame2Cci(in nav, computer.Burn) is { } frame2Cci
                ? doubleQuat.Concatenate(computer.AttitudeFrame.EulerAnglesToQuaternion(computer.CustomAttitudeTarget), frame2Cci) : null;
        else target2Cci = computer.AttitudeTrackTarget.GetTarget(in nav, computer.Burn)?.Target2Cci;
        return target2Cci is { } aim ? double3.UnitX.Transform(aim).NormalizeOrZero() : null;
    }

    /// <summary>In the vehicle's body frame.</summary>
    private static Vec3 MeanAxis(ref readonly VehicleProperties props, double3 bodyRates, DrumInfo info)
        => AxisSteer.MeanAxis(HeavyInertia.Of(in props).Apply(bodyRates.ToVec3()), double3.UnitX.Transform(info.Drum2Body).ToVec3());
}
