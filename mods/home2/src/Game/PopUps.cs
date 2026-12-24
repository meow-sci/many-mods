using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

internal enum PopUpTarget
{
    /// <summary>One vehicle or kitten.</summary>
    One,
    /// <summary>Everything within a distance of a kitten, but not the kitten.</summary>
    NearKitten,
    /// <summary>Everything in the drum that is not part of it.</summary>
    All,
}

/// <summary>One frame of a flight, in the drum's frame.</summary>
/// <param name="Round">Angle gone since the start, rad, positive with the spin.</param>
internal readonly record struct FlightSample(double Seconds, Vec3 Position, double Radius, double Round, double Outward);

/// <summary>One body pushed off the floor: what theory says and what it did.</summary>
internal sealed class PopUpRecord(Vehicle body, Vehicle drum, double wantedHeight, PopUpFlight plan, double push, double spinward, double axial, double spinSign)
{
    /// <summary>A minute and a half of frames; the path line of a longer flight ends early.</summary>
    private const int MostSamples = 6000;

    /// <summary>How long after its landing a bounce is looked for, s.</summary>
    private const double BounceSeconds = 3.0;

    private sealed record StartMark(double Time, Vec3 Position);

    private volatile StartMark? _start;
    private double _round, _lastAngle;

    public readonly Vehicle Body = body, Drum = drum;
    public readonly string Id = body.Id;
    public readonly double WantedHeight = wantedHeight, Mass = body.TotalMass;

    /// <summary>The straight line it was sent on, with the floor's shape where it comes down.</summary>
    public readonly PopUpFlight Plan = plan;

    /// <summary>The change of speed it got: towards the axis, with the spin, and along the axis.</summary>
    public readonly double Push = push, Spinward = spinward, Axial = axial;

    /// <summary>1 when the drum turns from +Y towards +Z, else -1.</summary>
    public readonly double SpinSign = spinSign;

    public readonly double AskedAt = Universe.GetElapsedSeconds();

    /// <summary>Main thread only.</summary>
    public readonly List<FlightSample> Samples = [];

    /// <summary>Over its start, m.</summary>
    public double MaxHeight { get; private set; }

    /// <summary>Seconds in the air, once it is down.</summary>
    public double? LandedAfter { get; private set; }

    /// <summary>From the start to the landing along the floor, positive with the spin, and along the axis, m.</summary>
    public double OffsetSpinwardM { get; private set; }
    public double OffsetAxialM { get; private set; }

    /// <summary>Into the floor and, the most after it, off it, m/s. Their quotient is the bounce.</summary>
    public double LandingSpeed { get; private set; }
    public double ReboundSpeed { get; private set; }

    public bool Done { get; private set; }
    public bool Gone { get; private set; }
    public bool Flying => _start != null && LandedAfter == null && !Done;
    public Vec3? StartPosition => _start?.Position;
    public double? EndedAt => Done ? AskedAt + (Samples.Count > 0 ? Samples[^1].Seconds : 0.0) : null;

    /// <summary>Solver thread: the push has been given.</summary>
    public void Started(double time, Vec3 position) => _start = new StartMark(time, position);

    /// <summary>Main thread, once a frame.</summary>
    public void Sample()
    {
        if (Done) return;
        if (Body.IsDisposed || Drum.IsDisposed)
        {
            Gone = Done = true;
            return;
        }
        if (_start is not { } start)
        {
            // It left the drum's bubble before its solver saw the push.
            if (Universe.GetElapsedSeconds() > AskedAt + 5.0) Gone = Done = true;
            return;
        }
        Readout now;
        try { now = Readout.Of(Body, Drum); }
        catch (InvalidOperationException)
        {
            Gone = Done = true;
            return;
        }
        double seconds = now.Time - start.Time;
        Cylindrical first = DrumFrame.ToCylindrical(start.Position), at = DrumFrame.ToCylindrical(now.Position);
        if (Samples.Count == 0)
        {
            _lastAngle = first.Angle;
            Samples.Add(new FlightSample(0.0, start.Position, first.Radius, 0.0, -Plan.Inward));
        }
        FlightSample last = Samples[^1];
        if (seconds <= last.Seconds) return;
        _round += Math.IEEERemainder(at.Angle - _lastAngle, 2.0 * Math.PI) * SpinSign;
        _lastAngle = at.Angle;
        var sample = new FlightSample(seconds, now.Position, at.Radius, _round, now.RadialSpeed);
        MaxHeight = Math.Max(MaxHeight, first.Radius - at.Radius);
        if (LandedAfter == null)
        {
            // In the air the speed outwards only grows. The floor takes it away, over a frame or two.
            if (last.Outward > 0.1 && now.RadialSpeed < last.Outward - Math.Max(0.1, 0.02 * last.Outward) && at.Radius > Plan.LandingRadius - 1.0)
            {
                double left = Math.Clamp((at.Radius - last.Radius) / last.Outward, 0.0, seconds - last.Seconds);
                LandedAfter = last.Seconds + left;
                OffsetSpinwardM = _round * at.Radius;
                OffsetAxialM = now.Position.X - start.Position.X;
                LandingSpeed = last.Outward;
            }
        }
        else ReboundSpeed = Math.Max(ReboundSpeed, -now.RadialSpeed);
        if (Samples.Count < MostSamples) Samples.Add(sample);
        else Samples[^1] = sample;
        if (LandedAfter is { } landed && seconds > landed + BounceSeconds) Done = true;
        // Out through the open end.
        if (now.Position.X > Mod.Dims!.LengthM / 2.0 && now.Radius > Mod.Dims.FloorRadiusM + 50.0) Done = true;
    }
}

/// <summary>
/// Pushes things off the drum's floor towards its axis and records how they fly. The push is a change of speed, the same
/// for every mass. The main thread works it out and hands it to the thread that solves the bubble, which lets a parked body
/// go first and then gives it the push within one step.
/// </summary>
internal static class PopUps
{
    /// <summary>Under this gap to the floor a body lies on it, and what radial speed it has is the solver's.</summary>
    private const double OnFloorM = 0.3;

    private const int MostRecords = 48;

    /// <summary>How far from the kitten things still go up with <see cref="PopUpTarget.NearKitten"/>, m.</summary>
    public const double NearM = 15.0;

    private static readonly ConcurrentDictionary<Vehicle, PopUpRecord> Pending = new();
    private static readonly List<PopUpRecord> All = [];

    /// <summary>The flights since the last push, and those before it that are still in the air. Main thread.</summary>
    public static IReadOnlyList<PopUpRecord> Records => All;

    public static void Clear()
    {
        Pending.Clear();
        All.Clear();
    }

    // ---- main thread, at the simulation point --------------------------------------------------------

    /// <summary>Sends bodies up. Nothing is sent when one of them cannot be.</summary>
    /// <param name="body">For <see cref="PopUpTarget.One"/>.</param>
    /// <param name="near">For <see cref="PopUpTarget.NearKitten"/>: null means the kitten under control, else the one nearest to the camera.</param>
    /// <param name="heightM">Over where each is now; at most 0.9 of its distance from the axis.</param>
    /// <param name="spinwardMps">Added along the floor, with the spin; negative against it.</param>
    /// <param name="axialMps">Added along the drum, towards the open end.</param>
    public static IReadOnlyList<PopUpRecord> Launch(Vehicle drum, PopUpTarget target, double heightM, double spinwardMps = 0.0, double axialMps = 0.0,
        Vehicle? body = null, Vehicle? near = null, double radiusM = NearM)
    {
        if (!double.IsFinite(spinwardMps) || !double.IsFinite(axialMps)) throw new ArgumentException("the sideways speed must be a number");
        List<Vehicle> bodies = InsideSpawner.LooseIn(drum).ToList();
        switch (target)
        {
            case PopUpTarget.One:
                if (body == null) throw new ArgumentException("say which body");
                if (!bodies.Contains(body)) throw new ArgumentException($"{body.Id} is not in the drum");
                bodies = [body];
                break;
            case PopUpTarget.NearKitten:
                bodies = Near(near ?? InsideSpawner.FindKitten(drum), drum, radiusM).ToList();
                break;
        }
        if (bodies.Count == 0) throw new InvalidOperationException(target == PopUpTarget.NearKitten ? $"nothing lies within {radiusM:0} m of the kitten" : "nothing is loose in the drum");
        List<PopUpRecord> made = bodies.Select(b => Plan(b, drum, heightM, spinwardMps, axialMps)).ToList();
        All.RemoveAll(r => !r.Flying || made.Any(m => m.Body == r.Body));
        All.AddRange(made.Take(MostRecords));
        foreach (PopUpRecord record in made) Pending[record.Body] = record;
        return made;
    }

    /// <summary>What <see cref="PopUpTarget.NearKitten"/> means for this kitten.</summary>
    public static IEnumerable<Vehicle> Near(Vehicle kitten, Vehicle drum, double radiusM = NearM)
    {
        Vec3 middle = Readout.Of(kitten, drum).Position;
        return InsideSpawner.LooseIn(drum).Where(b => b != kitten && (Readout.Of(b, drum).Position - middle).Length <= radiusM);
    }

    /// <summary>Main thread, once a frame.</summary>
    public static void Frame()
    {
        if (All.Count == 0) return;
        foreach (PopUpRecord record in All) record.Sample();
        foreach (var (vehicle, record) in Pending)
            if (record.Done || vehicle.IsDisposed) Pending.TryRemove(vehicle, out _);
    }

    private static PopUpRecord Plan(Vehicle body, Vehicle drum, double height, double spinward, double axial)
    {
        DrumDims dims = Mod.Dims!;
        Readout now = Readout.Of(body, drum);
        double omega = drum.BodyRates.Length(), sign = drum.BodyRates.X < 0.0 ? -1.0 : 1.0;
        double angle = now.AngleDeg * Math.PI / 180.0;
        bool lies = now.Gap < OnFloorM;
        double slipRound = sign * (-Math.Sin(angle) * now.SlipDrum.Y + Math.Cos(angle) * now.SlipDrum.Z);
        double along = omega * now.Radius + slipRound + spinward;
        double push = PopUpMath.UpSpeed(along, now.Radius, height);
        double middle = lies ? now.Height : BodyExtent.Along(in body.GetPhysicsStates().Props, double3.UnitX);
        var flight = new PopUpFlight(omega, now.Radius, push - (lies ? 0.0 : now.RadialSpeed), along, now.SlipDrum.X + axial, now.Radius);
        // The plate it comes down on may lie a little further out than the one it leaves.
        for (int i = 0; i < 2; i++)
            flight = flight with
            {
                LandingRadius = DrumFrame.GroundRadiusAt(dims, now.Position.X + (now.SlipDrum.X + axial) * flight.Seconds, angle + sign * flight.AngleAt(flight.Seconds)) * (1.0 - middle / dims.FloorRadiusM),
            };
        return new PopUpRecord(body, drum, height, flight, push, spinward, axial, sign);
    }

    // ---- solver thread, at the park tick -------------------------------------------------------------

    /// <summary>Gives the pushes that wait. Before the rest test, which then finds the body on the move.</summary>
    public static void Apply(List<VehicleUpdateState> states, BubblePark park, VehicleUpdateState drum, DrumInfo info, double time)
    {
        if (Pending.IsEmpty) return;
        foreach (VehicleUpdateState body in states)
        {
            if (body == drum || !Pending.TryRemove(body.ReadOnlyVehicle, out PopUpRecord? record)) continue;
            if (park.Entries.TryGetValue(body, out ParkEntry? entry) && entry.IsParked) ParkPatches.LetGo(entry, drum, time);
            ref KinematicStates host = ref drum.Kinematic;
            double3 inBody = (body.Kinematic.PositionPhys - host.PositionPhys).Transform(host.Body2Phys.Inverse());
            Vec3 place = (inBody - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
            AnchorPose here = DrumFrame.Anchor(place.X, 1.0, DrumFrame.ToCylindrical(place).Angle);
            Vec3 change = record.Push * here.Up + (record.SpinSign * record.Spinward) * here.Spinward + record.Axial * here.Axial;
            body.Kinematic.VelocityPhys += change.ToDouble3().Transform(info.Drum2Body).Transform(host.Body2Phys);
            if (body.IsKitten)
            {
                // The game lets the legs push on for 0.15 s after the last contact, for steps over bumps: up here they would slow it by 1 m/s.
                body.KittenServoImpulseBudget = 0f;
                body.LocomotionState.LastContactTrueTime = double.NegativeInfinity;
                body.UpdateData.NewLocomotionState = body.LocomotionState;
            }
            // On rails it would go on along its old orbit.
            AnalyticWrite.ForceFromKinematic(body, searchEvents: true);
            record.Started(body.GetReadOnlyStates().Origin.Time.Seconds(), place);
        }
    }
}
