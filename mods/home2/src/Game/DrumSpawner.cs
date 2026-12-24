using System;
using System.IO;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>Puts a turning drum into orbit without the vehicle editor. Main thread, at the simulation point.</summary>
internal static class DrumSpawner
{
    private const string DesignFile = "Vehicles/home2-drum.xml";

    public const double DefaultAltitudeKm = 800.0;

    internal sealed record Launched(Vehicle Drum, double AltitudeM, double SafeAltitudeM, bool Clamped);

    public static Launched Launch(string? bodyId, double altitudeKm, double rpm)
    {
        DrumDims dims = Mod.Dims ?? throw new InvalidOperationException("the mod did not start");
        CelestialSystem system = Universe.CurrentSystem ?? throw new InvalidOperationException("no system is loaded");
        IParentBody body = system.HomeBody ?? throw new InvalidOperationException("the system has no home body");
        if (bodyId != null)
            body = system.All.TryGet(bodyId, out Astronomical? found) && found is IParentBody parent
                ? parent : throw new ArgumentException($"'{bodyId}' is no body with orbits around it");

        double omega = DrumDims.RpmToOmega(rpm);
        double air = Math.Max((double)body.GetAtmosphereRadius() - body.MeanRadius, 0.0);
        double safe = Inertia.MinSafeAltitude(body.Mu, body.MeanRadius, air, Math.Abs(omega) * dims.FloorRadiusM);
        double altitude = Math.Max(altitudeKm * 1000.0, safe);

        PartTree tree = LoadDesign();
        tree.ApplyTankAssignments();
        UniverseTime now = Universe.GetElapsedTime();
        Orbit orbit = Orbit.Create(body, new OrbitData(now, body.Mass, body.MeanRadius + altitude, 0.0, 0.0, 0.0, 0.0),
            KSA.FlightPlan.FirstPatchColor);
        // The spin axis along the orbit's normal: the sun and the ground go round the hull, not through the open end.
        StateVectors at = orbit.GetStateVectorsAt(now);
        double3 axis = double3.Cross(at.PositionCci, at.VelocityCci).NormalizeOrZero();
        double3 outward = at.PositionCci.NormalizeOrZero();
        doubleQuat body2Cce = doubleQuat.Concatenate(Convert.FromAxes(axis, outward, double3.Cross(axis, outward)), body.GetCci2Cce());

        string id = UniqueId(system, dims.DesignId);
        Vehicle drum = Vehicle.CreateVehicle(system, body2Cce, new double3(omega, 0, 0), body, id, tree.Root!, orbit);
        body.Children.Add(drum);
        drum.UpdatePerFrameData();
        Program.ControlledVehicle = drum;
        Program.MainViewport.MapCamera.SetFollow(drum, tidalLocking: false, changeControl: true, alert: false);
        Program.MainViewport.BaseCamera.SetFollow(drum, tidalLocking: false, changeControl: true, alert: false);
        DrumIndex.Refresh();
        return new Launched(drum, altitude, safe, altitude > altitudeKm * 1000.0);
    }

    public static string UniqueId(CelestialSystem system, string stem)
    {
        for (int i = 1; ; i++)
            if (!system.All.TryGet($"{stem}-{i}", out Astronomical? _)) return $"{stem}-{i}";
    }

    /// <summary>What <c>UncompressedVehicleSave.Load</c> does, for a file in the mod's folder.</summary>
    private static PartTree LoadDesign()
    {
        using var reader = new StreamReader(Path.Combine(Mod.Folder, DesignFile));
        var data = (VehicleSaveData)VehicleSaves.VehicleSerializer.Deserialize(reader)!;
        data.OnDataLoad(KSA.Mod.Empty);
        PartInstance root = data.RootPartInstance ?? throw new InvalidDataException("the drum's design has no parts");
        if (root.FindMissingParts() is { } missing) throw new InvalidDataException($"missing parts: {missing}");
        root.DropStaleConnectors();
        PartTree tree = PartTree.Deserialize(new PartTreeData
        {
            Root = root,
            SequenceEnvironments = data.SequenceEnvironments,
            FuelLinks = data.FuelLinks,
            VehicleMission = data.VehicleMission,
        });
        tree.ResourceGroupList.RepairCollapsedStages();
        return tree;
    }
}
