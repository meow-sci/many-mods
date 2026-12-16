using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// The physics numbers of every rover part, read from rover-parts.json files (docs/rovers/parts.md, "Rules": every
/// RoverParts/*.json of the mod, so other systems can bring parts). Immutable once loaded. A part id listed twice is
/// refused (the first stays) and so is a part with unusable numbers, each with a line in the problems.
/// </summary>
public sealed class PartCatalogue
{
    private readonly Dictionary<string, WheelSpec> _wheels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _wheelCentre = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MotorSpec> _motors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _motorMass = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _motorLength = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SuspensionSpec> _suspensions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _mass = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Vector3> _size = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cores = new(StringComparer.Ordinal);

    public int Count => _mass.Count;

    public WheelSpec? Wheel(string partId) => _wheels.GetValueOrDefault(partId);
    public MotorSpec? Motor(string partId) => _motors.GetValueOrDefault(partId);
    public SuspensionSpec? Suspension(string partId) => _suspensions.GetValueOrDefault(partId);
    public bool IsCore(string partId) => _cores.Contains(partId);

    /// <summary>Where the wheel's centre lies along its part's +Y from the mounting face, m.</summary>
    public float WheelCentreY(string partId) => _wheelCentre.GetValueOrDefault(partId);

    /// <summary>Mass of a motor part, kg (it rides at the hub without spinning); 0 when unknown.</summary>
    public float MotorMass(string partId) => _motorMass.GetValueOrDefault(partId);

    /// <summary>Length of a motor part, from its inner face to its Outer connector, m; 0 when unknown.</summary>
    public float MotorLength(string partId) => _motorLength.GetValueOrDefault(partId);

    /// <summary>Mass of any known part, kg; 0 when unknown.</summary>
    public float Mass(string partId) => _mass.GetValueOrDefault(partId);

    /// <summary>Box size (X, Y, Z) of a core, battery or chassis, m; zero for others.</summary>
    public Vector3 Size(string partId) => _size.GetValueOrDefault(partId);

    public static PartCatalogue Load(IEnumerable<(string Name, Stream Json)> files, List<string> problems)
    {
        var catalogue = new PartCatalogue();
        foreach (var (name, stream) in files)
        {
            PartsFile? file;
            try
            {
                file = JsonSerializer.Deserialize(stream, PartsJson.Default.PartsFile);
            }
            catch (JsonException ex)
            {
                problems.Add($"{name}: not readable ({ex.Message})");
                continue;
            }
            if (file is null)
            {
                problems.Add($"{name}: empty");
                continue;
            }
            if (file.Schema != 1) problems.Add($"{name}: schema {file.Schema} is not known; read as schema 1");
            catalogue.Read(name, file, problems);
        }
        return catalogue;
    }

    private void Read(string file, PartsFile parts, List<string> problems)
    {
        bool Claim(string id, float mass)
        {
            if (_mass.ContainsKey(id))
            {
                problems.Add($"{file}: {id} is listed twice; this one is refused");
                return false;
            }
            if (!(mass > 0) || !float.IsFinite(mass))
            {
                problems.Add($"{file}: {id} has no usable mass and is refused");
                return false;
            }
            return true;
        }

        foreach (var (id, w) in parts.Wheels ?? [])
        {
            if (!Claim(id, w.Mass)) continue;
            if (!Positive(w.Radius, w.Width, w.SpinInertia, w.RadialStiffness) || w.Grousers < 0 || !NonNegative(w.CrownDrop, w.GrouserHeight,
                    w.RockGrip, w.RollingResistance) || !NonNegative(w.StopTravel, w.StopStiffness, 0, 0) || !float.IsFinite(w.CentreY))
            {
                problems.Add($"{file}: wheel {id} has unusable numbers and is refused");
                continue;
            }
            _mass[id] = w.Mass;
            _wheels[id] = new WheelSpec(id, w.Radius, w.Width, w.CrownDrop, w.Mass, w.SpinInertia, w.RadialStiffness, w.StopTravel,
                w.StopStiffness, w.Grousers, w.GrouserHeight, w.RockGrip, w.RollingResistance);
            _wheelCentre[id] = w.CentreY;
        }

        foreach (var (id, m) in parts.Motors ?? [])
        {
            if (!Claim(id, m.Mass)) continue;
            if (!Positive(m.StallTorque, m.PeakPower, m.NoLoadSpeed, m.Efficiency) || !NonNegative(m.BrakeTorque, m.CopperLoss, 0, 0) || m.Efficiency > 1)
            {
                problems.Add($"{file}: motor {id} has unusable numbers and is refused");
                continue;
            }
            _mass[id] = m.Mass;
            _motorMass[id] = m.Mass;
            _motorLength[id] = float.IsFinite(m.Length) ? MathF.Max(m.Length, 0) : 0;
            _motors[id] = new MotorSpec(id, m.StallTorque, m.PeakPower, m.NoLoadSpeed, m.Efficiency, m.BrakeTorque, m.CopperLoss);
        }

        foreach (var (id, s) in parts.Suspensions ?? [])
        {
            float mass = s.Kind == "rockerBogie" ? s.MassRocker + s.MassBogie + s.MassBase : s.Mass;
            if (!Claim(id, mass)) continue;
            SuspensionSpec? spec = s.Kind switch
            {
                "corner" => Corner(id, s),
                "rockerBogie" => RockerBogie(id, s),
                _ => null,
            };
            if (spec is null)
            {
                problems.Add($"{file}: suspension {id} has an unknown kind or unusable numbers and is refused");
                continue;
            }
            _mass[id] = mass;
            _suspensions[id] = spec;
        }

        foreach (var (id, b) in parts.Cores ?? [])
            if (Claim(id, b.Mass)) Body(id, b, core: true);
        foreach (var (id, b) in parts.Batteries ?? [])
            if (Claim(id, b.Mass)) Body(id, b, core: false);
        foreach (var (id, b) in parts.Chassis ?? [])
            if (Claim(id, b.Mass)) Body(id, b, core: false);
    }

    private void Body(string id, BodyJson body, bool core)
    {
        _mass[id] = body.Mass;
        _size[id] = Vec(body.Size);
        if (core) _cores.Add(id);
    }

    private static SuspensionSpec? Corner(string id, SuspensionJson s)
    {
        var spec = new SuspensionSpec(id, SuspensionKind.Corner)
        {
            Pivot = Vec(s.Pivot), PivotAxis = Vec(s.PivotAxis), SteerMax = s.SteerMax, SteerRate = s.SteerRate, Hub = Vec(s.Hub),
            HubConnector = s.HubConnector ?? "Hub", SteerPivot = Vec(s.SteerPivot), TravelUp = s.TravelUp, TravelDown = s.TravelDown,
            WheelRateMin = s.WheelRateMin, WheelRateMax = s.WheelRateMax, DampingBump = s.DampingBump, DampingRebound = s.DampingRebound,
            MassMoving = s.MassMoving, MassCentreMoving = Vec(s.MassCentreMoving),
        };
        bool usable = spec.PivotAxis.LengthSquared() > 1e-6f && Positive(s.TravelUp, s.TravelDown, s.WheelRateMin, s.WheelRateMax)
            && s.WheelRateMax >= s.WheelRateMin && NonNegative(s.DampingBump, s.DampingRebound, s.SteerMax, s.SteerRate)
            && NonNegative(s.MassMoving, 0, 0, 0) && s.MassMoving <= s.Mass && Finite(spec.Pivot, spec.Hub, spec.SteerPivot, spec.MassCentreMoving);
        return usable ? spec with { PivotAxis = Vector3.Normalize(spec.PivotAxis) } : null;
    }

    private static SuspensionSpec? RockerBogie(string id, SuspensionJson s)
    {
        var spec = new SuspensionSpec(id, SuspensionKind.RockerBogie)
        {
            Pivot = Vec(s.Pivot), PivotAxis = Vec(s.PivotAxis), SteerMax = s.SteerMax, SteerRate = s.SteerRate, Size = s.Size ?? "",
            Left = s.Side == "left", BogiePivot = Vec(s.BogiePivot), HubFront = Vec(s.HubFront), HubMiddle = Vec(s.HubMiddle),
            HubRear = Vec(s.HubRear), SteerPivotFront = Vec(s.SteerPivotFront), SteerPivotRear = Vec(s.SteerPivotRear),
            RockerLimit = s.RockerLimit, BogieLimit = s.BogieLimit, MassRocker = s.MassRocker, MassBogie = s.MassBogie,
            MassCentreRocker = Vec(s.MassCentreRocker), MassCentreBogie = Vec(s.MassCentreBogie), Wheelbase = s.Wheelbase,
        };
        bool usable = spec.PivotAxis.LengthSquared() > 1e-6f && Positive(s.RockerLimit, s.BogieLimit, s.MassRocker, s.MassBogie)
            && NonNegative(s.SteerMax, s.SteerRate, s.Wheelbase, 0) && (s.Side is "left" or "right")
            && Finite(spec.Pivot, spec.BogiePivot, spec.HubFront, spec.HubMiddle) && Finite(spec.HubRear, spec.SteerPivotFront,
                spec.SteerPivotRear, spec.MassCentreRocker) && Finite(spec.MassCentreBogie, default, default, default);
        return usable ? spec with { PivotAxis = Vector3.Normalize(spec.PivotAxis) } : null;
    }

    private static Vector3 Vec(float[]? v) => v is { Length: 3 } ? new Vector3(v[0], v[1], v[2]) : new Vector3(float.NaN);

    private static bool Positive(float a, float b, float c, float d) => a > 0 && b > 0 && c > 0 && d > 0 && float.IsFinite(a + b + c + d);
    private static bool NonNegative(float a, float b, float c, float d) => a >= 0 && b >= 0 && c >= 0 && d >= 0 && float.IsFinite(a + b + c + d);
    private static bool Finite(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector3 s = a + b + c + d;
        return float.IsFinite(s.X + s.Y + s.Z);
    }
}

// The file's shape (rover-parts.json). Missing numbers read as 0 and are caught by the checks above.
internal sealed class PartsFile
{
    public int Schema { get; set; }
    public Dictionary<string, WheelJson>? Wheels { get; set; }
    public Dictionary<string, MotorJson>? Motors { get; set; }
    public Dictionary<string, SuspensionJson>? Suspensions { get; set; }
    public Dictionary<string, BodyJson>? Cores { get; set; }
    public Dictionary<string, BodyJson>? Batteries { get; set; }
    public Dictionary<string, BodyJson>? Chassis { get; set; }
}

internal sealed class WheelJson
{
    public float Radius { get; set; }
    public float Width { get; set; }
    public float CrownDrop { get; set; }
    public float Mass { get; set; }
    public float SpinInertia { get; set; }
    public float RadialStiffness { get; set; }
    public float StopTravel { get; set; }
    public float StopStiffness { get; set; }
    public int Grousers { get; set; }
    public float GrouserHeight { get; set; }
    public float RockGrip { get; set; }
    public float RollingResistance { get; set; }
    public float CentreY { get; set; }
}

internal sealed class MotorJson
{
    public float StallTorque { get; set; }
    public float PeakPower { get; set; }
    public float NoLoadSpeed { get; set; }
    public float Efficiency { get; set; }
    public float BrakeTorque { get; set; }
    public float CopperLoss { get; set; }
    public float Mass { get; set; }
    public float Length { get; set; }
}

internal sealed class SuspensionJson
{
    public string? Kind { get; set; }
    public string? Size { get; set; }
    public string? Side { get; set; }
    public float Mass { get; set; }
    public float[]? Hub { get; set; }
    public float[]? Pivot { get; set; }
    public float[]? PivotAxis { get; set; }
    public float TravelUp { get; set; }
    public float TravelDown { get; set; }
    public float WheelRateMin { get; set; }
    public float WheelRateMax { get; set; }
    public float DampingBump { get; set; }
    public float DampingRebound { get; set; }
    public float SteerMax { get; set; }
    public float SteerRate { get; set; }
    public string? HubConnector { get; set; }
    public float[]? SteerPivot { get; set; }
    public float MassMoving { get; set; }
    public float[]? MassCentreMoving { get; set; }
    public float[]? BogiePivot { get; set; }
    public float[]? HubFront { get; set; }
    public float[]? HubMiddle { get; set; }
    public float[]? HubRear { get; set; }
    public float[]? SteerPivotFront { get; set; }
    public float[]? SteerPivotRear { get; set; }
    public float RockerLimit { get; set; }
    public float BogieLimit { get; set; }
    public float MassRocker { get; set; }
    public float MassBogie { get; set; }
    public float MassBase { get; set; }
    public float[]? MassCentreRocker { get; set; }
    public float[]? MassCentreBogie { get; set; }
    public float Wheelbase { get; set; }
}

internal sealed class BodyJson
{
    public float Mass { get; set; }
    public float[]? Size { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(PartsFile))]
internal sealed partial class PartsJson : JsonSerializerContext;
