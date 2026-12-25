using System;

namespace MeowSci.Home2.Core;

internal enum ParkPhase { Awake, Resting, Parked }

/// <summary>Why a body is not parked, or was let go. The names are what <c>home2.inside</c> reports.</summary>
internal enum ParkReason
{
    None,
    /// <summary>It moves against the drum.</summary>
    Moving,
    /// <summary>An actuator is commanded or running, or an animation plays.</summary>
    Actuator,
    /// <summary>The player moves the kitten.</summary>
    KittenInput,
    /// <summary>The drum itself is being pushed.</summary>
    DrumActive,
    /// <summary>Parking was switched off or a command let it go.</summary>
    Request,
    /// <summary>The drum's mass changed: something docked or left, and the frozen offset no longer holds.</summary>
    DrumMassChanged,
    /// <summary>Outside the drum's bounding sphere.</summary>
    Outside,
    /// <summary>Another body moves towards it.</summary>
    Threat,
    /// <summary>An elevator on its way carries it, or comes by.</summary>
    Elevator,
}

/// <param name="ThreatMarginM">A moving body this close to a parked one always wakes it.</param>
/// <param name="ThreatSeconds">And so does one that could be there within this time.</param>
internal readonly record struct RestSettings(double RestEnergy, double RestSeconds, double ThreatMarginM, double ThreatSeconds)
{
    /// <summary>The first two are the game's own surface-sleep energy and ladder park time.</summary>
    public static readonly RestSettings Default = new(0.005, 1.0, 2.0, 1.0);
}

/// <summary>One tick's facts about a body and the drum it is in.</summary>
/// <param name="Block">The reason the body may not be parked now, <see cref="ParkReason.None"/> when nothing stands against it.</param>
internal readonly record struct RestFacts(double Time, double Energy, bool DrumOnRails, ParkReason Block);

/// <summary>Where a body is in the way from moving to parked. A value: the next one comes from <see cref="RestTest.Advance"/>.</summary>
internal readonly record struct RestState(ParkPhase Phase, double Since, ParkReason Reason)
{
    public static readonly RestState Awake = new(ParkPhase.Awake, 0.0, ParkReason.None);
}

/// <summary>
/// Decides when a body is at rest in the turning drum. No contact is asked for: a body that keeps the drum's motion for
/// <see cref="RestSettings.RestSeconds"/> away from the axis is held up by something, and on the axis it may be frozen.
/// </summary>
internal static class RestTest
{
    /// <summary>The solver's longest step in contact, s.</summary>
    private const double ContactStep = 1.0 / 60.0;

    /// <summary>
    /// Speed against the drum's material at the body, squared, plus the turning rate against it, squared. The wall's push
    /// comes once a step, so a body it holds still carries up to a step of spin gravity as speed to or from the axis
    /// (0.09 m/s measured at 1 g, with a height steady to 0.2 mm): that much along the radius is not motion.
    /// </summary>
    /// <param name="arm">How fast a turning rate counts as, m: 1 for any body, the radius for a ball, whose surface moves with that much
    /// of it. A small ball in the valley between two floor plates trembles by 0.1 rad/s for ever.</param>
    public static double Energy(Vec3 fromDrumCentre, Vec3 relativeVelocity, Vec3 drumAngularVelocity, Vec3 bodyAngularVelocity, double arm = 1.0)
    {
        Vec3 slip = Slip(fromDrumCentre, relativeVelocity, drumAngularVelocity);
        double turning = (bodyAngularVelocity - drumAngularVelocity).LengthSquared * arm * arm;
        // Towards the axis, with length omega^2 r.
        Vec3 pull = Vec3.Cross(drumAngularVelocity, Vec3.Cross(drumAngularVelocity, fromDrumCentre));
        double gravity = pull.Length;
        if (!(gravity > 1e-9)) return slip.LengthSquared + turning;
        double radial = Vec3.Dot(slip, pull) / gravity;
        double counted = Math.Max(Math.Abs(radial) - gravity * ContactStep, 0.0);
        return Math.Max(slip.LengthSquared - radial * radial, 0.0) + counted * counted + turning;
    }

    /// <summary>The body's velocity against the drum's material where the body is.</summary>
    /// <param name="fromDrumCentre">The body's centre minus the drum's.</param>
    /// <param name="relativeVelocity">The body's velocity minus the drum's, in the same frame, which does not turn.</param>
    public static Vec3 Slip(Vec3 fromDrumCentre, Vec3 relativeVelocity, Vec3 drumAngularVelocity)
        => relativeVelocity - DrumFrame.WallVelocity(drumAngularVelocity, fromDrumCentre);

    /// <summary>
    /// Whether a moving body wakes a parked one. The parked one rides with the drum's material, so the two close at no more
    /// than the moving one's own speed against that material.
    /// </summary>
    /// <param name="gap">Between the two bounding spheres; negative when they overlap.</param>
    /// <param name="moverSlip">The moving body's speed against the drum's material where it is.</param>
    public static bool Threatens(double gap, double moverEnergy, double moverSlip, in RestSettings settings)
        => !(moverEnergy <= settings.RestEnergy) && !(gap >= Math.Max(settings.ThreatMarginM, moverSlip * settings.ThreatSeconds));

    /// <summary>
    /// Whether taking a vehicle off rails lets it go. That is how the game and other mods wake a craft they are about to
    /// move, as the rovers do when a drive key goes down; a body that is not parked needs nothing.
    /// </summary>
    public static bool WakeAsked(ParkPhase? phase) => phase == ParkPhase.Parked;

    public static RestState Advance(RestState state, in RestFacts facts, in RestSettings settings)
    {
        if (facts.Block != ParkReason.None) return new RestState(ParkPhase.Awake, facts.Time, facts.Block);
        if (state.Phase == ParkPhase.Parked)
            return facts.DrumOnRails ? state : new RestState(ParkPhase.Awake, facts.Time, ParkReason.DrumActive);
        // "Not at most" also catches a NaN.
        if (!(facts.Energy <= settings.RestEnergy)) return new RestState(ParkPhase.Awake, facts.Time, ParkReason.Moving);
        // Time can jump back when a save is loaded: start again.
        if (state.Phase == ParkPhase.Awake || facts.Time < state.Since)
            return new RestState(ParkPhase.Resting, facts.Time, ParkReason.None);
        bool longEnough = facts.Time - state.Since >= settings.RestSeconds;
        return longEnough && facts.DrumOnRails ? new RestState(ParkPhase.Parked, facts.Time, ParkReason.None) : state;
    }
}
