using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MeowSci.PreGame.Architecture.Tests;

/// <summary>Rules read from the project files, sources and built assemblies of mods/pre-game.</summary>
internal static class ProjectRules
{
    // Folders at the mod root that hold no system: everything else with a project in it is one.
    private static readonly string[] NotSystems = ["src", "contracts", "tests", "tools", "docs", "art", "assets", "bin", "obj"];
    private static readonly string[] ExitHeadings = ["What the game lacks", "Signs that the game has its own", "Handing over"];

    private static readonly Lazy<string> Root = new(FindModRoot);

    public static void Contracts_reference_no_project()
    {
        string project = Path.Combine(Root.Value, "contracts", "PreGame.Contracts.csproj");
        NoReferences(project);
        foreach (string dll in Built(project, "MeowSci.PreGame.Contracts.dll"))
            OnlyBaseLibrary(dll);
    }

    public static void Physics_references_nothing_of_ours_or_the_game()
    {
        string project = Path.Combine(Root.Value, "rovers", "physics", "PreGame.Rovers.Physics.csproj");
        NoReferences(project);
        foreach (string dll in Built(project, "MeowSci.PreGame.Rovers.Physics.dll"))
            OnlyBaseLibrary(dll);
    }

    public static void No_system_references_another_system()
    {
        string contracts = Path.Combine(Root.Value, "contracts") + Path.DirectorySeparatorChar;
        var systems = SystemFolders().ToArray();
        Check.That(systems.Length > 0, "no system folder found: the scan is broken");
        foreach (string system in systems)
        {
            string inside = system + Path.DirectorySeparatorChar;
            foreach (string project in Directory.EnumerateFiles(system, "*.csproj", SearchOption.AllDirectories).Where(NotBuildOutput))
            foreach (string reference in ProjectReferences(project))
                Check.That(reference.StartsWith(inside, StringComparison.OrdinalIgnoreCase)
                        || reference.StartsWith(contracts, StringComparison.OrdinalIgnoreCase),
                    $"{Relative(project)} references {Relative(reference)}: systems meet only through contracts");
        }
    }

    public static void Every_system_has_an_exit_page()
    {
        var declaration = new Regex(@"\bclass\s+\w+[^{;]*:[^{;]*\bISystem\b");
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string system in SystemFolders())
        foreach (string source in Directory.EnumerateFiles(system, "*.cs", SearchOption.AllDirectories).Where(NotBuildOutput))
            if (declaration.IsMatch(File.ReadAllText(source)))
                ids.Add(Path.GetFileName(system));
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
        using var stream = File.OpenRead(dll);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        foreach (var handle in metadata.AssemblyReferences)
        {
            string name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
            bool baseLibrary = name is "netstandard" or "mscorlib" or "System" || name.StartsWith("System.", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.Win32.", StringComparison.Ordinal);
            Check.That(baseLibrary, $"{Relative(dll)} references {name}");
        }
    }

    private static IEnumerable<string> SystemFolders() =>
        Directory.EnumerateDirectories(Root.Value)
            .Where(d => !NotSystems.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
            .Where(d => Directory.EnumerateFiles(d, "*.csproj", SearchOption.AllDirectories).Any(NotBuildOutput))
            .Select(Path.GetFullPath);

    private static IEnumerable<string> ProjectReferences(string project)
    {
        string folder = Path.GetDirectoryName(project)!;
        return XDocument.Load(project).Root!.Descendants("ProjectReference")
            .Select(r => r.Attribute("Include")?.Value)
            .Where(v => !string.IsNullOrEmpty(v))
            .Select(v => Path.GetFullPath(Path.Combine(folder, v!.Replace('\\', Path.DirectorySeparatorChar))));
    }

    private static bool NotBuildOutput(string path)
    {
        string[] parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return !parts.Contains("bin") && !parts.Contains("obj");
    }

    private static string Relative(string path) => Path.GetRelativePath(Root.Value, path).Replace('\\', '/');

    private static string FindModRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PreGame.slnx"))) return dir.FullName;
        throw new CheckFailed("mods/pre-game (PreGame.slnx) not found above " + AppContext.BaseDirectory);
    }
}
