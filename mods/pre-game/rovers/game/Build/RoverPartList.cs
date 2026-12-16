using System.Text.Json;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// Which part ids are rover parts and what kind, with the few wheel numbers the adapter needs to find the ground
/// (radius, width, hub offset). Read from every RoverParts/*.json beside the assembly, so parts of other systems join
/// in. The full physics catalogue is the physics project's; this list only lets the adapter see rovers.
/// </summary>
internal sealed class RoverPartList
{
    public enum Family : byte { None, Wheel, Motor, Suspension, Core, Battery, Chassis }

    public readonly record struct WheelSize(float Radius, float Width, float CentreY);

    private readonly Dictionary<string, Family> _families = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WheelSize> _wheels = new(StringComparer.Ordinal);

    public int Count => _families.Count;

    public Family FamilyOf(string partId) => _families.TryGetValue(partId, out Family f) ? f : Family.None;

    public bool TryGetWheel(string partId, out WheelSize wheel) => _wheels.TryGetValue(partId, out wheel);

    public static RoverPartList Load(string folder, List<string> problems)
    {
        var list = new RoverPartList();
        if (!Directory.Exists(folder))
        {
            problems.Add($"no rover parts folder at {folder}");
            return list;
        }
        foreach (string file in Directory.EnumerateFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                list.Read(doc.RootElement);
            }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException)
            {
                problems.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }
        if (list.Count == 0) problems.Add("no rover parts found");
        return list;
    }

    private void Read(JsonElement root)
    {
        Add(root, "motors", Family.Motor);
        Add(root, "suspensions", Family.Suspension);
        Add(root, "cores", Family.Core);
        Add(root, "batteries", Family.Battery);
        Add(root, "chassis", Family.Chassis);
        if (!root.TryGetProperty("wheels", out JsonElement wheels)) return;
        foreach (JsonProperty wheel in wheels.EnumerateObject())
        {
            _families[wheel.Name] = Family.Wheel;
            JsonElement w = wheel.Value;
            float centreY = w.TryGetProperty("centreY", out JsonElement c) ? c.GetSingle() : 0;
            _wheels[wheel.Name] = new WheelSize(w.GetProperty("radius").GetSingle(), w.GetProperty("width").GetSingle(), centreY);
        }
    }

    private void Add(JsonElement root, string section, Family family)
    {
        if (!root.TryGetProperty(section, out JsonElement parts)) return;
        foreach (JsonProperty part in parts.EnumerateObject()) _families[part.Name] = family;
    }
}
