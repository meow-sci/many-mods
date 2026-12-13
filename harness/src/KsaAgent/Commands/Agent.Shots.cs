using System.Globalization;
using System.Text.Json.Nodes;
using KsaAgent.Bridge;
using KsaAgent.Common;
using KsaAgent.Configuration;
using KsaAgent.Imaging;
using KsaAgent.Protocol;

namespace KsaAgent.Commands;

internal sealed partial class Agent
{
    /// <summary>The folder, inside each selected mod's folder, where a bare shot list name is looked for.</summary>
    public const string ShotListFolder = "tests/game/shots";

    /// <summary>Reads and validates a shot list without a game. Whether its commands exist is only known in the game.</summary>
    public JsonObject CheckShots(string path)
    {
        (string file, _, ShotList list) = LoadShots(path);
        return new JsonObject
        {
            ["ok"] = true,
            ["checked"] = true,
            ["name"] = list.Name,
            ["description"] = list.Description,
            ["file"] = file,
            ["pictures"] = list.Shots.Count(s => s.Picture),
            ["scenes"] = list.Shots.Count(s => !s.Picture),
            ["calls"] = JsonText.Strings(list.Methods.Order(StringComparer.Ordinal)),
        };
    }

    /// <summary>
    /// Hands a whole shot list to the game (<c>capture.shots</c>) and waits for it to end. The reply is the summary;
    /// every picture's timing and recorded results are in the manifest it names.
    /// </summary>
    public JsonObject Shots(string path, string? outDir, bool sheet)
    {
        (_, JsonObject root, ShotList list) = LoadShots(path);
        string folder = outDir is not null
            ? context.Resolve(outDir)
            : Path.Combine(Layout.OutDir, $"{(ConfigLoader.IsFolderName(list.Name) ? list.Name : "shots")}-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}");
        root["folder"] = folder;
        using BridgeClient client = OpenBridge();
        Log.Info($"{list.Shots.Count(s => s.Picture)} pictures into {folder}");
        JsonObject reply = client.Call("capture.shots", root, BridgeProtocol.MaxTimeoutMs);
        if ((bool?)reply["ok"] != true || reply["result"] is not JsonObject manifest)
        {
            throw new AgentException(ErrorCodes.BridgeError,
                $"capture.shots failed: {(string?)reply["error"]?["code"]}: {(string?)reply["error"]?["message"]}",
                new JsonObject { ["reply"] = reply.DeepClone() });
        }

        JsonArray shots = manifest["shots"] as JsonArray ?? [];
        var failures = new JsonArray();
        foreach (JsonNode? shot in shots.Where(s => (bool?)s?["ok"] != true))
        {
            failures.Add(new JsonObject { ["name"] = shot?["name"]?.DeepClone(), ["error"] = shot?["error"]?.DeepClone() });
        }

        var result = new JsonObject { ["ok"] = failures.Count == 0 };
        foreach (string key in (string[])["name", "folder", "manifest", "pictures", "failed", "skipped", "endedAt", "seconds", "frames"])
        {
            result[key] = manifest[key]?.DeepClone();
        }

        result["failures"] = failures;
        if (failures.Count > 0)
        {
            result["error"] = new JsonObject
            {
                ["code"] = ErrorCodes.BridgeError,
                ["message"] = $"{failures.Count} of the list's entries failed, the first: {(string?)failures[0]?["name"]}: {(string?)failures[0]?["error"]}",
            };
        }

        result["sheet"] = sheet ? ShotSheet(shots, folder) : null;
        return result;
    }

    private string? ShotSheet(JsonArray shots, string folder)
    {
        List<SheetCell> cells = [.. shots
            .Where(s => s?["path"] is not null && File.Exists((string?)s["path"]))
            .Take(ContactSheet.MaxCells)
            .Select(s => new SheetCell((string)s!["name"]!, Png.Load((string)s["path"]!)))];
        if (cells.Count == 0)
        {
            return null;
        }

        string path = Path.Combine(folder, "sheet.png");
        Png.Save(ContactSheet.Build(cells, 0, ContactSheet.DefaultMaxWidth), path);
        return path;
    }

    private (string File, JsonObject Root, ShotList List) LoadShots(string path)
    {
        string file = ResolveModFile(path, ShotListFolder);
        if (!File.Exists(file))
        {
            throw new AgentException(ErrorCodes.NotFound, $"The shot list {file} does not exist.");
        }

        JsonObject root;
        try
        {
            root = JsonText.ParseObject(File.ReadAllText(file));
        }
        catch (FormatException error)
        {
            throw new AgentException(ErrorCodes.ShotsInvalid, $"{file}: {error.Message}");
        }

        return ShotList.TryParse(root, Path.GetFileNameWithoutExtension(file), out List<string> problems) is { } list
            ? (file, root, list)
            : throw new AgentException(
                ErrorCodes.ShotsInvalid,
                $"{file} has {problems.Count} problem(s):\n  " + string.Join("\n  ", problems),
                new JsonObject { ["problems"] = JsonText.Strings(problems) });
    }
}
