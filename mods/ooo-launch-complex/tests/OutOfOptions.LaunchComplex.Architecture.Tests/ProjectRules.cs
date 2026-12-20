using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MeowSci.OutOfOptions.LaunchComplex.Architecture.Tests;

/// <summary>Rules read from the project files, sources and built assemblies of mods/ooo-launch-complex.</summary>
internal static class ProjectRules
{
    private static readonly string[] ExitHeadings = ["What the game lacks", "Signs that the game has its own", "Handing over"];

    private static readonly Lazy<string> Root = new(FindModRoot);

    public static void Contracts_reference_no_project()
    {
        string project = Path.Combine(Root.Value, "contracts", "OutOfOptions.LaunchComplex.Contracts.csproj");
        NoReferences(project);
        foreach (string dll in Built(project, "MeowSci.OutOfOptions.LaunchComplex.Contracts.dll"))
            OnlyBaseLibrary(dll);
    }

    public static void OutOfOptions_contracts_are_game_free_and_consumer_imports_only_them()
    {
        string provider = Path.GetFullPath(Path.Combine(Root.Value, "..", "ooo-rovers-core"));
        string contract = Path.Combine(provider, "contracts", "OutOfOptions.Contracts.csproj");
        NoReferences(contract);
        foreach (string dll in Built(contract, "MeowSci.OutOfOptions.Contracts.dll")) OnlyBaseLibrary(dll);

        foreach (string project in new[] { Path.Combine(Root.Value, "OutOfOptions.LaunchComplex.csproj"), Path.Combine(Root.Value, "complex/game/OutOfOptions.LaunchComplex.Complex.csproj") })
        {
            var references = XDocument.Load(project).Root!.Descendants("ProjectReference")
                .Where(r => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, r.Attribute("Include")!.Value))
                    .StartsWith(provider + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToArray();
            Check.Equal(1, references.Length, $"{Relative(project)} cross-mod reference count");
            Check.Equal(contract, Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, references[0].Attribute("Include")!.Value)),
                $"{Relative(project)} imports only the service contracts");
            Check.Equal("false", references[0].Attribute("Private")?.Value, $"{Relative(project)} must not copy the imported assembly");
        }

        string stage = Path.Combine(Root.Value, "..", "..", "artifacts", "stage", "ooo-launch-complex");
        if (Directory.Exists(stage))
        {
            string[] providerAssemblies = ["MeowSci.OutOfOptions.dll", "MeowSci.OutOfOptions.Contracts.dll",
                "MeowSci.OutOfOptions.Rovers.dll", "MeowSci.OutOfOptions.Rovers.Physics.dll"];
            foreach (string providerAssembly in providerAssemblies)
                Check.That(!File.Exists(Path.Combine(stage, providerAssembly)), "consumer stage must not ship rover core assemblies");
        }

        string manifest = File.ReadAllText(Path.Combine(Root.Value, "mod.toml"));
        Check.That(manifest.Contains("""ModId = "ooo-rovers-core" """ .Trim()) && manifest.Contains("Optional = false")
            && manifest.Contains("""ImportedAssemblies = ["MeowSci.OutOfOptions.Contracts"]"""), "missing required contract import");
        Check.That(File.ReadAllText(Path.Combine(provider, "mod.toml")).Contains("""ExportedAssemblies = ["MeowSci.OutOfOptions.Contracts"]"""),
            "missing service contract export");
    }

    public static void Complex_core_references_nothing_of_ours_or_the_game()
    {
        string project = Path.Combine(Root.Value, "complex", "core", "OutOfOptions.LaunchComplex.Complex.Core.csproj");
        NoReferences(project);
        foreach (string dll in Built(project, "MeowSci.OutOfOptions.LaunchComplex.Complex.Core.dll"))
            OnlyBaseLibrary(dll);
    }

    public static void No_system_references_another_system()
    {
        Check.That(SystemIsolation.SystemFolders(Root.Value).Any(), "no system folder found: the scan is broken");
        var problems = SystemIsolation.ProjectProblems(Root.Value);
        problems.AddRange(SystemIsolation.AssemblyProblems(Root.Value, HostFolder()));
        Check.That(problems.Count == 0, string.Join("; ", problems));
    }

    public static void Every_system_has_an_exit_page()
    {
        var declaration = new Regex(@"\bclass\s+\w+[^{;]*:[^{;]*\bISystem\b");
        var idProperty = new Regex(@"\bstring\s+Id\s*=>\s*""([^""]+)""");
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string system in SystemIsolation.SystemFolders(Root.Value))
        foreach (string source in Directory.EnumerateFiles(system, "*.cs", SearchOption.AllDirectories).Where(NotBuildOutput))
        {
            string text = File.ReadAllText(source);
            if (!declaration.IsMatch(text)) continue;
            // The page is named by the system's id ("launch-complex" lives in complex/); the folder when the id is not a literal.
            var id = idProperty.Match(text);
            ids.Add(id.Success ? id.Groups[1].Value : Path.GetFileName(system));
        }
        Check.That(ids.Count > 0, "no ISystem found: the scan is broken");
        foreach (string id in ids)
        {
            string page = Path.Combine(Root.Value, "docs", "systems", id + ".md");
            Check.That(File.Exists(page), $"system '{id}' has no exit page docs/systems/{id}.md");
            var headings = File.ReadAllLines(page).Where(l => l.StartsWith('#')).ToArray();
            foreach (string heading in ExitHeadings)
                Check.That(headings.Any(h => h.Contains(heading, StringComparison.Ordinal)),
                    $"docs/systems/{id}.md lacks the heading \"{heading}\"");
        }
    }

    private static void NoReferences(string project)
    {
        Check.That(File.Exists(project), $"{Relative(project)} is missing");
        var root = XDocument.Load(project).Root!;
        Check.That(!root.Descendants("ProjectReference").Any(), $"{Relative(project)} references a project");
        Check.That(!root.Descendants("PackageReference").Any(), $"{Relative(project)} references a package");
        Check.That(!root.Descendants("Reference").Any(), $"{Relative(project)} references an assembly");
        Check.That(!root.Descendants("HostAssembly").Any(), $"{Relative(project)} references the game");
        foreach (string flag in new[] { "UseStarMapApi", "UseHarmony" })
            Check.That(!root.Descendants(flag).Any(e => e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)),
                $"{Relative(project)} sets {flag}");
        var import = root.Descendants("Import").FirstOrDefault();
        Check.That(import == null, $"{Relative(project)} imports {import?.Attribute("Project")?.Value}: shared code may bring game types");
    }

    /// <summary>The assembly's build outputs that exist, Debug and Release; none before the first build.</summary>
    private static IEnumerable<string> Built(string project, string fileName)
    {
        string bin = Path.Combine(Path.GetDirectoryName(project)!, "bin");
        return Directory.Exists(bin) ? Directory.EnumerateFiles(bin, fileName, SearchOption.AllDirectories) : [];
    }

    private static void OnlyBaseLibrary(string dll)
    {
        foreach (string name in SystemIsolation.References(dll))
            Check.That(SystemIsolation.IsBaseLibrary(name), $"{Relative(dll)} references {name}");
    }

    private static bool NotBuildOutput(string path)
    {
        string[] parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return !parts.Contains("bin") && !parts.Contains("obj");
    }

    private static string Relative(string path) => Path.GetRelativePath(Root.Value, path).Replace('\\', '/');

    /// <summary>The game DLLs compiled against (KSA_DLL_DIR or the checkout beside the repository), when present.</summary>
    private static string? HostFolder()
    {
        string? folder = Environment.GetEnvironmentVariable("KSA_DLL_DIR");
        folder ??= Path.GetFullPath(Path.Combine(Root.Value, "..", "..", "..", "ksa-game-assemblies", "current", "dll"));
        return Directory.Exists(folder) ? folder : null;
    }

    private static string FindModRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "OutOfOptions.LaunchComplex.slnx"))) return dir.FullName;
        throw new CheckFailed("mods/ooo-launch-complex (OutOfOptions.LaunchComplex.slnx) not found above " + AppContext.BaseDirectory);
    }
}
