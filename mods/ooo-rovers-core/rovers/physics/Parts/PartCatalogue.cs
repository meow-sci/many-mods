using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// The physics numbers of every rover part, read from rover-parts.json files (docs/rovers/parts.md, "Rules": every
/// RoverParts/*.json of the mod, so other systems can bring parts). Immutable once loaded. Never throws: a file that
/// cannot be read, a part id listed twice (in one file or across files; the first stays), an entry that is not an
/// object, and a part with a number outside its sane range (parts.md, "Rules") are each skipped with a line in the
/// problems.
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

    // A null or empty id is an unknown part.
    public WheelSpec? Wheel(string? partId) => partId is null ? null : _wheels.GetValueOrDefault(partId);
    public MotorSpec? Motor(string? partId) => partId is null ? null : _motors.GetValueOrDefault(partId);
    public SuspensionSpec? Suspension(string? partId) => partId is null ? null : _suspensions.GetValueOrDefault(partId);
    public bool IsCore(string? partId) => partId is not null && _cores.Contains(partId);

    /// <summary>Where the wheel's centre lies along its part's +Y from the mounting face, m.</summary>
    public float WheelCentreY(string? partId) => partId is null ? 0 : _wheelCentre.GetValueOrDefault(partId);

    /// <summary>Mass of a motor part, kg (it rides at the hub without spinning); 0 when unknown.</summary>
    public float MotorMass(string? partId) => partId is null ? 0 : _motorMass.GetValueOrDefault(partId);

    /// <summary>Length of a motor part, from its inner face to its Outer connector, m; 0 when unknown.</summary>
    public float MotorLength(string? partId) => partId is null ? 0 : _motorLength.GetValueOrDefault(partId);

    /// <summary>Mass of any known part, kg; 0 when unknown.</summary>
    public float Mass(string? partId) => partId is null ? 0 : _mass.GetValueOrDefault(partId);

    /// <summary>Box size (X, Y, Z) of a core, battery or chassis, m; zero for others.</summary>
    public Vector3 Size(string? partId) => partId is null ? default : _size.GetValueOrDefault(partId);

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static PartCatalogue Load(IEnumerable<(string Name, Stream Json)>? files, List<string> problems)
    {
        var catalogue = new PartCatalogue();
        foreach (var (rawName, stream) in files ?? [])
        {
            string name = string.IsNullOrEmpty(rawName) ? "(unnamed file)" : rawName;
            if (stream is null)
            {
                problems.Add($"{name}: no file given");
                continue;
            }
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(stream, DocumentOptions);
            }
            catch (JsonException ex)
            {
                problems.Add($"{name}: not readable ({ex.Message})");
                continue;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or ObjectDisposedException or UnauthorizedAccessException)
            {
                problems.Add($"{name}: could not be read ({ex.Message})");
                continue;
            }
            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    problems.Add($"{name}: not a parts file (no object at the top)");
                    continue;
                }
                if (!root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number
                    || !schema.TryGetInt32(out int version) || version != 1)
                    problems.Add($"{name}: schema is missing or not known; read as schema 1");
                catalogue.Read(name, root, problems);
            }
        }
        return catalogue;
    }

    private void Read(string file, JsonElement root, List<string> problems)
    {
        bool Claim(string section, string id)
        {
            if (id.Length == 0)
            {
                problems.Add($"{file}: a part in {section} has an empty id and is refused");
                return false;
            }
            if (_mass.ContainsKey(id))
            {
                problems.Add($"{file}: {id} is listed twice; this one is refused");
                return false;
            }
            return true;
        }
        bool Sane(string what, string id, Ranges ranges)
        {
            if (ranges.Bad is null) return true;
            problems.Add($"{file}: {what} {id} has {ranges.Bad} and is refused");
            return false;
        }

        foreach (var (id, w) in Entries(root, "wheels", PartsJson.Default.WheelJson, file, problems))
        {
            if (!Claim("wheels", id)) continue;
            var r = new Ranges()
                .Check("radius", w.Radius, 0.02f, 3).Check("width", w.Width, 0.01f, 2).Check("mass", w.Mass, 0.05f, 5000)
                .Check("crownDrop", w.CrownDrop, 0, w.Radius / 2)
                .Check("spinInertia", w.SpinInertia, 1e-5f, w.Mass * w.Radius * w.Radius)
                .Check("radialStiffness", w.RadialStiffness, 100, 1e8f).Check("stopTravel", w.StopTravel, 0, w.Radius)
                .Check("stopStiffness", w.StopStiffness, 0, 1e9f).Check("grousers", w.Grousers, 0, 1000)
                .Check("grouserHeight", w.GrouserHeight, 0, 0.1f).Check("rockGrip", w.RockGrip, 0, 2)
                .Check("rollingResistance", w.RollingResistance, 0, 0.5f).Check("centreY", w.CentreY, -2, 2);
            if (!Sane("wheel", id, r)) continue;
            _mass[id] = w.Mass;
            _wheels[id] = new WheelSpec(id, w.Radius, w.Width, w.CrownDrop, w.Mass, w.SpinInertia, w.RadialStiffness, w.StopTravel,
                w.StopStiffness, w.Grousers, w.GrouserHeight, w.RockGrip, w.RollingResistance);
            _wheelCentre[id] = w.CentreY;
        }

        foreach (var (id, m) in Entries(root, "motors", PartsJson.Default.MotorJson, file, problems))
        {
            if (!Claim("motors", id)) continue;
            var r = new Ranges()
                .Check("stallTorque", m.StallTorque, 0.01f, 1e5f).Check("peakPower", m.PeakPower, 0.1f, 1e7f)
                .Check("noLoadSpeed", m.NoLoadSpeed, 0.1f, 1000).Check("efficiency", m.Efficiency, 0.05f, 1)
                .Check("brakeTorque", m.BrakeTorque, 0, 1e6f).Check("copperLoss", m.CopperLoss, 0, 100)
                .Check("mass", m.Mass, 0.01f, 5000).Check("length", m.Length, 0, 5);
            if (!Sane("motor", id, r)) continue;
            _mass[id] = m.Mass;
            _motorMass[id] = m.Mass;
            _motorLength[id] = m.Length;
            _motors[id] = new MotorSpec(id, m.StallTorque, m.PeakPower, m.NoLoadSpeed, m.Efficiency, m.BrakeTorque, m.CopperLoss,
                m.SpeedChange > 0 && float.IsFinite(m.SpeedChange) ? m.SpeedChange : SetSpeed.DefaultRate);
        }

        foreach (var (id, s) in Entries(root, "suspensions", PartsJson.Default.SuspensionJson, file, problems))
        {
            if (!Claim("suspensions", id)) continue;
            (SuspensionSpec? spec, Ranges r, float mass) = s.Kind switch
            {
                "corner" => Corner(id, s),
                "rockerBogie" => RockerBogie(id, s),
                _ => (null, new Ranges { Bad = $"kind \"{s.Kind}\", which is not known" }, 0),
            };
            if (!Sane("suspension", id, r) || spec is null) continue;
            _mass[id] = mass;
            _suspensions[id] = spec;
        }

        foreach (var (section, core) in new[] { ("cores", true), ("batteries", false), ("chassis", false) })
        foreach (var (id, b) in Entries(root, section, PartsJson.Default.BodyJson, file, problems))
        {
            if (!Claim(section, id)) continue;
            Vector3 size = b.Size is null ? default : Vec(b.Size);
            var r = new Ranges().Check("mass", b.Mass, 0.01f, 1e5f).Check("size", size, 0, 50);
            if (!Sane("part", id, r)) continue;
            _mass[id] = b.Mass;
            _size[id] = size;
            if (core) _cores.Add(id);
        }
    }

    /// <summary>
    /// The entries of one section, each read on its own so that a broken one is skipped alone; an id repeated inside
    /// the section keeps its first entry.
    /// </summary>
    private static List<(string Id, T Value)> Entries<T>(JsonElement root, string section, JsonTypeInfo<T> info, string file,
        List<string> problems) where T : class
    {
        var entries = new List<(string, T)>();
        if (!root.TryGetProperty(section, out var element) || element.ValueKind == JsonValueKind.Null) return entries;
        if (element.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"{file}: {section} is not an object and is skipped");
            return entries;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name))
            {
                problems.Add($"{file}: {property.Name} is listed twice in {section}; the first stays");
                continue;
            }
            if (property.Value.ValueKind != JsonValueKind.Object)
            {
                problems.Add($"{file}: {property.Name} in {section} is not an object and is refused");
                continue;
            }
            T? value = null;
            try
            {
                value = property.Value.Deserialize(info);
            }
            catch (JsonException ex)
            {
                problems.Add($"{file}: {property.Name} in {section} is not readable ({ex.Message})");
            }
            if (value is not null) entries.Add((property.Name, value));
        }
        return entries;
    }

    private const float Reach = 10;   // m: no point of a part lies further from its origin
    private const float RightAngle = MathF.PI / 2;

    private static (SuspensionSpec?, Ranges, float) Corner(string id, SuspensionJson s)
    {
        var spec = new SuspensionSpec(id, SuspensionKind.Corner)
        {
            Pivot = Vec(s.Pivot), PivotAxis = Vec(s.PivotAxis), SteerMax = s.SteerMax, SteerRate = s.SteerRate, Hub = Vec(s.Hub),
            HubConnector = s.HubConnector ?? "Hub", SteerPivot = Vec(s.SteerPivot), TravelUp = s.TravelUp, TravelDown = s.TravelDown,
            WheelRateMin = s.WheelRateMin, WheelRateMax = s.WheelRateMax, DampingBump = s.DampingBump, DampingRebound = s.DampingRebound,
            MassMoving = s.MassMoving, MassCentreMoving = Vec(s.MassCentreMoving), TieOuter = Vec(s.TieOuter),
        };
        var r = new Ranges()
            .Check("mass", s.Mass, 0.1f, 5000).Check("massMoving", s.MassMoving, 0, s.Mass)
            .Check("travelUp", s.TravelUp, 0.001f, 2).Check("travelDown", s.TravelDown, 0.001f, 2)
            .Check("wheelRateMin", s.WheelRateMin, 1, 1e7f).Check("wheelRateMax", s.WheelRateMax, s.WheelRateMin, 1e7f)
            .Check("dampingBump", s.DampingBump, 0, 3).Check("dampingRebound", s.DampingRebound, 0, 3)
            .Check("steerMax", s.SteerMax, 0, RightAngle).Check("steerRate", s.SteerRate, 0, 20)
            .Check("pivotAxis", spec.PivotAxis.Length(), 1e-3f, Reach)
            .Check("pivot", spec.Pivot, -Reach, Reach).Check("hub", spec.Hub, -Reach, Reach)
            .Check("steerPivot", spec.SteerPivot, -Reach, Reach).Check("massCentreMoving", spec.MassCentreMoving, -Reach, Reach);
        if (s.TieOuter is not null) r.Check("tieOuter", spec.TieOuter, -Reach, Reach);
        return (r.Bad is null ? spec with { PivotAxis = Vector3.Normalize(spec.PivotAxis) } : null, r, s.Mass);
    }

    private static (SuspensionSpec?, Ranges, float) RockerBogie(string id, SuspensionJson s)
    {
        var spec = new SuspensionSpec(id, SuspensionKind.RockerBogie)
        {
            Pivot = Vec(s.Pivot), PivotAxis = Vec(s.PivotAxis), SteerMax = s.SteerMax, SteerRate = s.SteerRate, Size = s.Size ?? "",
            Left = s.Side == "left", BogiePivot = Vec(s.BogiePivot), HubFront = Vec(s.HubFront), HubMiddle = Vec(s.HubMiddle),
            HubRear = Vec(s.HubRear), SteerPivotFront = Vec(s.SteerPivotFront), SteerPivotRear = Vec(s.SteerPivotRear),
            RockerLimit = s.RockerLimit, BogieLimit = s.BogieLimit, MassRocker = s.MassRocker, MassBogie = s.MassBogie,
            MassCentreRocker = Vec(s.MassCentreRocker), MassCentreBogie = Vec(s.MassCentreBogie), Wheelbase = s.Wheelbase,
        };
        var r = new Ranges();
        if (s.Side is not ("left" or "right")) r.Bad = $"side \"{s.Side}\", not left or right";
        r.Check("massRocker", s.MassRocker, 0.01f, 5000).Check("massBogie", s.MassBogie, 0.01f, 5000)
            .Check("massBase", s.MassBase, 0, 5000)
            .Check("rockerLimit", s.RockerLimit, 0.001f, RightAngle).Check("bogieLimit", s.BogieLimit, 0.001f, RightAngle)
            .Check("steerMax", s.SteerMax, 0, RightAngle).Check("steerRate", s.SteerRate, 0, 20).Check("wheelbase", s.Wheelbase, 0, Reach)
            .Check("pivotAxis", spec.PivotAxis.Length(), 1e-3f, Reach)
            .Check("pivot", spec.Pivot, -Reach, Reach).Check("bogiePivot", spec.BogiePivot, -Reach, Reach)
            .Check("hubFront", spec.HubFront, -Reach, Reach).Check("hubMiddle", spec.HubMiddle, -Reach, Reach)
            .Check("hubRear", spec.HubRear, -Reach, Reach).Check("steerPivotFront", spec.SteerPivotFront, -Reach, Reach)
            .Check("steerPivotRear", spec.SteerPivotRear, -Reach, Reach)
            .Check("massCentreRocker", spec.MassCentreRocker, -Reach, Reach).Check("massCentreBogie", spec.MassCentreBogie, -Reach, Reach);
        float mass = s.MassRocker + s.MassBogie + s.MassBase;
        return (r.Bad is null ? spec with { PivotAxis = Vector3.Normalize(spec.PivotAxis) } : null, r, mass);
    }

    private static Vector3 Vec(float[]? v) => v is { Length: 3 } ? new Vector3(v[0], v[1], v[2]) : new Vector3(float.NaN);

    /// <summary>The first number found outside its range, as a phrase for the problems.</summary>
    private sealed class Ranges
    {
        public string? Bad;

        public Ranges Check(string name, float value, float min, float max)
        {
            if (Bad is null && !(value >= min && value <= max))
                Bad = FormattableString.Invariant($"{name} {value:G4} outside {min:G4} to {max:G4}");
            return this;
        }

        public Ranges Check(string name, Vector3 value, float min, float max) =>
            Check(name + ".x", value.X, min, max).Check(name + ".y", value.Y, min, max).Check(name + ".z", value.Z, min, max);
    }
}

// The file's shape (rover-parts.json), one entry at a time. Missing numbers read as 0 and are caught by the ranges above.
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
    public float SpeedChange { get; set; }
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
    public float[]? TieOuter { get; set; }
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
[JsonSerializable(typeof(WheelJson))]
[JsonSerializable(typeof(MotorJson))]
[JsonSerializable(typeof(SuspensionJson))]
[JsonSerializable(typeof(BodyJson))]
internal sealed partial class PartsJson : JsonSerializerContext;
