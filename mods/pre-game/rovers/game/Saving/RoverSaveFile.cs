using System.Text.Json;
using System.Text.Json.Nodes;

namespace MeowSci.PreGame.Rovers;

/// <summary>One rover's settings as saved beside a game save (docs/rovers/integration.md, "Saving").</summary>
internal sealed record RoverSaved(string Vehicle, bool Power, float Limit, float SetSpeed, float RideHeight, double Distance);

/// <summary>
/// <c>pre-game.json</c> beside a save: <c>{"schema": 1, "rovers": {"vehicles": [...]}}</c>. Game-free, so it is checked headless.
/// A newer schema is left untouched and not used; a damaged file gives nothing and one problem line.
/// </summary>
internal static class RoverSaveFile
{
    public const string FileName = "pre-game.json";
    public const int Schema = 1;

    public static string Write(IEnumerable<RoverSaved> rovers)
    {
        var list = new JsonArray();
        foreach (RoverSaved r in rovers)
            list.Add(new JsonObject
            {
                ["vehicle"] = r.Vehicle, ["power"] = r.Power, ["limit"] = Finite(r.Limit), ["setSpeed"] = Finite(r.SetSpeed),
                ["rideHeight"] = Finite(r.RideHeight), ["distance"] = double.IsFinite(r.Distance) ? r.Distance : 0,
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
                    Math.Clamp(Num(n, "rideHeight"), -1, 1), n["distance"]?.GetValue<double>() ?? 0);
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            result.Clear();
            problem = "pre-game.json could not be read, rover settings start fresh: " + ex.Message;
        }
        return result;
    }

    private static float Finite(float v) => float.IsFinite(v) ? v : 0;

    private static float Num(JsonNode n, string name) => n[name]?.GetValue<float>() is float v && float.IsFinite(v) ? v : 0;
}
