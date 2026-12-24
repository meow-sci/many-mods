using System;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>A body's motion seen from the drum it is in.</summary>
/// <param name="Position">In the drum's frame.</param>
/// <param name="Height">Centre over the floor facet below it.</param>
/// <param name="Gap">Bounding box over that facet; under 0 it reaches in.</param>
/// <param name="Slip">Speed against the drum's material at the body.</param>
/// <param name="RadialSpeed">Outwards, towards the floor.</param>
/// <param name="FeltG">The game's filtered load factor at the body. A parked one feels omega^2 r, as it would on the floor: the game
/// sees no force on it, since nothing pushes it.</param>
/// <param name="SpinG">omega^2 r at the body's centre, in g.</param>
/// <param name="UpAlignment">Cosine between the body's up, a kitten's head and another vehicle's +X, and the direction to the axis.</param>
internal readonly record struct Readout(double Time, Vec3 Position, double Radius, double AngleDeg, double Height, double Gap, double Slip,
    double RadialSpeed, double TurnRate, double Energy, double FeltG, double SpinG, double UpAlignment)
{
    /// <summary>The velocity against the drum's material at the body, in the drum's frame.</summary>
    public Vec3 SlipDrum { get; init; }

    public static Readout Of(Vehicle body, Vehicle drum)
    {
        DrumDims dims = Mod.Dims!;
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        ReadOnlyPhysicsStates b = body.GetPhysicsStates(), d = drum.GetPhysicsStates();
        if (b.Origin.BubFrame != d.Origin.BubFrame || b.Origin.Parent != d.Origin.Parent)
            throw new InvalidOperationException($"{body.Id} is not in the drum's frame");
        double3 from = b.Kinematic.PositionPhys - d.Kinematic.PositionPhys + (b.Origin.PositionBub - d.Origin.PositionBub);
        double3 speed = b.Kinematic.VelocityPhys - d.Kinematic.VelocityPhys + (b.Origin.VelocityBub - d.Origin.VelocityBub);
        doubleQuat toDrum = doubleQuat.Concatenate(d.Kinematic.Body2Phys.Inverse(), info.Drum2Body.Inverse());
        Vec3 omega = d.Kinematic.AngularVelocityPhys.ToVec3();
        Vec3 slip = RestTest.Slip(from.ToVec3(), speed.ToVec3(), omega);
        double3 centre = info.CentreBody.Transform(d.Kinematic.Body2Phys);
        Vec3 position = (from - centre).Transform(toDrum).ToVec3();
        Cylindrical at = DrumFrame.ToCylindrical(position);
        // Floor facet under the body: its middle's angle, and the distance along its normal.
        double step = 2.0 * Math.PI / dims.FloorFacets, phase = dims.FloorFacetPhaseDeg * Math.PI / 180.0;
        double facet = Math.Round((at.Angle - phase) / step) * step + phase;
        double height = dims.FloorRadiusM - dims.Counterweights.GroundRise(at.X, at.Angle, dims.FloorRadiusM) - at.Radius * Math.Cos(at.Angle - facet);
        Vec3 slipDrum = slip.ToDouble3().Transform(toDrum).ToVec3();
        doubleQuat body2Drum = doubleQuat.Concatenate(b.Kinematic.Body2Phys, toDrum);
        double3 down = new double3(0, Math.Cos(facet), Math.Sin(facet));
        double turn = (b.Kinematic.AngularVelocityPhys - d.Kinematic.AngularVelocityPhys).Length();
        double spinG = DrumFrame.SpinGravity(omega.Length, at.Radius) / 9.80665;
        bool parked = ParkRegistry.View(body)?.Phase == ParkPhase.Parked;
        double3 bodyUp = body is KittenEva ? new double3(0, 0, -1) : new double3(1, 0, 0);
        return new Readout(b.Origin.Time.Seconds(), position, at.Radius, at.Angle * 180.0 / Math.PI, height,
            height - BodyExtent.Along(in b.Props, down.Transform(body2Drum.Inverse())), slip.Length,
            Vec3.Dot(slipDrum, new Vec3(0, Math.Cos(at.Angle), Math.Sin(at.Angle))), turn,
            RestTest.Energy(from.ToVec3(), speed.ToVec3(), omega, b.Kinematic.AngularVelocityPhys.ToVec3(), BallRolling.ArmOf(body)),
            parked ? spinG : InsideSpawner.Worker(body).FilteredGLoad, spinG,
            -double3.Dot(bodyUp.Transform(body2Drum), new double3(0, Math.Cos(at.Angle), Math.Sin(at.Angle)))) { SlipDrum = slipDrum };
    }
}
