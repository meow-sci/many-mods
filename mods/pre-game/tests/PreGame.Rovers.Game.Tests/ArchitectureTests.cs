using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MeowSci.PreGame.Rovers.Game.Tests;

/// <summary>The part data line (docs/contracts.md): no part id in the code, and every attribute our parts write is one the
/// game-side reader knows.</summary>
internal static class ArchitectureTests
{
    public static readonly (string, Action)[] All =
    [
        ("Architecture: no part id of any asset XML in the code of src, rovers/game and rovers/physics", No_part_ids_in_code),
        ("Part XML: every attribute and child of our PreGame elements is a field of its type in RoverPartXml.cs", Attributes_are_known),
    ];

    private static DirectoryInfo Mod()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "mods/pre-game/PreGame.csproj"))) return new DirectoryInfo(Path.Combine(dir.FullName, "mods/pre-game"));
        throw new DirectoryNotFoundException("mods/pre-game");
    }

    private static void No_part_ids_in_code()
    {
        DirectoryInfo mod = Mod();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string xml in Directory.EnumerateFiles(Path.Combine(mod.FullName, "assets"), "*.xml"))
            foreach (XElement part in XDocument.Load(xml).Root!.Elements().Where(e => e.Name.LocalName is "Part" or "SubPart"))
                if (part.Attribute("Id")?.Value is { Length: > 0 } id) ids.Add(id);
        Check.True(ids.Count > 20, $"part ids found ({ids.Count})");
        var hits = new List<string>();
        foreach (string folder in new[] { "src", "rovers/game", "rovers/physics" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(mod.FullName, folder), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
                string text = File.ReadAllText(file);
                foreach (Match m in Regex.Matches(text, "\"([A-Za-z0-9_]+)\""))
                    if (ids.Contains(m.Groups[1].Value)) hits.Add($"{Path.GetRelativePath(mod.FullName, file)}: {m.Groups[1].Value}");
            }
        Check.True(hits.Count == 0, "part ids in code: " + string.Join(", ", hits));
    }

    private static void Attributes_are_known()
    {
        DirectoryInfo mod = Mod();
        string code = File.ReadAllText(Path.Combine(mod.FullName, "rovers/game/Build/RoverPartXml.cs"));
        // Fields per class: the text from "class X" to the next "class ".
        var fields = new Dictionary<string, HashSet<string>>();
        foreach (Match c in Regex.Matches(code, @"class (PreGame\w+)\s*:\s*(\w+)"))
        {
            int start = c.Index, end = code.IndexOf("\npublic ", start + 1, StringComparison.Ordinal);
            string body = code[start..(end < 0 ? code.Length : end)];
            var set = new HashSet<string>(Regex.Matches(body, @"public (?:float|int|string\??|PreGameVector\?) (\w+)").Select(m => m.Groups[1].Value));
            if (c.Groups[2].Value == "PreGameBody") set.UnionWith(["Size"]);
            // Every element is a game TemplateDataBase and so also takes the game's Key attribute (PreGameSeat Key="OpenSeat").
            set.Add("Key");
            fields[c.Groups[1].Value] = set;
        }
        Check.True(fields.Count == 10, $"element types found ({fields.Count})");
        int seen = 0;
        var unknown = new List<string>();
        foreach (string xml in Directory.EnumerateFiles(Path.Combine(mod.FullName, "assets"), "*.xml"))
            foreach (XElement el in XDocument.Load(xml).Descendants().Where(e => e.Name.LocalName.StartsWith("PreGame", StringComparison.Ordinal)))
            {
                seen++;
                if (!fields.TryGetValue(el.Name.LocalName, out HashSet<string>? known)) { unknown.Add(el.Name.LocalName); continue; }
                foreach (string name in el.Attributes().Select(a => a.Name.LocalName).Concat(el.Elements().Select(e => e.Name.LocalName)))
                    if (!known.Contains(name)) unknown.Add($"{el.Name.LocalName}.{name}");
            }
        Check.True(seen >= 24, $"PreGame elements in the XML ({seen})");
        Check.True(unknown.Count == 0, "unknown: " + string.Join(", ", unknown));
    }
}
