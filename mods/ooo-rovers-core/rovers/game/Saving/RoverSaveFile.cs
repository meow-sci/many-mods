using System.Text.Json;
using System.Text.Json.Nodes;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>One rover's settings as saved beside a game save (docs/rovers/integration.md, "Saving").</summary>
/// <remarks><c>OnWheels</c> (added without a schema step: older files lack it and read as null) says the rover stood on its
/// own wheels. <c>Steer</c> (A and D: 0 steer, 1 crab, 2 spin), <c>Aids</c> (driver aid flags) and <c>Joints</c> (the
/// solver's joint angles, then each wheel's steering) and <c>RideOffsets</c> (the current spring adjustments in radians)
/// are optional. A missing field keeps its default.</remarks>
internal sealed record RoverSaved(string Vehicle, bool Power, float Limit, float SetSpeed, float RideHeight, double Distance, bool? OnWheels = null,
    int Steer = 0, int Aids = 7, float[]? Joints = null, DriveMode DriveMode = DriveMode.Car, float[]? RideOffsets = null,
    int TractionLevel = AidSettings.DefaultLevel, int SteeringLevel = AidSettings.DefaultLevel)
{
    public AidSettings Assists => AidSettings.FromFlags((DriveAids)Aids, TractionLevel, SteeringLevel);

    /// <summary>Restore the saved pose and spring settings together, before the first physics step.</summary>
    public bool RestoreJoints(RoverSolver? solver)
    {
        if (solver == null || Joints == null) return false;
        RoverState s = solver.State;
        if (Joints.Length != s.Q.Length + s.Steer.Length || (RideOffsets != null && RideOffsets.Length != s.Q.Length))
            return false;

        var coords = solver.Rig.Coords;
        for (int c = 0; c < s.Q.Length; c++)
        {
            var spec = coords[c];
            if (!spec.Locked && float.IsFinite(Joints[c]))
            {
                s.Q[c] = Math.Clamp(Joints[c], spec.Min, spec.Max);
                s.Qd[c] = 0;
            }
            // DriveControl ramps the spring's free angle toward the driver's target. A save can catch it mid-travel.
            float offset = RideOffsets?[c] ?? 0;
            solver.Drive.RideOffset[c] = !spec.Locked && spec.Spring > 0 && float.IsFinite(offset)
                ? Math.Clamp(offset, MathF.Min(0, 0.5f * spec.Min), MathF.Max(0, 0.5f * spec.Max)) : 0;
        }
        var wheels = solver.Rig.Wheels;
        for (int i = 0; i < s.Steer.Length; i++)
        {
            float v = Joints[s.Q.Length + i];
            if (float.IsFinite(v)) s.Steer[i] = Math.Clamp(v, -wheels[i].SteerLimit, wheels[i].SteerLimit);
        }
        return true;
    }
}

/// <summary>
/// <c>ooo-rovers-core.json</c> beside a save: <c>{"schema": 1, "rovers": {"vehicles": [...]}}</c>. Game-free, so it is checked headless.
/// A newer schema is left untouched and not used; a damaged file gives nothing and one problem line.
/// </summary>
internal static class RoverSaveFile
{
    public const string FileName = "ooo-rovers-core.json";
    public const int Schema = 1;

    // Probe only the envelope. KSA replaces the directory during Write, so a future
    // schema must be copied before then, including fields and formatting we don't know.
    public static byte[]? PreserveNewer(string directory)
    {
        string path = Path.Combine(directory, FileName);
        if (!File.Exists(path)) return null;
        using var file = File.OpenRead(path);
        try
        {
            using var document = JsonDocument.Parse(file);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("schema", out var schema) ||
                schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int version) || version <= Schema)
                return null;
        }
        catch (JsonException) { return null; }
        file.Position = 0;
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    public static string Write(IEnumerable<RoverSaved> rovers)
    {
        var list = new JsonArray();
        foreach (RoverSaved r in rovers)
            list.Add(new JsonObject
            {
                ["vehicle"] = r.Vehicle, ["power"] = r.Power, ["limit"] = Finite(r.Limit), ["setSpeed"] = Finite(r.SetSpeed),
                ["rideHeight"] = Finite(r.RideHeight), ["distance"] = double.IsFinite(r.Distance) ? r.Distance : 0,
                ["onWheels"] = r.OnWheels, ["steer"] = r.Steer, ["aids"] = (int)r.Assists.Enabled,
                ["tractionLevel"] = r.Assists.Traction, ["steeringLevel"] = r.Assists.Steering,
                ["driveMode"] = r.DriveMode.ToString(),
                ["joints"] = Angles(r.Joints), ["rideOffsets"] = Angles(r.RideOffsets),
            });
        return new JsonObject { ["schema"] = Schema, ["rovers"] = new JsonObject { ["vehicles"] = list } }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>The rovers by vehicle id; empty for a newer schema (<paramref name="newer"/>) or a damaged file (<paramref name="problem"/>).</summary>
    public static Dictionary<string, RoverSaved> Read(string text, out bool newer, out string? problem)
    {
        var result = new Dictionary<string, RoverSaved>(StringComparer.Ordinal);
        newer = false;
        problem = null;
        try
        {
            JsonNode root = JsonNode.Parse(text) ?? throw new JsonException("empty");
            int schema = root["schema"]?.GetValue<int>() ?? throw new JsonException("no schema");
            if (schema > Schema) { newer = true; return result; }
            if (root["rovers"]?["vehicles"] is not JsonArray list) throw new JsonException("no rovers.vehicles");
            foreach (JsonNode? n in list)
            {
                if (n?["vehicle"]?.GetValue<string>() is not { Length: > 0 } id) continue;
                result[id] = new RoverSaved(id, n["power"]?.GetValue<bool>() ?? true, Num(n, "limit"), Num(n, "setSpeed"),
                    Math.Clamp(Num(n, "rideHeight"), -1, 1), n["distance"]?.GetValue<double>() ?? 0, n["onWheels"]?.GetValue<bool>(),
                    Math.Clamp(n["steer"]?.GetValue<int>() ?? 0, 0, 2), (n["aids"]?.GetValue<int>() ?? 7) & 7,
                    ReadAngles(n["joints"]),
                    n["driveMode"] is JsonValue mode && mode.TryGetValue<string>(out var value) && value == nameof(DriveMode.Sticky)
                        ? DriveMode.Sticky : DriveMode.Car, ReadAngles(n["rideOffsets"]),
                    n["tractionLevel"]?.GetValue<int>() ?? AidSettings.DefaultLevel,
                    n["steeringLevel"]?.GetValue<int>() ?? AidSettings.DefaultLevel);
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            result.Clear();
            problem = "ooo-rovers-core.json could not be read, rover settings start fresh: " + ex.Message;
        }
        return result;
    }

    /// <summary>
    /// What a save writes: the rovers as they are, except those whose loaded settings they have not taken yet (no rig since
    /// the load), which keep the loaded settings; loaded settings of rovers not built at all are kept too.
    /// </summary>
    public static List<RoverSaved> Merge(IEnumerable<RoverSaved> live, IReadOnlyDictionary<string, RoverSaved> pending)
    {
        var list = new List<RoverSaved>();
        foreach (RoverSaved r in live) list.Add(pending.TryGetValue(r.Vehicle, out RoverSaved? waiting) ? waiting : r);
        foreach (RoverSaved waiting in pending.Values)
            if (!list.Exists(s => s.Vehicle == waiting.Vehicle)) list.Add(waiting);
        return list;
    }

    private static float Finite(float v) => float.IsFinite(v) ? v : 0;

    private static JsonArray? Angles(float[]? values) =>
        values == null ? null : new JsonArray([.. values.Select(v => (JsonNode?)JsonValue.Create(Finite(v)))]);

    private static float[]? ReadAngles(JsonNode? node) =>
        node is JsonArray array ? [.. array.Select(v => v?.GetValue<float>() ?? float.NaN)] : null;

    private static float Num(JsonNode n, string name) => n[name]?.GetValue<float>() is float v && float.IsFinite(v) ? v : 0;
}
