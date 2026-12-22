using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>The provider's independence and the part data line (docs/contracts.md): no part id in the code, and every
/// attribute our parts write is one the game-side reader knows.</summary>
internal static class ArchitectureTests
{
    public static readonly (string, Action)[] All =
    [
        ("Architecture: rover physics references only the base library", Physics_references_nothing_of_ours_or_the_game),
        ("Architecture: no OutOfOptions project references ooo-launch-complex", No_pre_game_references),
        ("Architecture: no part id of any asset XML in the code of src, rovers/game and rovers/physics", No_part_ids_in_code),
        ("Part XML: every attribute and child of our OutOfOptions elements is a field of its type in RoverPartXml.cs", Attributes_are_known),
    ];

    private static DirectoryInfo Mod()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "mods/ooo-rovers-core/OutOfOptions.csproj"))) return new DirectoryInfo(Path.Combine(dir.FullName, "mods/ooo-rovers-core"));
        throw new DirectoryNotFoundException("mods/ooo-rovers-core");
    }

    private static void Physics_references_nothing_of_ours_or_the_game()
    {
        string folder = Path.Combine(Mod().FullName, "rovers", "physics");
        string project = Path.Combine(folder, "OutOfOptions.Rovers.Physics.csproj");
        Check.True(File.Exists(project), "rover physics project is missing");
        var root = XDocument.Load(project).Root!;
        foreach (string item in new[] { "ProjectReference", "PackageReference", "Reference", "HostAssembly", "Import" })
            Check.True(!root.Descendants(item).Any(), $"rover physics declares {item}");
        foreach (string flag in new[] { "UseStarMapApi", "UseHarmony" })
            Check.True(!root.Descendants(flag).Any(e => e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)),
                $"rover physics sets {flag}");

        string bin = Path.Combine(folder, "bin");
        string[] assemblies = Directory.GetFiles(bin, "MeowSci.OutOfOptions.Rovers.Physics.dll", SearchOption.AllDirectories);
        Check.True(assemblies.Length > 0, "no built rover physics assembly found");
        foreach (string dll in assemblies)
        {
            using var stream = File.OpenRead(dll);
            using var pe = new PEReader(stream);
            var metadata = pe.GetMetadataReader();
            foreach (var handle in metadata.AssemblyReferences)
            {
                string name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
                bool baseLibrary = name is "netstandard" or "mscorlib" or "System" || name.StartsWith("System.", StringComparison.Ordinal)
                    || name.StartsWith("Microsoft.Win32.", StringComparison.Ordinal);
                Check.True(baseLibrary, $"{dll} references {name}");
            }
        }
    }

    private static void No_pre_game_references()
    {
        DirectoryInfo mod = Mod();
        string preGame = Path.Combine(mod.Parent!.FullName, "ooo-launch-complex") + Path.DirectorySeparatorChar;
        foreach (string project in Directory.EnumerateFiles(mod.FullName, "*.csproj", SearchOption.AllDirectories).Where(NotBuildOutput))
        foreach (var reference in XDocument.Load(project).Root!.Descendants("ProjectReference"))
        {
            string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, reference.Attribute("Include")!.Value));
            Check.True(!path.StartsWith(preGame, StringComparison.OrdinalIgnoreCase), $"{project} references ooo-launch-complex");
        }
    }

    private static bool NotBuildOutput(string path)
    {
        string[] parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return !parts.Contains("bin") && !parts.Contains("obj");
    }

    private static void No_part_ids_in_code()
    {
        DirectoryInfo mod = Mod();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string xml in Directory.EnumerateFiles(Path.Combine(mod.Parent!.FullName, "ooo-rovers", "assets"), "*.xml"))
            foreach (XElement part in XDocument.Load(xml).Root!.Elements().Where(e => e.Name.LocalName is "Part" or "SubPart"))
                if (part.Attribute("Id")?.Value is { Length: > 0 } id) ids.Add(id);
        Check.True(ids.Count > 20, $"part ids found ({ids.Count})");
        var hits = new List<string>();
        foreach (string folder in new[] { "src", "rovers/game", "rovers/physics" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(mod.FullName, folder), "*.cs", SearchOption.AllDirectories).Where(NotBuildOutput))
            {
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
        foreach (Match c in Regex.Matches(code, @"class (OutOfOptions\w+)\s*:\s*(\w+)"))
        {
            int start = c.Index, end = code.IndexOf("\npublic ", start + 1, StringComparison.Ordinal);
            string body = code[start..(end < 0 ? code.Length : end)];
            var set = new HashSet<string>(Regex.Matches(body, @"public (?:float|int|string\??|OutOfOptions(?:Vector|Sound|MotorSound)\?) (\w+)").Select(m => m.Groups[1].Value));
            if (c.Groups[2].Value == "OutOfOptionsBody") set.UnionWith(["Size"]);
            // Every element is a game TemplateDataBase and so also takes the game's Key attribute (OutOfOptionsSeat Key="OpenSeat").
            set.Add("Key");
            fields[c.Groups[1].Value] = set;
        }
        Check.True(fields.Count == 12, $"element types found ({fields.Count})");
        int seen = 0;
        var unknown = new List<string>();
        foreach (string xml in Directory.EnumerateFiles(Path.Combine(mod.Parent!.FullName, "ooo-rovers", "assets"), "*.xml")
            .Concat(Directory.EnumerateFiles(Path.Combine(mod.FullName, "tests/game/mods"), "*.xml", SearchOption.AllDirectories)))
            foreach (XElement el in XDocument.Load(xml).Descendants("Components").Elements().Where(e => e.Name.LocalName.StartsWith("OutOfOptions", StringComparison.Ordinal)))
            {
                seen++;
                if (!fields.TryGetValue(el.Name.LocalName, out HashSet<string>? known)) { unknown.Add(el.Name.LocalName); continue; }
                foreach (string name in el.Attributes().Select(a => a.Name.LocalName).Concat(el.Elements().Select(e => e.Name.LocalName)))
                    if (!known.Contains(name)) unknown.Add($"{el.Name.LocalName}.{name}");
            }
        Check.True(seen >= 24, $"OutOfOptions elements in the XML ({seen})");
        Check.True(unknown.Count == 0, "unknown: " + string.Join(", ", unknown));
    }
}
