using System.Globalization;
using System.Xml;
using System.Xml.Serialization;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Unmanaged KSA state on a rover core. Flight copies these once, then owns its controls.</summary>
public readonly record struct RoverControls
{
    internal bool Power { get; init; }
    internal DriveMode Mode { get; init; }
    internal SteerKeys Steering { get; init; }
    internal AidSettings Assists { get; init; }
    internal float SpeedLimit { get; init; }
    internal float RideHeight { get; init; }

    internal static readonly RoverControls Default = new() { Power = true, Mode = DriveMode.Car, Assists = AidSettings.Default };
}

// Keep untrusted scalar values as text at the XML boundary. A malformed rover field must never
// throw from the game's universe serializer and prevent the rest of the world from loading.
public sealed class RoverControlsXml
{
    [XmlAttribute] public string? Power, DriveMode, SteeringMode, TractionLevel, SteeringLevel, DownhillHold;
    // KSA's NaNFilteringXmlWriter rounds every numeric attribute to four decimal places.
    // Use text elements for real values throughout, even for a pose with just one coordinate.
    public string? SpeedLimit, RideHeight;
    [XmlAnyAttribute] public XmlAttribute[]? ExtraAttributes;
    [XmlAnyElement] public XmlElement[]? ExtraElements;

    internal static RoverControlsXml From(RoverControls value) => new()
    {
        Power = XmlConvert.ToString(value.Power),
        DriveMode = value.Mode.ToString(), SteeringMode = value.Steering.ToString(),
        TractionLevel = XmlConvert.ToString(value.Assists.Traction), SteeringLevel = XmlConvert.ToString(value.Assists.Steering),
        DownhillHold = XmlConvert.ToString(value.Assists.Hold),
        SpeedLimit = XmlConvert.ToString(value.SpeedLimit), RideHeight = XmlConvert.ToString(value.RideHeight),
    };

    internal RoverControls Read() => new()
    {
        Power = Flag(Power, true),
        Mode = DriveMode == "Sticky" ? Rovers.DriveMode.Sticky : Rovers.DriveMode.Car,
        Steering = SteeringMode switch { "Crab" => SteerKeys.Crab, "Spin" => SteerKeys.Spin, _ => SteerKeys.Steer },
        Assists = new(Level(TractionLevel), Level(SteeringLevel), Flag(DownhillHold, true)),
        SpeedLimit = Math.Clamp(Number(SpeedLimit), 0, 100),
        RideHeight = Math.Clamp(Number(RideHeight), -1, 1),
    };

    internal static float Number(string? text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) && float.IsFinite(n) ? n : 0;
    internal static bool Flag(string? text, bool fallback) => text switch
    {
        "1" => true, "0" => false,
        _ => bool.TryParse(text, out bool flag) ? flag : fallback,
    };
    private static int Level(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : AidSettings.DefaultLevel;
}

/// <summary>Game-only fields. This never participates in design serialization or editor history.</summary>
public sealed class RoverFlightXml
{
    [XmlAttribute] public string? OnWheels;
    public string? SetSpeed, Distance;
    public RoverPoseXml? Pose;
    [XmlAnyAttribute] public XmlAttribute[]? ExtraAttributes;
    [XmlAnyElement] public XmlElement[]? ExtraElements;

    internal double ReadDistance() => double.TryParse(Distance, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
        && double.IsFinite(d) && d >= 0 ? d : 0;
}

/// <summary>One snapshot in solver order. A rocker pair shares a differential coordinate.</summary>
public sealed class RoverPoseXml
{
    [XmlAttribute] public string? Layout;
    public string? Joints, Steering, RideOffsets;
    [XmlAnyAttribute] public XmlAttribute[]? ExtraAttributes;
    [XmlAnyElement] public XmlElement[]? ExtraElements;

    internal static RoverPoseXml Capture(RoverSolver solver, string layout) => new()
    {
        Layout = layout, Joints = Pack(solver.State.Q), Steering = Pack(solver.State.Steer),
        RideOffsets = Pack(solver.Drive.RideOffset),
    };

    private static string Pack(float[] values) => string.Join(" ", values.Select(v => XmlConvert.ToString(float.IsFinite(v) ? v : 0)));

    private static bool Unpack(string? text, Span<float> values)
    {
        if (text == null) return values.IsEmpty;
        ReadOnlySpan<char> rest = text.AsSpan().Trim();
        for (int i = 0; i < values.Length; i++)
        {
            if (rest.IsEmpty) return false;
            int space = rest.IndexOf(' ');
            ReadOnlySpan<char> token = space < 0 ? rest : rest[..space];
            if (!float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) return false;
            values[i] = float.IsFinite(value) ? value : 0;
            rest = space < 0 ? default : rest[(space + 1)..].TrimStart();
        }
        return rest.IsEmpty;
    }

    internal bool Restore(RoverSolver solver, string layout)
    {
        if (Layout != layout) return false;
        RoverState state = solver.State;
        var q = new float[state.Q.Length];
        var offsets = new float[q.Length];
        var steer = new float[state.Steer.Length];
        // Validate the entire shape before touching any part of a live rig.
        if (!Unpack(Joints, q) || !Unpack(Steering, steer) || !Unpack(RideOffsets, offsets)) return false;
        var coords = solver.Rig.Coords;
        for (int c = 0; c < q.Length; c++)
        {
            var spec = coords[c];
            if (!spec.Locked)
            {
                state.Q[c] = Math.Clamp(q[c], spec.Min, spec.Max);
                state.Qd[c] = 0;
            }
            solver.Drive.RideOffset[c] = !spec.Locked && spec.Spring > 0
                ? Math.Clamp(offsets[c], MathF.Min(0, .5f * spec.Min), MathF.Max(0, .5f * spec.Max)) : 0;
        }
        var wheels = solver.Rig.Wheels;
        for (int i = 0; i < steer.Length; i++)
            state.Steer[i] = Math.Clamp(steer[i], -wheels[i].SteerLimit, wheels[i].SteerLimit);
        return true;
    }

    // Stable across restarts. Runtime instance IDs and string.GetHashCode() are process-local.
    internal static string LayoutKey(PlacedPart[] parts, RigLayout layout, RoverRig rig)
    {
        ulong hash = 14695981039346656037UL;
        void Add(int n) => hash = unchecked((hash ^ (uint)n) * 1099511628211UL);
        void Part(int index)
        {
            Add(index);
            if (index < 0) return;
            var part = parts[index];
            Add(part.Parent);
            foreach (char c in part.PartId) Add(c);
            Add(-1);
            foreach (char c in part.ParentConnector) Add(c);
            Add(-1);
        }
        Part(layout.Core);
        Add(rig.CoordCount);
        for (int j = 0; j < layout.JointParts.Length; j++)
        {
            Part(layout.JointParts[j]);
            Add(rig.Joints[j].Coord);
        }
        Add(rig.WheelCount);
        foreach (int wheel in layout.WheelParts) Part(wheel);
        return "rig-" + hash.ToString("X16", CultureInfo.InvariantCulture);
    }
}
