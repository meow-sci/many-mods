using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Harness command for the proving grounds' terrain (docs/game-tests.md, complex-proving).</summary>
internal static class ProvingAgentCommands
{
    [AgentCommand("complex.heights",
        Summary = "The ground's height through the game's own height function (GetTerrainHeightFromDirCcf, which the physics and the rovers "
            + "read) at site points, against the expected height: points [[name, x, y, h], ...] with h metres over layout.json terrainZ "
            + "(proving_terrain.height). Returns each point's game height over terrainZ and its error, the largest error and where.",
        Params = ["points:array! - [[name, x, y, h], ...]"])]
    internal static string Heights(string parameters)
    {
        var p = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters).RootElement;
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        double terrainZ = system.Layout!.TerrainZ;
        var rows = new JsonArray();
        double worst = 0, sum = 0;
        string? worstAt = null;
        int n = 0;
        foreach (var point in p.GetProperty("points").EnumerateArray())
        {
            string name = point[0].GetString() ?? "";
            double x = point[1].GetDouble(), y = point[2].GetDouble(), h = point[3].GetDouble();
            double game = site.TerrainHeight(x, y) - site.OriginHeight - terrainZ;
            double error = game - h;
            rows.Add(new JsonArray(name, x, y, Math.Round(h, 4), Math.Round(game, 4), Math.Round(error, 4)));
            sum += error * error;
            n++;
            if (Math.Abs(error) > Math.Abs(worst)) { worst = error; worstAt = name; }
        }
        return new JsonObject
        {
            ["count"] = n,
            ["maxError"] = Math.Round(Math.Abs(worst), 4),
            ["worst"] = Math.Round(worst, 4),
            ["worstAt"] = worstAt,
            ["rms"] = n > 0 ? Math.Round(Math.Sqrt(sum / n), 4) : 0,
            ["columns"] = new JsonArray("name", "x", "y", "expected", "game", "error"),
            ["points"] = rows,
        }.ToJsonString();
    }
}
