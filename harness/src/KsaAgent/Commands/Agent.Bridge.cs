using System.Globalization;
using System.Text.Json.Nodes;
using KsaAgent.Bridge;
using KsaAgent.Common;
using KsaAgent.Configuration;
using KsaAgent.Imaging;
using KsaAgent.Protocol;
using KsaAgent.Scenarios;

namespace KsaAgent.Commands;

internal sealed partial class Agent
{
    /// <summary>How long a screenshot may take: the bridge renders extra frames and writes a large PNG.</summary>
    public const int ShotTimeoutMs = 120_000;

    /// <summary>One bridge call. The result is the bridge's reply as it came (<c>ok</c>, <c>result</c> or <c>error</c>, <c>frame</c>, <c>ms</c>).</summary>
    public JsonObject Call(string method, JsonObject? parameters, int? timeoutMs)
    {
        if (string.IsNullOrWhiteSpace(method))
        {
            throw new AgentException(ErrorCodes.Usage, "The bridge method is missing, e.g. 'ksa-agent call bridge.status'.");
        }

        int timeout = timeoutMs ?? BridgeProtocol.DefaultTimeoutMs;
        if (timeout <= 0 || timeout > BridgeProtocol.MaxTimeoutMs)
        {
            throw new AgentException(ErrorCodes.Usage, $"The time limit must be between 1 and {BridgeProtocol.MaxTimeoutMs} ms.");
        }

        using BridgeClient client = OpenBridge();
        JsonObject reply = client.Call(method.Trim(), parameters ?? [], timeout);
        reply.Remove("id");
        return reply;
    }

    /// <summary>The bridge's command list (<c>bridge.commands</c>), as the bridge returns it.</summary>
    public JsonObject Commands(string? prefix)
    {
        JsonObject parameters = string.IsNullOrEmpty(prefix) ? [] : new JsonObject { ["prefix"] = prefix };
        return Call("bridge.commands", parameters, 10_000);
    }

    /// <summary>
    /// A screenshot through <c>capture.screenshot</c>, saved to <paramref name="options"/>' path (default
    /// <c>&lt;home&gt;/out/shot-&lt;UTC time&gt;.png</c>), plus a copy no wider than its max width beside it
    /// (<c>&lt;name&gt;.small.png</c>) when the shot is wider.
    /// </summary>
    public JsonObject Shot(ShotOptions options)
    {
        string path = options.Out is null
            ? Path.Combine(Layout.OutDir, $"shot-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}.png")
            : context.Resolve(options.Out);
        using BridgeClient client = OpenBridge();
        return TakeShot(client, path, options.Ui, options.Hud, options.Scale, options.WarmFrames, options.MaxWidth);
    }

    /// <summary>
    /// Reads and validates a scenario file without a game: the same complete check a run makes before its first
    /// step. An invalid file fails with <c>scenario_invalid</c> and every problem.
    /// </summary>
    public JsonObject CheckScenario(string path)
    {
        Scenario scenario = ScenarioParser.Load(ResolveScenario(path));
        return new JsonObject
        {
            ["ok"] = true,
            ["checked"] = true,
            ["name"] = scenario.Name,
            ["description"] = scenario.Description,
            ["file"] = scenario.File,
            ["steps"] = scenario.Steps.Count,
            ["calls"] = JsonText.Strings([.. scenario.Steps.OfType<CallStep>().Select(s => s.Method).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]),
            ["shots"] = JsonText.Strings([.. scenario.Steps.OfType<ShotStep>().Select(s => s.Name)]),
            ["expectations"] = scenario.Steps.OfType<ExpectStep>().Count(),
        };
    }

    /// <summary>Runs a scenario file against the running game and writes its report.json.</summary>
    public JsonObject RunScenario(string path, string? outDir, bool continueOnError)
    {
        Scenario scenario = ScenarioParser.Load(ResolveScenario(path));
        string folder = outDir is not null
            ? context.Resolve(outDir)
            : Path.Combine(Layout.OutDir, $"{(ConfigLoader.IsFolderName(scenario.Name) ? scenario.Name : "scenario")}-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}");
        using BridgeClient client = OpenBridge();
        return ScenarioRunner.Run(scenario, folder, continueOnError, new BridgeHost(this, client), Log);
    }

    /// <summary>The folder, inside each selected mod's folder, where a bare scenario name is looked for.</summary>
    public const string ScenarioFolder = "tests/game/scenarios";

    /// <summary>
    /// A scenario file: the path as given (relative to the working directory) when it exists, else a file of that
    /// name (with or without <c>.json</c>) in a selected mod's <c>tests/game/scenarios</c> or folder, else in the
    /// harness's own <c>scenarios</c> folder beside the base file (the shared <c>smoke</c>). So
    /// <c>ksa-agent --mod sky-fawkes run capsule</c> and <c>ksa-agent --mod blasto run smoke</c> work from the
    /// repository root.
    /// </summary>
    internal string ResolveScenario(string path) => ResolveModFile(path, ScenarioFolder);

    /// <summary>The same search for another kind of file, kept in <paramref name="modFolder"/> of a mod.</summary>
    private string ResolveModFile(string path, string modFolder)
    {
        string given = context.Resolve(path);
        if (File.Exists(given) || Path.IsPathRooted(path))
        {
            return given;
        }

        List<string> folders = [];
        foreach (ModLayer layer in Config.ModLayers)
        {
            folders.Add(Path.Combine(layer.Folder, modFolder));
            folders.Add(layer.Folder);
        }

        folders.Add(Path.Combine(Path.GetDirectoryName(Config.ConfigFile)!, "scenarios"));
        foreach (string folder in folders)
        {
            foreach (string name in (string[])[path, path + ".json"])
            {
                string candidate = Path.GetFullPath(name, folder);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return given;
    }

    internal JsonObject TakeShot(BridgeClient client, string path, bool ui, bool hud, int? scale, int? warmFrames, int maxWidth)
    {
        if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
        {
            throw new AgentException(ErrorCodes.Usage, $"The screenshot file must end in .png: {path}");
        }

        if (maxWidth < 0 || scale is < 1 || warmFrames is < 0)
        {
            throw new AgentException(ErrorCodes.Usage, "--max-width and --warm-frames must not be negative, and --scale must be at least 1.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var parameters = new JsonObject { ["path"] = path, ["ui"] = ui, ["hud"] = hud };
        if (scale is int s)
        {
            parameters["scale"] = s;
        }

        if (warmFrames is int frames)
        {
            parameters["warmFrames"] = frames;
        }

        JsonObject reply = client.Call("capture.screenshot", parameters, ShotTimeoutMs);
        if ((bool?)reply["ok"] != true)
        {
            throw new AgentException(ErrorCodes.BridgeError,
                $"capture.screenshot failed: {(string?)reply["error"]?["code"]}: {(string?)reply["error"]?["message"]}",
                new JsonObject { ["reply"] = reply.DeepClone() });
        }

        JsonObject shot = reply["result"] as JsonObject ?? [];
        string written = (string?)shot["path"] ?? path;
        if (!File.Exists(written))
        {
            throw new AgentException(ErrorCodes.BridgeError, $"capture.screenshot answered, but {written} does not exist.");
        }

        RgbaImage image = Png.Load(written);
        var result = new JsonObject
        {
            ["ok"] = true,
            ["path"] = written,
            ["width"] = image.Width,
            ["height"] = image.Height,
            ["bytes"] = new FileInfo(written).Length,
            ["small"] = null,
            ["frame"] = reply["frame"]?.DeepClone(),
            ["ms"] = reply["ms"]?.DeepClone(),
        };
        if (maxWidth > 0 && image.Width > maxWidth)
        {
            RgbaImage small = ImageOps.FitToWidth(image, maxWidth);
            string smallPath = Path.Combine(Path.GetDirectoryName(written)!, Path.GetFileNameWithoutExtension(written) + ".small.png");
            Png.Save(small, smallPath);
            result["small"] = new JsonObject
            {
                ["path"] = smallPath,
                ["width"] = small.Width,
                ["height"] = small.Height,
                ["bytes"] = new FileInfo(smallPath).Length,
            };
        }

        return result;
    }

    /// <summary>The scenario runner's (and startup calls') way to the running game.</summary>
    private sealed class BridgeHost(Agent agent, BridgeClient client) : IScenarioHost
    {
        public JsonObject Call(string method, JsonObject parameters, int timeoutMs)
        {
            JsonObject reply = client.Call(method, parameters, timeoutMs);
            reply.Remove("id");
            return reply;
        }

        public JsonObject Shot(ShotStep step, string path)
        {
            JsonObject shot = agent.TakeShot(client, path, step.Ui, step.Hud, step.Scale, step.WarmFrames, step.MaxWidth);
            shot.Remove("ok");
            return shot;
        }
    }
}
