using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>What became of a wish for a spin.</summary>
/// <param name="FromRpm">The drum's rate when it was asked.</param>
/// <param name="Rpm">What it is changed to: the wish to a hundredth, and no more than <paramref name="MaxRpm"/>.</param>
/// <param name="MaxRpm">The fastest that keeps the orbits of parked bodies out of the air at the drum's height, and no more than the drum may turn at all.</param>
internal readonly record struct SpinChange(double FromRpm, double Rpm, double MaxRpm, bool Clamped);

/// <summary>
/// Sets how fast a drum turns, at once or over a while. Nothing pushes it: the rate is written into its state, about the
/// drum's own axis, which also takes out any wobble. Parked bodies go with it; others feel the floor change speed.
/// </summary>
/// <remarks>Written by the bubble's thread at the park tick, which a drum that is alone has too.</remarks>
internal static class SpinControl
{
    private static readonly ConcurrentDictionary<Vehicle, SpinPlan> Plans = new();

    /// <summary>Drums that have been looked at. Main thread.</summary>
    private static readonly HashSet<Vehicle> Known = [];

    /// <summary>From anywhere on the main thread, a window too: takes effect at the next simulation point.</summary>
    /// <param name="rampSeconds">Simulated seconds the change is spread over; 0: at once.</param>
    public static void Set(Vehicle drum, double rpm, double rampSeconds = 0.0) => SimPoint.Enqueue(() => SetNow(drum, rpm, rampSeconds));

    /// <summary>As <see cref="Set"/>, at the simulation point only.</summary>
    public static SpinChange SetNow(Vehicle drum, double rpm, double rampSeconds = 0.0)
    {
        if (drum.IsDisposed || !DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        if (!double.IsFinite(rpm)) throw new ArgumentException("the spin must be a number");
        double max = MaxRpm(drum);
        // Whole hundredths survive the game's rounding in saves (SavedRate).
        double wanted = Math.Round(rpm, 2), target = Math.Clamp(wanted, -Hundredths(max), Hundredths(max));
        double from = Rate(drum, info);
        Plans[drum] = new SpinPlan(from, DrumDims.RpmToOmega(target), Universe.GetElapsedSeconds(), rampSeconds);
        return new SpinChange(DrumDims.OmegaToRpm(from), target, max, target != wanted);
    }

    /// <summary>Down to a whole hundredth; an orbit that was chosen for a spin allows that spin, whatever the last digits say.</summary>
    public static double Hundredths(double rpm) => Math.Floor(rpm * 100.0 + 0.01) / 100.0;

    /// <summary>The rate a running change ends at, or null when none is running.</summary>
    public static double? TargetRpm(Vehicle drum) => Plans.TryGetValue(drum, out SpinPlan plan) ? DrumDims.OmegaToRpm(plan.To) : null;

    /// <summary>The fastest spin that is safe at the drum's height (see <see cref="Inertia.MinSafeAltitude"/>), within what the drum may turn at all.</summary>
    public static double MaxRpm(Vehicle drum)
    {
        IParentBody body = drum.Parent;
        double air = Math.Max((double)body.GetAtmosphereRadius() - body.MeanRadius, 0.0);
        double low = (double)drum.Orbit.Periapsis - body.MeanRadius;
        DrumDims dims = Mod.Dims!;
        return Math.Min(DrumDims.OmegaToRpm(Inertia.MaxRimSpeed(body.Mu, body.MeanRadius, air, low) / dims.FloorRadiusM), dims.MaxRpm);
    }

    /// <summary>Once a frame at the simulation point: gives a drum that has just come into the game the rate back that a save rounded.</summary>
    public static void Frame()
    {
        foreach (Vehicle drum in DrumIndex.Vehicles)
            if (Known.Add(drum) && DrumIndex.TryGet(drum, out DrumInfo info)) RestoreSaved(drum, info);
        foreach (Vehicle gone in Known)
            if (!DrumIndex.TryGet(gone, out _)) Plans.TryRemove(gone, out _);
        Known.RemoveWhere(drum => !DrumIndex.TryGet(drum, out _));
    }

    private static void RestoreSaved(Vehicle drum, DrumInfo info)
    {
        double3 rates = drum.BodyRates;
        if (!SavedRate.IsRounded(rates.X) || !SavedRate.IsRounded(rates.Y) || !SavedRate.IsRounded(rates.Z)) return;
        if (SavedRate.Restore(Rate(drum, info)) is { } meant) Plans[drum] = new SpinPlan(meant, meant, 0.0, 0.0);
    }

    /// <summary>The bubble's thread, at the park tick, before anything is measured against the drum.</summary>
    public static void Tick(VehicleUpdateState drum, DrumInfo info, double time)
    {
        if (Plans.IsEmpty || !Plans.TryGetValue(drum.ReadOnlyVehicle, out SpinPlan plan)) return;
        ref KinematicStates state = ref drum.Kinematic;
        state.AngularVelocityPhys = double3.UnitX.Transform(info.Drum2Body).Transform(state.Body2Phys) * plan.RateAt(time);
        // On rails the drum turns by this one.
        drum.UpdateData.NewBodyRates = drum.GetReadOnlyStates().GetBodyRates();
        if (plan.IsDoneAt(time)) Plans.TryRemove(new KeyValuePair<Vehicle, SpinPlan>(drum.ReadOnlyVehicle, plan));
    }

    public static void Clear()
    {
        Plans.Clear();
        Known.Clear();
    }

    private static double Rate(Vehicle drum, DrumInfo info) => double3.Dot(drum.BodyRates, double3.UnitX.Transform(info.Drum2Body));
}
