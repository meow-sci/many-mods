using System.Text.Json;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Lab;

/// <summary>
/// The five wheels as shipped, read from mods/ooo-rovers/assets/Content/rover-parts.json, so what is tuned here is
/// what ships. Ids drop the part prefix: OutOfOptions_Rover_WheelScout is WheelScout.
/// </summary>
public static class LabWheels
{
    private const string PartsFile = "mods/ooo-rovers/assets/Content/rover-parts.json";
    private const string PartPrefix = "OutOfOptions_Rover_";

    public static readonly WheelSpec[] All = Load();
    public static readonly WheelSpec Scout = Get("WheelScout");
    public static readonly WheelSpec Chevron = Get("WheelChevron");
    public static readonly WheelSpec FineTread = Get("WheelFineTread");
    public static readonly WheelSpec Mesh = Get("WheelMesh");
    public static readonly WheelSpec Spring = Get("WheelSpring");

    /// <summary>Mass each wheel carries on the rover it was drawn from, kg.</summary>
    public static float TypicalMass(WheelSpec wheel) => wheel.Id switch
    {
        "WheelScout" => 30f,
        "WheelChevron" => 150f,
        "WheelFineTread" => 170f,
        "WheelMesh" => 175f,
        "WheelSpring" => 150f,
        _ => 100f,
    };

    public static WheelSpec? Find(string name)
    {
        foreach (var wheel in All)
            if (wheel.Id.Equals(name, StringComparison.OrdinalIgnoreCase)
                || wheel.Id.Equals("Wheel" + name, StringComparison.OrdinalIgnoreCase)
                || (PartPrefix + wheel.Id).Equals(name, StringComparison.OrdinalIgnoreCase))
                return wheel;
        return null;
    }

    public static SoilDef? FindSoil(string name) => name.ToLowerInvariant() switch
    {
        "luna" => Soils.Luna,
        "mars" => Soils.Mars,
        "earth" => Soils.Earth,
        _ => null,
    };

    /// <summary>Surface gravity of the body each soil belongs to, m/s2.</summary>
    public static float Gravity(SoilDef soil) => soil.Id switch
    {
        "luna" => 1.62f,
        "mars" => 3.71f,
        _ => 9.81f,
    };

    private static WheelSpec Get(string id) =>
        Find(id) ?? throw new InvalidOperationException($"{PartsFile} has no wheel {PartPrefix}{id}");

    private static WheelSpec[] Load()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(FindPartsFile()));
        var wheels = new List<WheelSpec>();
        foreach (var part in json.RootElement.GetProperty("wheels").EnumerateObject())
        {
            var w = part.Value;
            float F(string key) => w.GetProperty(key).GetSingle();
            string id = part.Name.StartsWith(PartPrefix, StringComparison.Ordinal) ? part.Name[PartPrefix.Length..] : part.Name;
            wheels.Add(new WheelSpec(id, F("radius"), F("width"), F("crownDrop"), F("mass"), F("spinInertia"),
                F("radialStiffness"), F("stopTravel"), F("stopStiffness"), w.GetProperty("grousers").GetInt32(),
                F("grouserHeight"), F("rockGrip"), F("rollingResistance")));
        }
        return [.. wheels];
    }

    // The lab and the checks run from their build folders inside the repository: walk up until the file is there.
    private static string FindPartsFile()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, PartsFile);
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException($"{PartsFile} not found above {AppContext.BaseDirectory}");
    }
}
