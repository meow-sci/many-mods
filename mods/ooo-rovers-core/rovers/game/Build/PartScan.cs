using System.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>A wheel as the ground search needs it: its part, hub in the vehicle's frame, tread radius and width.</summary>
internal readonly record struct RoverWheel(int Part, Vector3 Hub, float Radius, float Width);

/// <summary>What a scan of one vehicle's part tree found.</summary>
internal sealed class RoverLayout(PlacedPart[] parts, RoverWheel[] wheels, int core, int cores, int batteries, int motors, int suspensions, uint[]? ids = null,
    float travelScale = 1, bool otherControl = false)
{
    /// <summary>The game's instance id of each part, by the same index: what a new rig is matched to the old one by.</summary>
    public uint[] Ids { get; } = ids ?? new uint[parts.Length];

    /// <summary>Every part of the vehicle, in the tree's order (<see cref="PlacedPart.Index"/> is the place here).</summary>
    public PlacedPart[] Parts { get; } = parts;

    public RoverWheel[] Wheels { get; } = wheels;

    /// <summary>Index of the rover core that sets forward (the first found), -1 without one.</summary>
    public int Core { get; } = core;

    public int Cores { get; } = cores;
    public int Batteries { get; } = batteries;
    public int Motors { get; } = motors;
    public int Suspensions { get; } = suspensions;
    public float TravelScale { get; } = travelScale;

    /// <summary>A part that is no rover core or open seat can control the craft too (a command pod, a stock probe core).</summary>
    public bool OtherControl { get; } = otherControl;
}

/// <summary>
/// Reads a vehicle's part tree into plain records (docs/rovers/integration.md, "Threads and data"). Main thread only,
/// when the tree changes: <see cref="Signature"/> is cheap enough to check every frame.
/// </summary>
internal static class PartScan
{
    /// <summary>Changes when parts are added, removed, replaced or resized, or the vehicle gets a new tree.</summary>
    public static long Signature(Vehicle vehicle) => Signature(vehicle.Parts);

    public static long Signature(PartTree tree)
    {
        ReadOnlySpan<Part> parts = tree.Parts;
        long hash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(tree) * 31L + parts.Length;
        foreach (Part part in parts)
        {
            hash = hash * 1_000_003L + part.InstanceId + (part.TreeParent?.InstanceId ?? 0) * 7919L;
            float scale = ScaleOf(part);
            if (scale != 1) hash = hash * 1_000_003L + scale.GetHashCode();
        }
        return hash;
    }

    /// <summary>Unlike a flight rig, an editor preview also changes when a part is moved, rotated or reconnected.</summary>
    internal static long EditorSignature(PartTree tree)
    {
        long hash = Signature(tree);
        foreach (Part part in tree.Parts)
        {
            hash = hash * 1_000_003L + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(part);
            hash = hash * 1_000_003L + part.PositionVehicleAsmb.GetHashCode();
            hash = hash * 1_000_003L + part.Asmb2VehicleAsmb.GetHashCode();
            hash = hash * 1_000_003L + ParentConnector(part).GetHashCode(StringComparison.Ordinal);
        }
        return hash;
    }

    // KSA's scale gizmo sets all three axes uniformly and uses ScaleFactors for mass and connector scaling.
    internal static float ScaleOf(Part part)
    {
        float scale = (float)new ScaleFactors(part.ScaleTotal).Scale;
        return float.IsFinite(scale) && scale > 0 ? scale : 1;
    }

    /// <summary>The vehicle's parts and its rover parts, or null when it has no wheel from the list.</summary>
    public static RoverLayout? Scan(Vehicle vehicle, RoverPartList list) => Scan(vehicle.Parts.Parts, list);

    /// <summary>Builds a preview from the same craft mass properties the editor uses for launch.</summary>
    public static RoverRig PreviewRig(PartTree tree, PartCatalogue catalogue, RoverLayout parts, List<string> warnings,
        out RigLayout layout)
    {
        OffsetMassProperties mass = tree.ComputeInertMassPropertiesAsmb() + tree.ComputePropellantMassPropertiesAsmb();
        var i = mass.Props.Inertia;
        return RigBuilder.Build(catalogue, parts.Parts, mass.Props.Mass, HandOver.Symmetric(i.XX, i.YX, i.YY, i.ZX, i.ZY, i.ZZ),
            mass.Offset.ToBepu(), 9.81f, warnings, out layout, parts.Core);
    }

    /// <summary>The same for any part tree (the editor's craft).</summary>
    public static RoverLayout? Scan(ReadOnlySpan<Part> tree, RoverPartList list)
    {
        bool anyWheel = false;
        foreach (Part part in tree)
            if (list.FamilyOf(part.Template.Id) == RoverPartList.Family.Wheel)
            {
                anyWheel = true;
                break;
            }
        if (!anyWheel) return null;

        var index = new Dictionary<Part, int>(tree.Length, ReferenceEqualityComparer.Instance);
        for (int i = 0; i < tree.Length; i++) index[tree[i]] = i;
        var parts = new PlacedPart[tree.Length];
        var ids = new uint[tree.Length];
        var wheels = new List<RoverWheel>();
        int core = -1, cores = 0, batteries = 0, motors = 0, suspensions = 0;
        float travelScale = 1;
        bool otherControl = false;
        for (int i = 0; i < tree.Length; i++)
        {
            Part part = tree[i];
            string id = part.Template.Id;
            RoverPartList.Family family = list.FamilyOf(id);
            int parent = part.TreeParent != null && index.TryGetValue(part.TreeParent, out int p) ? p : -1;
            var position = part.PositionVehicleAsmb.ToBepu();
            var orientation = Quaternion.Normalize(part.Asmb2VehicleAsmb.ToBepu());
            float scale = ScaleOf(part);
            ids[i] = part.InstanceId;
            otherControl |= family != RoverPartList.Family.Core && !OpenSeats.IsOpen(part.Template)
                && part.SubtreeModules.Get<Control>().Length > 0;
            parts[i] = new PlacedPart(i, parent, ParentConnector(part), family == RoverPartList.Family.None ? "" : id, position, orientation, scale);
            switch (family)
            {
                case RoverPartList.Family.Wheel when list.TryGetWheel(id, out var size):
                    wheels.Add(new RoverWheel(i, position + Vector3.Transform(new Vector3(0, size.CentreY * scale, 0), orientation),
                        size.Radius * scale, size.Width * scale));
                    break;
                case RoverPartList.Family.Core:
                    cores++;
                    if (core < 0) core = i;
                    break;
                case RoverPartList.Family.Battery:
                    batteries++;
                    break;
                case RoverPartList.Family.Motor:
                    motors++;
                    break;
                case RoverPartList.Family.Suspension:
                    suspensions++;
                    travelScale = MathF.Max(travelScale, scale);
                    break;
            }
        }
        return new RoverLayout(parts, [.. wheels], core, cores, batteries, motors, suspensions, ids, travelScale, otherControl);
    }

    /// <summary>The key of the parent's connector this part hangs on; "" when it is mounted on the parent's surface.</summary>
    private static string ParentConnector(Part part)
    {
        Part? parent = part.TreeParent;
        if (parent == null) return "";
        foreach (Part.Connection connection in part.Connections)
            for (int k = 0; k < 2; k++)
                if (connection.Connectors[k] is Part.Connector connector && connector.Parent == parent)
                    return connector.Id;
        return "";
    }
}
