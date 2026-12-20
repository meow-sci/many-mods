using System;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Platform;

/// <summary>Clears the deck after an in-place edit extends the bottom of a parked craft. Main thread.</summary>
internal static class PlatformEdits
{
    private const double DeckContactTolerance = 0.5;
    private const double ParkedSpeedSquared = 0.25 * 0.25;
    private const double MinimumExtension = 0.002;
    private const double DeckClearance = 0.02;

    private readonly record struct DeckEdit(Vehicle Vehicle, double Distance, double BottomFromMass);

    private static VehicleEditor? _editor;
    private static DeckEdit? _open;
    private static DeckEdit? _pending;

    public static bool Pending => _pending != null;

    public static void Install(Harmony harmony)
    {
        var build = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.Build), [typeof(Vehicle), typeof(bool)])
            ?? throw new MissingMethodException("VehicleEditor.Build(Vehicle, bool) is gone");
        var dispose = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.Dispose))
            ?? throw new MissingMethodException("VehicleEditor.Dispose is gone");
        harmony.Patch(build, prefix: new HarmonyMethod(typeof(PlatformEdits), nameof(BeforeBuild)));
        harmony.Patch(dispose, postfix: new HarmonyMethod(typeof(PlatformEdits), nameof(AfterDispose)));
    }

    public static void Reset()
    {
        _editor = null;
        _open = null;
        _pending = null;
    }

    private static void BeforeBuild(VehicleEditor __instance, Vehicle? existingVehicle, bool newVehicle)
    {
        _editor = null;
        _open = null;
        if (newVehicle || existingVehicle is null or KittenEva or { IsDisposed: true }) return;
        try
        {
            if (!PlatformCarrier.Installed || LaunchComplexSystem.Current is not { } system
                || system.Run is not { State: RunState.AtPad or RunState.AtVab } run
                || system.Layout is not { } layout || system.Moving is not { } moving || !system.TryGetSite(out SiteFrame site)
                || SiteColliders.Current?.Body != site.Body || !IsParked(existingVehicle, site, layout, moving, run.Distance)
                || existingVehicle.ComputeLiveThrust() > 0) return;

            var ps = existingVehicle.GetPhysicsStatesMutable();
            var pos = site.FromCcf(ps.Origin.PositionBub + ps.Kinematic.PositionPhys);
            double offset = BottomFromMass(existingVehicle, ps.Kinematic.Body2Phys, site.UpCcf);
            if (!(Math.Abs(pos.Z + offset - layout.DeckZ) <= DeckContactTolerance)
                || !ReferenceEquals(existingVehicle, PlatformCarrier.Craft ?? PlatformCarrier.FindCraft(site, layout, moving, run.Distance))) return;

            _editor = __instance;
            _open = new DeckEdit(existingVehicle, run.Distance, offset);
        }
        catch (Exception ex)
        {
            Console.WriteLine("ooo-launch-complex: launch-complex: could not check the craft's deck clearance before editing: " + ex.Message);
        }
    }

    private static void AfterDispose(VehicleEditor __instance)
    {
        if (!ReferenceEquals(_editor, __instance)) return;
        // The editor has rebuilt the existing craft's mass properties and collision geometry at this point.
        if (_open is { } edit && ReferenceEquals(edit.Vehicle, __instance.ExistingVehicle) && !edit.Vehicle.IsDisposed)
            _pending = edit;
        _editor = null;
        _open = null;
    }

    /// <summary>Consumes a completed edit before the platform captures a craft and before the workers copy any vehicle states.</summary>
    public static void ApplyPending()
    {
        if (_pending is not { } edit) return;
        _pending = null;
        var vehicle = edit.Vehicle;
        if (vehicle.IsDisposed || LaunchComplexSystem.Current is not { } system
            || system.Run is not { State: RunState.AtPad or RunState.AtVab } run || run.Distance != edit.Distance
            || system.Layout is not { } layout || system.Moving is not { } moving || !system.TryGetSite(out SiteFrame site)
            || SiteColliders.Current?.Body != site.Body || !IsParked(vehicle, site, layout, moving, run.Distance)) return;

        var ps = vehicle.GetPhysicsStatesMutable();
        double offset = BottomFromMass(vehicle, ps.Kinematic.Body2Phys, site.UpCcf);
        if (!(edit.BottomFromMass - offset > MinimumExtension)) return;
        double height = site.FromCcf(ps.Origin.PositionBub + ps.Kinematic.PositionPhys).Z;
        double lift = layout.DeckZ + DeckClearance - (height + offset);
        if (double.IsFinite(lift) && lift > 0) ps.Kinematic.PositionPhys += site.UpCcf * lift;
    }

    private static bool IsParked(Vehicle vehicle, SiteFrame site, SiteLayout layout, MovingPose moving, double distance)
    {
        var ps = vehicle.GetPhysicsStatesMutable();
        double speedSquared = (ps.Origin.VelocityBub + ps.Kinematic.VelocityPhys).LengthSquared();
        if (!ps.Origin.BubFrame.IsCcf() || !ReferenceEquals(ps.Origin.Parent, site.Body) || !ps.Props.Situation.HasTerrainContact()
            || !(speedSquared <= ParkedSpeedSquared)) return false;
        var pos = site.FromCcf(ps.Origin.PositionBub + ps.Kinematic.PositionPhys);
        moving.Local(distance, pos.X, pos.Y, out double along, out double across);
        return Math.Abs(along) <= layout.Platform.Length / 2 && Math.Abs(across) <= layout.Platform.Width / 2;
    }

    internal static double BottomFromMass(Vehicle vehicle, doubleQuat body2Ccf, double3 up)
    {
        var (min, max) = vehicle.Parts.ComputeSpawnBoundingBoxAsmb();
        double3 upAsmb = up.Transform(body2Ccf.Inverse());
        // The lowest corner of the spawn box is selected along the deck normal in the craft's own coordinates.
        double3 corner = new(upAsmb.X >= 0 ? min.X : max.X, upAsmb.Y >= 0 ? min.Y : max.Y, upAsmb.Z >= 0 ? min.Z : max.Z);
        return double3.Dot(corner - vehicle.CenterOfMassAsmb, upAsmb);
    }
}
