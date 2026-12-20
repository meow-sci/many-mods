using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MeowSci.OutOfOptions.LaunchComplex.Architecture.Tests;

/// <summary>Proves the isolation rule on small mods written to a temporary folder: every way round it is caught, the allowed ways are not.</summary>
internal static class IsolationExamples
{
    private const string Clean = """
        <ProjectReference Include="../../contracts/C.csproj" />
        <Compile Include="**/*.cs" />
        <Reference Include="KSA" />
        <Import Project="$(RepoRoot)harness/sdk/AgentHooks.props" />
        <None Include="Content/data.json" />
        """;

    private static readonly (string Name, string Items)[] Bad =
    [
        ("project reference into another system", """<ProjectReference Include="../../beta/game/B.csproj" />"""),
        ("assembly by path", """<Reference Include="../../beta/game/bin/B.dll" />"""),
        ("assembly by hint path", """<Reference Include="B"><HintPath>..\..\beta\game\bin\B.dll</HintPath></Reference>"""),
        ("another system's source", """<Compile Include="../../beta/**/*.cs" />"""),
        ("the entry project's source", """<Compile Include="$(MSBuildThisFileDirectory)../../src/Mod.cs" />"""),
        ("another system's file", """<None Include="../../beta/game/data.json" />"""),
        ("another system's props", """<Import Project="../../beta/game/B.props" />"""),
        ("contract source instead of the contracts project", """<Compile Include="../../contracts/ISystem.cs" />"""),
    ];

    public static void Isolation_rule_catches_every_bad_example()
    {
        string root = Path.Combine(Path.GetTempPath(), "ooo-launch-complex-isolation-" + Guid.NewGuid().ToString("N"));
        string mod = Path.Combine(root, "mods", "ooo-launch-complex");
        try
        {
            Write(mod, "contracts/C.csproj", "");
            Write(mod, "beta/game/B.csproj", "");
            Write(mod, "alpha/game/A.csproj", Clean);
            var clean = SystemIsolation.ProjectProblems(mod);
            Check.That(clean.Count == 0, "the allowed references are refused: " + string.Join(" | ", clean));
            foreach (var (name, items) in Bad)
            {
                Write(mod, "alpha/game/A.csproj", Clean + "\n" + items);
                var problems = SystemIsolation.ProjectProblems(mod);
                Check.That(problems.Count == 1, $"{name}: expected one problem, got {problems.Count}: {string.Join(" | ", problems)}");
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }

        var own = new HashSet<string>(["MeowSci.OutOfOptions.LaunchComplex.Alpha", "MeowSci.OutOfOptions.LaunchComplex.Alpha.Physics"], StringComparer.Ordinal);
        foreach (string allowed in new[] { "System.Runtime", "netstandard", SystemIsolation.Contracts, "MeowSci.OutOfOptions.LaunchComplex.Alpha.Physics", "KSA", "Brutal.Core", "BepuPhysics", "0Harmony" })
            Check.That(SystemIsolation.ReferenceProblem(allowed, own, null) == null, $"{allowed} is refused");
        foreach (string refused in new[] { "MeowSci.OutOfOptions.LaunchComplex.Beta", "MeowSci.OutOfOptions.LaunchComplex", "MeowSci.TheDish", "Newtonsoft.Json" })
            Check.That(SystemIsolation.ReferenceProblem(refused, own, null) != null, $"{refused} is allowed");
    }

    private static void Write(string mod, string path, string items)
    {
        string file = Path.Combine(mod, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n{items}\n  </ItemGroup>\n</Project>\n");
    }
}
