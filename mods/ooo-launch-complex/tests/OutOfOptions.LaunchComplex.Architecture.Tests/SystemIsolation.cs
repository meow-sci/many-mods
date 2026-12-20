using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace MeowSci.OutOfOptions.LaunchComplex.Architecture.Tests;

/// <summary>
/// "Systems meet only through contracts" (AGENTS.md article 2), read from a mod root so that the checks can also run on
/// small bad examples. A system's project may reach into its own folder, outside the mod, and contracts by project
/// reference only; its built assemblies may reference the contracts, its own assemblies, the host and the base library.
/// </summary>
internal static class SystemIsolation
{
    // Folders at the mod root that hold no system: everything else with a project in it is one.
    private static readonly string[] NotSystems = ["src", "contracts", "tests", "tools", "docs", "art", "assets", "bin", "obj"];
    private static readonly string[] PathItems = ["ProjectReference", "Reference", "HintPath", "Compile", "None", "Content", "EmbeddedResource", "Import"];
    private static readonly string[] HostPrefixes = ["Brutal.", "Planet.", "Bepu"];
    private static readonly string[] HostNames = ["KSA", "0Harmony", "StarMap.API"];
    public const string Contracts = "MeowSci.OutOfOptions.LaunchComplex.Contracts";

    public static IEnumerable<string> SystemFolders(string modRoot) =>
        Directory.EnumerateDirectories(modRoot)
            .Where(d => !NotSystems.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
            .Where(d => Projects(d).Any())
            .Select(Path.GetFullPath);

    public static IEnumerable<string> Projects(string folder) =>
        Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories).Where(NotBuildOutput);

    /// <summary>Every path in a system's project files that leads into another system, src/ or (other than by project reference) contracts.</summary>
    public static List<string> ProjectProblems(string modRoot)
    {
        modRoot = Path.GetFullPath(modRoot);
        string repoRoot = Path.GetFullPath(Path.Combine(modRoot, "..", ".."));
        string contracts = Inside(Path.Combine(modRoot, "contracts"));
        var problems = new List<string>();
        foreach (string system in SystemFolders(modRoot))
        foreach (string project in Projects(system))
        {
            string folder = Path.GetDirectoryName(project)!;
            foreach (var element in XDocument.Load(project).Root!.Descendants().Where(e => PathItems.Contains(e.Name.LocalName)))
            {
                string? value = element.Name.LocalName switch
                {
                    "Import" => element.Attribute("Project")?.Value,
                    "HintPath" => element.Value,
                    _ => element.Attribute("Include")?.Value,
                };
                foreach (string path in Resolve(value, folder, repoRoot))
                {
                    if (!path.StartsWith(Inside(modRoot), StringComparison.OrdinalIgnoreCase)) continue;
                    if (path.StartsWith(Inside(system), StringComparison.OrdinalIgnoreCase)) continue;
                    if (element.Name.LocalName == "ProjectReference" && path.StartsWith(contracts, StringComparison.OrdinalIgnoreCase)) continue;
                    problems.Add($"{Relative(modRoot, project)}: <{element.Name.LocalName}> reaches {Relative(modRoot, path)}; systems meet only through contracts");
                }
            }
        }
        return problems;
    }

    /// <summary>Every assembly reference of a built system assembly that is not the contracts, its own, the host or the base library.</summary>
    public static List<string> AssemblyProblems(string modRoot, string? hostFolder)
    {
        var problems = new List<string>();
        foreach (string system in SystemFolders(Path.GetFullPath(modRoot)))
        {
            var own = new HashSet<string>(Projects(system).Select(AssemblyName), StringComparer.Ordinal);
            foreach (string project in Projects(system))
            {
                string bin = Path.Combine(Path.GetDirectoryName(project)!, "bin");
                if (!Directory.Exists(bin)) continue;
                foreach (string dll in Directory.EnumerateFiles(bin, AssemblyName(project) + ".dll", SearchOption.AllDirectories))
                foreach (string name in References(dll))
                    if (ReferenceProblem(name, own, hostFolder) is { } problem)
                        problems.Add($"{Relative(modRoot, dll)}: {problem}");
            }
        }
        return problems;
    }

    /// <summary>Why a system assembly may not reference <paramref name="name"/>, or null when it may.</summary>
    public static string? ReferenceProblem(string name, ISet<string> ownAssemblies, string? hostFolder)
    {
        if (IsBaseLibrary(name) || name == Contracts || name == "MeowSci.OutOfOptions.Contracts" || ownAssemblies.Contains(name)) return null;
        bool host = HostNames.Contains(name) || HostPrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal))
            || (hostFolder != null && File.Exists(Path.Combine(hostFolder, name + ".dll")));
        return host ? null : $"references {name}, which is neither the contracts, its own system, the host nor the base library";
    }

    public static bool IsBaseLibrary(string name) =>
        name is "netstandard" or "mscorlib" or "System" || name.StartsWith("System.", StringComparison.Ordinal)
        || name.StartsWith("Microsoft.Win32.", StringComparison.Ordinal);

    public static IEnumerable<string> References(string dll)
    {
        using var stream = File.OpenRead(dll);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        return metadata.AssemblyReferences.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name)).ToArray();
    }

    private static string AssemblyName(string project) =>
        XDocument.Load(project).Root!.Descendants("AssemblyName").FirstOrDefault()?.Value.Trim() is { Length: > 0 } name
            ? name : Path.GetFileNameWithoutExtension(project);

    /// <summary>Full paths named by an item, up to its first wildcard; values built from other properties are outside the mod.</summary>
    private static IEnumerable<string> Resolve(string? value, string projectFolder, string repoRoot)
    {
        if (string.IsNullOrWhiteSpace(value)) yield break;
        foreach (string raw in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string path = raw.Replace("$(MSBuildThisFileDirectory)", Inside(projectFolder), StringComparison.OrdinalIgnoreCase)
                .Replace("$(MSBuildProjectDirectory)", projectFolder, StringComparison.OrdinalIgnoreCase)
                .Replace("$(RepoRoot)", Inside(repoRoot), StringComparison.OrdinalIgnoreCase);
            if (path.Contains("$(", StringComparison.Ordinal) || path.Contains("@(", StringComparison.Ordinal)) continue;
            int wildcard = path.IndexOfAny(['*', '?']);
            if (wildcard >= 0) path = path[..wildcard];
            path = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            yield return Path.GetFullPath(Path.Combine(projectFolder, path));
        }
    }

    private static string Inside(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;

    private static bool NotBuildOutput(string path)
    {
        string[] parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return !parts.Contains("bin") && !parts.Contains("obj");
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
