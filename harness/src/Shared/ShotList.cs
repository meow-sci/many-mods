using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KsaAgent.Protocol;

/// <summary>A bridge command a shot makes: to set the scene, to watch it settle, or to record something beside the picture.</summary>
internal sealed record ShotCall(string Method, JsonObject Params, bool Optional);

/// <summary>
/// One thing that has to hold before a picture is taken. Every value the path finds must meet it, and it must find at
/// least one.
/// </summary>
/// <param name="Steady">How far a value may move while it is being held; 0 means it may not change.</param>
internal sealed record ShotCondition(ShotPath Path, bool HasEquals, JsonNode? EqualsValue, double? Min, double? Max, double? Steady);

/// <summary>When the scene has come to rest: a command asked once a frame, and what its result must show for how long.</summary>
internal sealed record ShotSettle(ShotCall Call, IReadOnlyList<ShotCondition> Until, int HoldFrames, double HoldSeconds, double TimeoutSeconds);

/// <summary>
/// One entry of a shot list: set the scene, let it settle, take the picture, record. Without a picture it only sets
/// the scene for the entries after it.
/// </summary>
internal sealed record Shot(
    string Name,
    bool Picture,
    IReadOnlyList<ShotCall> Calls,
    ShotSettle? Settle,
    int WarmFrames,
    IReadOnlyList<KeyValuePair<string, ShotCall>> Record,
    bool Ui,
    bool Hud,
    int Scale);

/// <summary>
/// A list of pictures the bridge takes one after another without asking anyone in between (<c>capture.shots</c>).
/// Compiled into the bridge, which runs lists, and the controller, which checks a file without a game.
/// </summary>
internal sealed partial class ShotList
{
    public const int MaxShots = 5000;

    private static readonly string[] TopKeys = ["name", "description", "fps", "stopOnError", "defaults", "shots"];
    private static readonly string[] DefaultKeys = ["settle", "warmFrames", "record", "ui", "hud", "scale"];
    private static readonly string[] ShotKeys = ["name", "picture", "calls", .. DefaultKeys];
    private static readonly string[] CallKeys = ["call", "params", "optional"];

    public required string Name { get; init; }

    public required string Description { get; init; }

    /// <summary>Frame-rate cap while the list runs; 0 is uncapped, null leaves the bridge's own cap.</summary>
    public required double? Fps { get; init; }

    /// <summary>End the list at the first failed picture. A failed entry without a picture always ends it.</summary>
    public required bool StopOnError { get; init; }

    public required IReadOnlyList<Shot> Shots { get; init; }

    /// <summary>Every command the list uses, once each.</summary>
    public IEnumerable<string> Methods => Shots
        .SelectMany(s => s.Calls.Concat(s.Record.Select(r => r.Value)).Concat(s.Settle is null ? [] : [s.Settle.Call]))
        .Select(c => c.Method)
        .Distinct(StringComparer.Ordinal);

    /// <summary>Reads a list. Keys in <paramref name="ignore"/> belong to whoever carries it and are not looked at.</summary>
    /// <returns>The list, or null with every problem found.</returns>
    public static ShotList? TryParse(JsonObject root, string fallbackName, out List<string> problems, params string[] ignore)
    {
        var found = new List<string>();
        problems = found;
        Unknown(root, [.. TopKeys, .. ignore], "the list", found);
        string name = Text(root, "name", "the list", found) ?? fallbackName;
        string description = Text(root, "description", "the list", found) ?? string.Empty;
        double? fps = Number(root, "fps", 0, 1000, "the list", found);
        bool stop = Bool(root, "stopOnError", "the list", found) ?? false;
        JsonObject defaults = [];
        if (root["defaults"] is JsonObject given)
        {
            defaults = given;
            Unknown(defaults, DefaultKeys, "defaults", found);
        }
        else if (root["defaults"] is not null)
        {
            found.Add("'defaults' must be an object");
        }

        if (root["shots"] is not JsonArray { Count: > 0 } list)
        {
            found.Add("'shots' must be an array with at least one entry");
            return null;
        }

        if (list.Count > MaxShots)
        {
            found.Add($"'shots' has {list.Count} entries; {MaxShots} is the most");
            return null;
        }

        var shots = new List<Shot>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is JsonObject entry)
            {
                shots.Add(Entry(entry, i, defaults, names, found));
            }
            else
            {
                found.Add($"shots[{i}]: must be an object");
            }
        }

        return found.Count > 0
            ? null
            : new ShotList { Name = name, Description = description, Fps = fps, StopOnError = stop, Shots = shots };
    }

    private static Shot Entry(JsonObject entry, int index, JsonObject defaults, HashSet<string> names, List<string> problems)
    {
        string where = $"shots[{index}]";
        string? name = Text(entry, "name", where, problems);
        if (name is null || !NamePattern().IsMatch(name))
        {
            problems.Add($"{where}: 'name' must be a file name made of letters, digits, '.', '-' and '_'");
        }
        else
        {
            where += $" '{name}'";
            if (!names.Add(name))
            {
                problems.Add($"{where}: another entry has the same name");
            }
        }

        Unknown(entry, ShotKeys, where, problems);
        bool picture = Bool(entry, "picture", where, problems) ?? true;

        // What an entry says itself, else the default; an explicit null switches a default off. The defaults are for
        // pictures: an entry that only sets the scene waits and records only when it asks to.
        JsonObject From(string key) => !picture || entry.ContainsKey(key) ? entry : defaults;

        return new Shot(
            name ?? string.Empty,
            picture,
            Calls(entry["calls"], $"{where}: calls", problems),
            Settle(From("settle")["settle"], $"{where}: settle", problems),
            (int)(Number(From("warmFrames"), "warmFrames", 0, 10_000, where, problems, whole: true) ?? 0),
            Record(From("record")["record"], $"{where}: record", problems),
            Bool(From("ui"), "ui", where, problems) ?? false,
            Bool(From("hud"), "hud", where, problems) ?? false,
            (int)(Number(From("scale"), "scale", 1, 8, where, problems, whole: true) ?? 1));
    }

    private static List<ShotCall> Calls(JsonNode? node, string where, List<string> problems)
    {
        var calls = new List<ShotCall>();
        if (node is JsonArray list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (Call(list[i], $"{where}[{i}]", CallKeys, problems) is { } call)
                {
                    calls.Add(call);
                }
            }
        }
        else if (node is not null)
        {
            problems.Add($"{where} must be an array");
        }

        return calls;
    }

    private static ShotCall? Call(JsonNode? node, string where, string[] keys, List<string> problems)
    {
        if (node is not JsonObject map)
        {
            problems.Add($"{where} must be an object with 'call'");
            return null;
        }

        Unknown(map, keys, where, problems);
        string? method = Text(map, "call", where, problems);
        if (string.IsNullOrWhiteSpace(method))
        {
            problems.Add($"{where}: 'call' must name a bridge command");
            return null;
        }

        if (map["params"] is not (null or JsonObject))
        {
            problems.Add($"{where}: 'params' must be an object");
            return null;
        }

        return new ShotCall(method.Trim(), map["params"] as JsonObject ?? [], Bool(map, "optional", where, problems) ?? false);
    }

    private static List<KeyValuePair<string, ShotCall>> Record(JsonNode? node, string where, List<string> problems)
    {
        var record = new List<KeyValuePair<string, ShotCall>>();
        if (node is JsonObject map)
        {
            foreach ((string key, JsonNode? value) in map)
            {
                if (Call(value, $"{where}.{key}", CallKeys, problems) is { } call)
                {
                    record.Add(new(key, call));
                }
            }
        }
        else if (node is not null)
        {
            problems.Add($"{where} must be an object of name: {{call, params}}");
        }

        return record;
    }

    private static ShotSettle? Settle(JsonNode? node, string where, List<string> problems)
    {
        if (node is null)
        {
            return null;
        }

        string[] keys = ["call", "params", "until", "holdFrames", "holdSeconds", "timeoutSeconds"];
        if (Call(node, where, keys, problems) is not { } call)
        {
            return null;
        }

        JsonObject map = node.AsObject();
        var until = new List<ShotCondition>();
        if (map["until"] is JsonArray { Count: > 0 } conditions)
        {
            for (int i = 0; i < conditions.Count; i++)
            {
                if (Condition(conditions[i], $"{where}.until[{i}]", problems) is { } condition)
                {
                    until.Add(condition);
                }
            }
        }
        else
        {
            problems.Add($"{where}: 'until' must be an array with at least one condition");
        }

        return new ShotSettle(
            call,
            until,
            (int)(Number(map, "holdFrames", 1, 10_000, where, problems, whole: true) ?? 3),
            Number(map, "holdSeconds", 0, 600, where, problems) ?? 0.0,
            Number(map, "timeoutSeconds", 0.1, 3600, where, problems) ?? 30.0);
    }

    private static ShotCondition? Condition(JsonNode? node, string where, List<string> problems)
    {
        if (node is not JsonObject map)
        {
            problems.Add($"{where} must be an object with 'path'");
            return null;
        }

        Unknown(map, ["path", "equals", "min", "max", "steady"], where, problems);
        if (ShotPath.TryParse(Text(map, "path", where, problems) ?? string.Empty) is not { } path)
        {
            problems.Add($"{where}: 'path' must look like craft[0].gas.cells, or craft[*].gas.cells for every one");
            return null;
        }

        bool equals = map.ContainsKey("equals");
        double? min = Number(map, "min", double.MinValue, double.MaxValue, where, problems);
        double? max = Number(map, "max", double.MinValue, double.MaxValue, where, problems);
        double? steady = Number(map, "steady", 0, double.MaxValue, where, problems);
        if (!equals && min is null && max is null && steady is null)
        {
            problems.Add($"{where} needs at least one of equals, min, max, steady");
        }

        return new ShotCondition(path, equals, map["equals"]?.DeepClone(), min, max, steady);
    }

    private static void Unknown(JsonObject map, string[] allowed, string where, List<string> problems)
    {
        foreach ((string key, _) in map)
        {
            if (!allowed.Contains(key, StringComparer.Ordinal))
            {
                problems.Add($"{where}: unknown key '{key}' (expected {string.Join(", ", allowed)})");
            }
        }
    }

    private static string? Text(JsonObject map, string key, string where, List<string> problems)
    {
        switch (map[key])
        {
            case null:
                return null;
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                return value.GetValue<string>();
            default:
                problems.Add($"{where}: '{key}' must be a string");
                return null;
        }
    }

    private static bool? Bool(JsonObject map, string key, string where, List<string> problems)
    {
        switch (map[key])
        {
            case null:
                return null;
            case JsonValue value when value.GetValueKind() is JsonValueKind.True or JsonValueKind.False:
                return value.GetValue<bool>();
            default:
                problems.Add($"{where}: '{key}' must be true or false");
                return null;
        }
    }

    private static double? Number(JsonObject map, string key, double min, double max, string where, List<string> problems, bool whole = false)
    {
        if (map[key] is null)
        {
            return null;
        }

        if (ShotPath.Number(map[key]) is { } number && number >= min && number <= max && (!whole || number == Math.Floor(number)))
        {
            return number;
        }

        string range = min == double.MinValue ? string.Empty
            : max == double.MaxValue ? string.Create(CultureInfo.InvariantCulture, $" of {min} or more")
            : string.Create(CultureInfo.InvariantCulture, $" from {min} to {max}");
        problems.Add($"{where}: '{key}' must be a {(whole ? "whole number" : "number")}{range}");
        return null;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._\-]*$")]
    private static partial Regex NamePattern();
}

/// <summary>
/// A place in a command's result: member names joined by dots, with <c>[n]</c> for one item of an array and
/// <c>[*]</c> for all of them.
/// </summary>
internal sealed partial class ShotPath
{
    private readonly string _text;
    private readonly string[] _steps;

    private ShotPath(string text)
    {
        _text = text;
        _steps = text.Replace("[", ".[").Split('.', StringSplitOptions.RemoveEmptyEntries);
    }

    public static ShotPath? TryParse(string text) => Pattern().IsMatch(text) ? new ShotPath(text) : null;

    /// <summary>The values at this place. A missing member gives none at all, so "not there yet" never counts as settled.</summary>
    public List<JsonNode?> Find(JsonNode? root)
    {
        List<JsonNode?> at = [root];
        foreach (string step in _steps)
        {
            List<JsonNode?> next = [];
            foreach (JsonNode? node in at)
            {
                if (step == "[*]" && node is JsonArray all)
                {
                    next.AddRange(all);
                }
                else if (step[0] == '[' && node is JsonArray array &&
                    int.TryParse(step.AsSpan(1, step.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < array.Count)
                {
                    next.Add(array[index]);
                }
                else if (step[0] != '[' && node is JsonObject map && map.TryGetPropertyValue(step, out JsonNode? member))
                {
                    next.Add(member);
                }
                else
                {
                    return [];
                }
            }

            at = next;
        }

        return at;
    }

    public static double? Number(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number &&
        double.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)
            ? number
            : null;

    public override string ToString() => _text;

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_\-]*(\.[A-Za-z_][A-Za-z0-9_\-]*|\[(\d{1,6}|\*)\])*$")]
    private static partial Regex Pattern();
}
