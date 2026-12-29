// Run with .NET 10: dotnet run --file tools/inspect_host.cs -- <path/to/KSA.dll> [<path/to/SkyFawkes.dll>] [--project <SkyFawkes.csproj>]
//
// Reads PE metadata only (System.Reflection.Metadata); it never loads or executes either assembly. Harmony
// resolves its targets by name at runtime, so compiling against the game proves nothing about them: this checks
// every hook target's exact signature in KSA.dll, and the members of the game's voxelizer whose meaning the gas
// depends on. Given the mod DLL it also checks the StarMap entry contract, the assembly references, and that every
// game member the mod was compiled against is still in the game's DLLs with the same signature; given the csproj, that
// every method the sources patch is among the targets here. Passing does not prove that the patches apply or that
// anything works in the game.
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

return HostInspection.Run(args);

static class HostInspection
{
    private static int _passed;
    private static int _failed;

    private sealed record Target(string Type, string Name, bool Static, MethodAttributes Access, string Return,
        params (string Type, string Name)[] Parameters)
    {
        public string Signature => $"{Type}.{Name}({string.Join(", ", Parameters.Select(p => $"{p.Type} {p.Name}"))})";
    }

    // The game methods sky-fawkes patches (DESIGN.md sections 3 and 5.5), as they are in KSA 2026.12.16.6121.
    private static readonly Target[] Targets =
    [
        new("KSA.AeroVoxelSourceGatherer", "Gather", true, MethodAttributes.Public, "System.Void",
            ("KSA.PartTree", "tree"), ("KSA.AeroVoxelSourceType", "sourceType"), ("KSA.AeroVoxelSources", "sources")),
        new("KSA.AerodynamicEffectsRenderer", "GatherVoxelSources", false, MethodAttributes.Public, "System.Void"),
        new("KSA.PlanetRenderer", "OnPreRender", false, MethodAttributes.Public, "System.Void",
            ("System.ReadOnlySpan`1<KSA.IViewport>", "viewports"),
            ("Brutal.VulkanApi.CommandBuffer", "commandBuffer"), ("System.Int32", "frameIndex")),
        new("KSA.ModLibrary", "LoadAll", true, MethodAttributes.Public, "System.Void",
            ("KSA.IContentLoadProgress", "progress")),
        new("KSA.PartModelGlass+Shared", "WriteCommandsColor", true, MethodAttributes.Public, "System.Void",
            ("Brutal.VulkanApi.CommandBuffer", "commandBuffer"), ("KSA.IViewport", "viewport"), ("System.Int32", "frameIndex")),
        new("KSA.Program", "OnFrameEditor", false, MethodAttributes.Private, "System.Void", ("System.Double", "dtPlayer")),
        new("KSA.Program", "UpdateRenderingResources", false, MethodAttributes.Public, "System.Void",
            ("System.Int32", "frameIndex")),
        new("KSA.Program", "Dispose", false, MethodAttributes.Public, "System.Void"),
        new("KSA.Program", "DrawProgramMenusHook", false, MethodAttributes.Public, "System.Void"),
        new("KSA.Program", "OnGameLoaded", true, MethodAttributes.Public, "System.Void"),
        new("KSA.SaveSystemRestart", "RestartInto", true, MethodAttributes.Public, "System.Void",
            ("System.String", "saveName"), ("System.String", "systemId")),
        new("KSA.SuperMeshRenderSystem", "RenderTranslucencyPass", false, MethodAttributes.Public, "System.Void",
            ("KSA.IViewport", "viewport"), ("Brutal.VulkanApi.CommandBuffer", "commandBuffer"),
            ("System.Boolean", "useCustomRenderPass")),
    ];

    // The game's voxelizer, of which the mod runs instances of its own (src/Rendering/GasVoxels.cs).
    private static readonly Target[] Voxelizer =
    [
        new("KSA.AeroVoxelizer", ".ctor", false, MethodAttributes.Public, "System.Void",
            ("Core.Renderer", "renderer"), ("System.Int32", "frameCount"), ("System.Int32", "cellsOnLongestAxis")),
        new("KSA.AeroVoxelizer", "SetResolution", false, MethodAttributes.Public, "System.Void", ("System.Int32", "cellsOnLongestAxis")),
        new("KSA.AeroVoxelizer", "Voxelize", false, MethodAttributes.Public, "System.Void", ("Brutal.VulkanApi.CommandBuffer", "commandBuffer"),
            ("System.Int32", "frameIndex"), ("System.ReadOnlySpan`1<KSA.AeroGeometryVolume>", "volumes")),
        new("KSA.AeroVoxelizer", "ToShaderData", false, MethodAttributes.Public, "KSA.AeroGeometryVolumeGpu", ("KSA.AeroGeometryVolume", "volume")),
        new("KSA.AeroVoxelizer", "get_DescriptorSet", false, MethodAttributes.Public, "Brutal.VulkanApi.VkDescriptorSet"),
        new("KSA.AeroGeometryVolume", ".ctor", false, MethodAttributes.Public, "System.Void", ("KSA.Vehicle", "vehicle"), ("System.Int32", "slot")),
        new("KSA.AeroGeometryVolume", "Gather", false, MethodAttributes.Public, "System.Void",
            ("KSA.AeroVoxelSourceType", "sourceType"), ("System.Boolean", "force")),
        new("KSA.AeroGeometryVolume", "get_NeedsVoxelizing", false, MethodAttributes.Public, "System.Boolean"),
        new("KSA.AeroGeometryVolume", "get_GridOriginAsmb", false, MethodAttributes.Public, "Brutal.Numerics.float3"),
        new("KSA.AeroGeometryVolume", "get_CellSize", false, MethodAttributes.Public, "System.Single"),
        new("KSA.AeroGeometryVolume", "get_Cells", false, MethodAttributes.Public, "Brutal.Numerics.int3"),
        new("KSA.AeroGeometryVolume", "get_MeshCount", false, MethodAttributes.Public, "System.Int32"),
    ];
    // Cells along a craft's longest axis: the coarse voxels, and the most a quality asks for. GasPick.comp packs a
    // voxel's number into 21 bits, which is 128 along each axis.
    private const int LeastVoxels = 48, MostVoxels = 128;

    private const string EntryType = "SkyFawkes.Mod";
    private const string AttributeNamespace = "StarMap.API.";
    private static readonly (string Attribute, string[] Parameters)[] Lifecycle =
    [
        ("StarMapBeforeMainAttribute", []),
        ("StarMapAfterGuiAttribute", ["System.Double"]),
        ("StarMapUnloadAttribute", []),
    ];
    private static readonly string[] Forbidden = ["StarMapImmediateLoadAttribute", "StarMapAllModsLoadedAttribute"];
    // What StarMap 0.5 can put in the entry's constructor (it creates the entry with ActivatorUtilities).
    private static readonly string[] InjectedServices =
    [
        "StarMap.API.Services.IModMenuService", "StarMap.API.Services.IEventBus", "StarMap.API.Services.IPatchService",
        "StarMap.API.Registries.IModServiceRegistry",
    ];
    private static readonly string[] LoaderAssemblies = ["StarMap.API", "0Harmony"];

    public static int Run(string[] arguments)
    {
        var positional = new List<string>();
        string? project = null;
        for (var i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] == "--project" && i + 1 < arguments.Length) project = arguments[++i];
            else if (arguments[i].StartsWith('-')) return Usage($"unknown option {arguments[i]}");
            else positional.Add(arguments[i]);
        }
        if (positional.Count is < 1 or > 2) return Usage("expected one or two DLL paths");
        foreach (var path in positional)
            if (!File.Exists(path)) return Usage($"file not found: {path}");

        try
        {
            using var host = new Image(positional[0]);
            Console.WriteLine($"Host: {host.Path}");
            Check(host.AssemblyName == "KSA", $"host is the KSA assembly ({host.AssemblyName} {host.AssemblyVersion})",
                "pass the game's KSA.dll as the first argument");
            ReportBuild(host);
            foreach (var target in Targets) CheckTarget(host, target);
            foreach (var target in Voxelizer) CheckTarget(host, target);
            CheckVoxelizerValues(host);
            if (project != null) CheckPatches(project);

            if (positional.Count == 2)
            {
                using var mod = new Image(positional[1]);
                Console.WriteLine($"Mod: {mod.Path}");
                Check(mod.AssemblyName == "SkyFawkes", $"mod is the SkyFawkes assembly ({mod.AssemblyName} {mod.AssemblyVersion})",
                    "pass the built SkyFawkes.dll as the second argument");
                CheckEntry(mod);
                CheckReferences(host, mod, project);
                CheckMembers(host, mod);
            }
            else
            {
                Console.WriteLine("INFO: no mod DLL given; entry contract and reference checks skipped");
            }
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or InvalidOperationException
                                          or UnauthorizedAccessException)
        {
            Fail("read the input PE files", error.Message);
        }

        Console.WriteLine($"inspect_host: {_passed} passed, {_failed} failed");
        if (_failed == 0)
            Console.WriteLine("Metadata only: whether the patches apply and how the effect behaves in the game remain unverified.");
        return _failed == 0 ? 0 : 1;
    }

    private static int Usage(string problem)
    {
        Console.Error.WriteLine($"FAIL: {problem}");
        Console.Error.WriteLine("Usage: dotnet run --file tools/inspect_host.cs -- <path/to/KSA.dll> [<path/to/SkyFawkes.dll>] [--project <SkyFawkes.csproj>]");
        return 2;
    }

    private static void Check(bool condition, string description, string failure)
    {
        if (condition) { _passed++; Console.WriteLine("PASS: " + description); }
        else Fail(description, failure);
    }

    private static void Fail(string description, string failure)
    {
        _failed++;
        Console.WriteLine("FAIL: " + description + Environment.NewLine + "      " + failure);
    }

    private static void ReportBuild(Image host)
    {
        foreach (var attribute in new[] { "System.Reflection.AssemblyInformationalVersionAttribute", "System.Reflection.AssemblyFileVersionAttribute" })
        {
            var value = host.AssemblyAttributeString(attribute);
            if (value != null) Console.WriteLine($"INFO: {host.AssemblyName} {attribute.Split('.').Last().Replace("Attribute", "")}: {value}");
        }
        // The ksa-game-assemblies snapshot keeps version.json beside the dll directory; a game install has none.
        var versionFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(host.Path)!, "..", "version.json");
        if (!File.Exists(versionFile)) return;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(versionFile));
            if (document.RootElement.TryGetProperty("build", out var build))
                Console.WriteLine($"INFO: snapshot version.json build: {build}");
        }
        catch (JsonException) { }
    }

    private static void CheckTarget(Image image, Target target)
    {
        var types = image.FindTypes(target.Type);
        if (types.Length != 1)
        {
            Fail(target.Signature, $"expected one type {target.Type}, found {types.Length}");
            return;
        }
        var candidates = image.Methods(types[0], target.Name).ToArray();
        var expectedTypes = target.Parameters.Select(p => p.Type).ToArray();
        var matches = candidates.Where(h =>
        {
            var signature = image.Signature(h);
            return signature.ParameterTypes.SequenceEqual(expectedTypes) && signature.ReturnType == target.Return;
        }).ToArray();
        if (matches.Length != 1)
        {
            Fail(target.Signature, matches.Length == 0
                ? "no method with exactly these parameter types and return type; found: "
                  + string.Join("; ", candidates.Select(image.Describe).DefaultIfEmpty("no method of that name"))
                : $"{matches.Length} matches; the target is ambiguous");
            return;
        }
        var method = image.Reader.GetMethodDefinition(matches[0]);
        var names = image.ParameterNames(matches[0]);
        var isStatic = (method.Attributes & MethodAttributes.Static) != 0;
        var access = method.Attributes & MethodAttributes.MemberAccessMask;
        var problems = new List<string>();
        if (!names.SequenceEqual(target.Parameters.Select(p => p.Name)))
            problems.Add($"parameter names ({string.Join(", ", names)}); Harmony binds hook arguments by name");
        if (isStatic != target.Static) problems.Add(isStatic ? "is static" : "is an instance method");
        if (access != target.Access) problems.Add($"access {access}, expected {target.Access}");
        if (method.GetGenericParameters().Count != 0) problems.Add("is generic");
        var overloads = candidates.Length - 1;
        Check(problems.Count == 0,
            $"{target.Signature}: {(target.Static ? "static" : "instance")}, {target.Access.ToString().ToLowerInvariant()}, "
            + $"returns {target.Return}, exactly one match" + (overloads > 0 ? $" ({overloads} other overload(s))" : ""),
            string.Join("; ", problems) + $". Found {image.Describe(matches[0])}");
    }

    /// <summary>Values the compiler copied into the mod, or the shaders count on.</summary>
    private static void CheckVoxelizerValues(Image host)
    {
        int? least = host.Constant("KSA.AeroVoxelizer", "MIN_CELLS_ON_LONGEST_AXIS"), most = host.Constant("KSA.AeroVoxelizer", "MAX_CELLS_ON_LONGEST_AXIS");
        Check(least <= LeastVoxels && most == MostVoxels, $"KSA.AeroVoxelizer takes {least} to {most} cells: the mod asks for {LeastVoxels} to {MostVoxels}",
            "src/Rendering/PlasmaRenderer.cs (CoarseVoxels), QualityProfile.VoxelCells and the 21 bits of GasPick.comp go by these limits");
        Check(host.Constant("KSA.AeroVoxelSourceType", "PartMeshes") == 0, "KSA.AeroVoxelSourceType.PartMeshes == 0",
            $"found {host.Constant("KSA.AeroVoxelSourceType", "PartMeshes")}; the mod passes the number it was compiled with");
        Check(host.Constant("KSA.AeroGeometryVolume", "MarginCells") == 1, "KSA.AeroGeometryVolume.MarginCells == 1",
            $"found {host.Constant("KSA.AeroGeometryVolume", "MarginCells")}; CraftGas.TryGetBounds, GasVoxels.Prepare and VOXEL_MARGIN in Gas.glsl count on that margin");
        string[] fields = host.Fields("KSA.AeroGeometryVolumeGpu");
        Check(fields.Contains("System.UInt32 FirstFractionsCell"), "KSA.AeroGeometryVolumeGpu has uint FirstFractionsCell", $"found {string.Join(", ", fields)}");
    }

    /// <summary>The sources of the mod and of the shared modules patch nothing that the targets above do not list.</summary>
    private static void CheckPatches(string projectPath)
    {
        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(projectPath))!;
        var sources = Directory.EnumerateFiles(System.IO.Path.Combine(folder, "src"), "*.cs", SearchOption.AllDirectories)
            .Append(System.IO.Path.Combine(folder, "..", "..", "shared", "ModsMenu", "ModsMenu.cs")).Where(File.Exists).ToArray();
        var resolved = new Regex(@"(?:AccessTools\.(?:Declared)?Method|\bRequire)\(\s*typeof\(([\w.]+)\)\s*,\s*(?:nameof\([\w.]+?\.(\w+)\)|""(\w+)"")");
        var patched = new List<string>();
        var calls = 0;
        foreach (var file in sources)
        {
            var text = File.ReadAllText(file);
            calls += Regex.Count(text, @"\b\w+\.Patch\(");
            patched.AddRange(resolved.Matches(text).Select(m => $"{m.Groups[1].Value.Split('.')[^1]}.{m.Groups[2].Value}{m.Groups[3].Value}"));
        }
        var listed = Targets.Select(t => $"{t.Type.Split('.', '+')[^1]}.{t.Name}").ToArray();
        var missing = patched.Except(listed).ToArray();
        var unused = listed.Except(patched).ToArray();
        Check(patched.Count == calls && missing.Length == 0 && unused.Length == 0, $"the {calls} methods the sources patch are the {listed.Length} targets above",
            $"patched but not checked: {string.Join(", ", missing)}; checked but not patched: {string.Join(", ", unused)}; {calls} Patch calls for {patched.Count} resolved methods");
    }

    /// <summary>Every method and field of the game the mod was compiled against, looked up as the runtime will.</summary>
    private static void CheckMembers(Image host, Image mod)
    {
        var folder = System.IO.Path.GetDirectoryName(host.Path)!;
        var images = new Dictionary<string, Image?> { [host.AssemblyName] = host };
        Image? Load(string assembly)
        {
            if (images.TryGetValue(assembly, out var known)) return known;
            var file = System.IO.Path.Combine(folder, assembly + ".dll");
            return images[assembly] = File.Exists(file) ? new Image(file) : null;
        }

        var missing = new List<string>();
        var perAssembly = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var types = 0;
        try
        {
            foreach (var handle in mod.Reader.TypeReferences)
            {
                var assembly = mod.AssemblyOf(handle);
                if (assembly == null || Load(assembly) is not { } image) continue;
                types++;
                var name = mod.Types.GetTypeFromReference(mod.Reader, handle, 0);
                if (image.Find(name) == null) missing.Add($"type {name} ({assembly})");
            }

            foreach (var handle in mod.Reader.MemberReferences)
            {
                var member = mod.Reader.GetMemberReference(handle);
                if (mod.ReferencedType(member.Parent) is not { } parent || mod.AssemblyOf(parent) is not { } assembly || Load(assembly) is not { } image) continue;
                perAssembly[assembly] = perAssembly.GetValueOrDefault(assembly) + 1;
                var type = mod.Types.GetTypeFromReference(mod.Reader, parent, 0);
                var name = mod.Reader.GetString(member.Name);
                var wanted = member.GetKind() == MemberReferenceKind.Method
                    ? Image.Shape(member.DecodeMethodSignature(mod.Types, null))
                    : "field " + member.DecodeFieldSignature(mod.Types, null);
                if (!Exists(image, type, name, wanted)) missing.Add($"{type}.{name}: {wanted} ({assembly})");
            }
        }
        finally
        {
            foreach (var image in images.Values) if (!ReferenceEquals(image, host)) image?.Dispose();
        }

        Check(perAssembly.ContainsKey("KSA") && missing.Count == 0,
            $"all {perAssembly.Values.Sum()} game members and {types} game types the mod uses are there with the same signatures ("
            + string.Join(", ", perAssembly.Select(p => $"{p.Key} {p.Value}")) + ")", string.Join(Environment.NewLine + "      ", missing));

        bool Exists(Image image, string type, string name, string wanted)
        {
            // A member can have moved up to a base class: the runtime finds it there too.
            for (var depth = 0; depth < 16; depth++)
            {
                if (image.Find(type) is not { } definition) return false;
                if (image.Shapes(definition, name).Contains(wanted)) return true;
                if (image.Base(definition) is not { } next) return false;
                type = next.Name;
                if (next.Assembly != null)
                {
                    if (Load(next.Assembly) is not { } other) return false;
                    image = other;
                }
            }
            return false;
        }
    }

    private static void CheckEntry(Image image)
    {
        const string modAttribute = AttributeNamespace + "StarMapModAttribute";
        var entries = image.Reader.TypeDefinitions
            .Where(h => image.Attributes(image.Reader.GetTypeDefinition(h).GetCustomAttributes()).Contains(modAttribute))
            .ToArray();
        Check(entries.Length == 1, "exactly one type carries [StarMapMod]",
            $"found {entries.Length} ({string.Join(", ", entries.Select(image.TypeName))}); StarMap takes the first one");
        if (entries.Length == 0) return;
        // With several marked types, keep going with the intended one so every problem shows in one run.
        var entry = entries.FirstOrDefault(h => image.TypeName(h) == EntryType);
        if (entry.IsNil) entry = entries[0];
        var type = image.Reader.GetTypeDefinition(entry);
        var name = image.TypeName(entry);
        var flags = type.Attributes;
        var isClass = (flags & TypeAttributes.Interface) == 0 && image.BaseTypeName(entry) is not ("System.ValueType" or "System.Enum");
        Check(name == EntryType && (flags & TypeAttributes.VisibilityMask) == TypeAttributes.Public && isClass
              && (flags & TypeAttributes.Abstract) == 0,
            $"the [StarMapMod] type is the public, concrete class {EntryType}", $"found {name} ({flags})");
        var constructors = image.Methods(entry, ".ctor").Where(h =>
            (image.Reader.GetMethodDefinition(h).Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public).ToArray();
        var injected = constructors.Length == 1 ? image.Signature(constructors[0]).ParameterTypes : ImmutableArray<string>.Empty;
        Check(constructors.Length == 1 && injected.All(InjectedServices.Contains),
            $"{name} has one public constructor, taking only StarMap services ({(injected.Length == 0 ? "none" : string.Join(", ", injected))})",
            $"found {string.Join("; ", constructors.Select(image.Describe).DefaultIfEmpty("none"))}; StarMap must be able to create it");

        var methods = type.GetMethods().ToArray();
        var attributed = methods.ToDictionary(h => h, h => image.Attributes(image.Reader.GetMethodDefinition(h).GetCustomAttributes())
            .Where(a => a.StartsWith(AttributeNamespace, StringComparison.Ordinal)).ToArray());
        foreach (var (attribute, parameters) in Lifecycle)
        {
            var carriers = methods.Where(h => attributed[h].Contains(AttributeNamespace + attribute)).ToArray();
            var shown = $"[{attribute.Replace("Attribute", "")}] void ({string.Join(", ", parameters)})";
            if (carriers.Length != 1)
            {
                Fail($"exactly one method carries {shown}", $"found {carriers.Length}");
                continue;
            }
            var definition = image.Reader.GetMethodDefinition(carriers[0]);
            var signature = image.Signature(carriers[0]);
            Check(signature.ParameterTypes.SequenceEqual(parameters) && signature.ReturnType == "System.Void"
                  && (definition.Attributes & MethodAttributes.Static) == 0
                  && (definition.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public,
                $"{name}.{image.Reader.GetString(definition.Name)} carries {shown} as a public instance method",
                $"found {image.Describe(carriers[0])} ({definition.Attributes}); StarMap rejects other signatures");
        }
        foreach (var attribute in Forbidden)
        {
            var carriers = methods.Where(h => attributed[h].Contains(AttributeNamespace + attribute)).ToArray();
            Check(carriers.Length == 0, $"no method carries [{attribute.Replace("Attribute", "")}]",
                $"found on {string.Join(", ", carriers.Select(image.Describe))}; StarMap <= 0.5.2 cannot forward it on KSA 5801+, "
                + "so sky-fawkes takes 'all mods loaded' from its own ModLibrary.LoadAll postfix");
        }
        var allowed = Lifecycle.Select(l => AttributeNamespace + l.Attribute).ToHashSet();
        var others = methods.SelectMany(h => attributed[h].Where(a => !allowed.Contains(a)).Select(a => $"{image.Describe(h)} [{a}]")).ToArray();
        Check(others.Length == 0, "the entry uses no other StarMap lifecycle attribute (DESIGN.md 5.5: BeforeMain, AfterGui, Unload only)",
            string.Join("; ", others));
    }

    private static void CheckReferences(Image host, Image mod, string? projectPath)
    {
        var references = mod.Reader.AssemblyReferences.Select(mod.Reader.GetAssemblyReference)
            .Select(r => (Name: mod.Reader.GetString(r.Name), r.Version)).OrderBy(r => r.Name, StringComparer.Ordinal).ToArray();
        Console.WriteLine("INFO: mod assembly references: " + string.Join(", ", references.Select(r => $"{r.Name} {r.Version}")));

        projectPath ??= FindProject(mod.Path);
        if (projectPath == null || !File.Exists(projectPath))
        {
            Fail("read the HostAssembly list from SkyFawkes.csproj", "not found near the mod DLL or the current directory; pass --project <SkyFawkes.csproj>");
            return;
        }
        var hostAssemblies = XDocument.Load(projectPath).Descendants()
            .Where(e => e.Name.LocalName == "HostAssembly")
            .SelectMany(e => ((string?)e.Attribute("Include") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.Ordinal);
        Check(hostAssemblies.Contains("KSA"), $"{System.IO.Path.GetFileName(projectPath)} lists {hostAssemblies.Count} HostAssembly references",
            $"no HostAssembly items in {projectPath}");

        var framework = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var disallowed = references.Where(r => !hostAssemblies.Contains(r.Name) && !LoaderAssemblies.Contains(r.Name)
                                               && !File.Exists(System.IO.Path.Combine(framework, r.Name + ".dll")))
            .Select(r => r.Name).ToArray();
        Check(disallowed.Length == 0,
            "every assembly reference is a csproj HostAssembly, StarMap.API, 0Harmony or a .NET framework assembly",
            $"unexpected: {string.Join(", ", disallowed)}; the stage ships one DLL, so these would not resolve in the game");
        foreach (var name in new[] { "KSA" }.Concat(LoaderAssemblies))
            Check(references.Any(r => r.Name == name), $"mod references {name}", "is this the production assembly?");

        var hostDirectory = System.IO.Path.GetDirectoryName(host.Path)!;
        var mismatched = new List<string>();
        var compared = 0;
        foreach (var reference in references.Where(r => hostAssemblies.Contains(r.Name)))
        {
            var file = System.IO.Path.Combine(hostDirectory, reference.Name + ".dll");
            if (!File.Exists(file)) { mismatched.Add($"{reference.Name}: not in {hostDirectory}"); continue; }
            using var image = new Image(file);
            compared++;
            if (image.AssemblyVersion != reference.Version)
                mismatched.Add($"{reference.Name}: built against {reference.Version}, host has {image.AssemblyVersion}");
        }
        Check(mismatched.Count == 0, $"{compared} referenced host assemblies match the versions in {hostDirectory}",
            string.Join("; ", mismatched) + ". Rebuild against this snapshot.");
    }

    private static string? FindProject(string modPath)
    {
        foreach (var start in new[] { System.IO.Path.GetDirectoryName(modPath), Directory.GetCurrentDirectory() })
        {
            for (var directory = start; directory != null; directory = System.IO.Path.GetDirectoryName(directory))
            {
                var candidate = System.IO.Path.Combine(directory, "SkyFawkes.csproj");
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private sealed class Image : IDisposable
    {
        private readonly FileStream _stream;
        private readonly PEReader _pe;
        public string Path { get; }
        public MetadataReader Reader { get; }
        public TypeNames Types { get; } = new();
        public string AssemblyName => Reader.GetString(Reader.GetAssemblyDefinition().Name);
        public Version AssemblyVersion => Reader.GetAssemblyDefinition().Version;

        public Image(string path)
        {
            Path = System.IO.Path.GetFullPath(path);
            _stream = File.OpenRead(Path);
            _pe = new PEReader(_stream);
            if (!_pe.HasMetadata) throw new BadImageFormatException($"{Path} has no CLI metadata");
            Reader = _pe.GetMetadataReader();
        }

        private Dictionary<string, TypeDefinitionHandle>? _byName;

        public TypeDefinitionHandle? Find(string name)
        {
            if (_byName == null)
            {
                _byName = new Dictionary<string, TypeDefinitionHandle>(StringComparer.Ordinal);
                foreach (var handle in Reader.TypeDefinitions) _byName.TryAdd(TypeName(handle), handle);
            }
            return _byName.TryGetValue(name, out var found) ? found : null;
        }

        /// <summary>The assembly a referenced type lives in, or null for one of this assembly.</summary>
        public string? AssemblyOf(TypeReferenceHandle handle)
        {
            var scope = Reader.GetTypeReference(handle).ResolutionScope;
            return scope.Kind switch
            {
                HandleKind.TypeReference => AssemblyOf((TypeReferenceHandle)scope),
                HandleKind.AssemblyReference => Reader.GetString(Reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name),
                _ => null,
            };
        }

        /// <summary>The type itself, or the generic type of an instantiation; null for arrays and types of this assembly.</summary>
        public TypeReferenceHandle? ReferencedType(EntityHandle parent)
        {
            if (parent.Kind == HandleKind.TypeReference) return (TypeReferenceHandle)parent;
            if (parent.Kind != HandleKind.TypeSpecification) return null;
            var blob = Reader.GetBlobReader(Reader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
            if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance) return null;
            blob.ReadCompressedInteger(); // class or value type
            var type = blob.ReadTypeHandle();
            return type.Kind == HandleKind.TypeReference ? (TypeReferenceHandle)type : null;
        }

        public (string Name, string? Assembly)? Base(TypeDefinitionHandle handle)
        {
            var type = Reader.GetTypeDefinition(handle).BaseType;
            if (type.IsNil) return null;
            if (type.Kind == HandleKind.TypeDefinition) return (TypeName((TypeDefinitionHandle)type), null);
            return ReferencedType(type) is { } reference ? (Types.GetTypeFromReference(Reader, reference, 0), AssemblyOf(reference)) : null;
        }

        public static string Shape(MethodSignature<string> s) =>
            $"{(s.Header.IsInstance ? "" : "static ")}{s.ReturnType} {(s.GenericParameterCount > 0 ? $"<{s.GenericParameterCount}>" : "")}({string.Join(", ", s.ParameterTypes)})";

        /// <summary>What the methods and fields of that name look like.</summary>
        public IEnumerable<string> Shapes(TypeDefinitionHandle type, string name) => Methods(type, name).Select(h => Shape(Signature(h)))
            .Concat(Reader.GetTypeDefinition(type).GetFields().Select(Reader.GetFieldDefinition).Where(f => Reader.GetString(f.Name) == name)
                .Select(f => "field " + f.DecodeSignature(Types, null)));

        public string[] Fields(string type) => Find(type) is { } handle
            ? [.. Reader.GetTypeDefinition(handle).GetFields().Select(Reader.GetFieldDefinition).Select(f => $"{f.DecodeSignature(Types, null)} {Reader.GetString(f.Name)}")]
            : [];

        /// <summary>The value of an int constant or of an enum's member.</summary>
        public int? Constant(string type, string name)
        {
            if (Find(type) is not { } handle) return null;
            foreach (var field in Reader.GetTypeDefinition(handle).GetFields().Select(Reader.GetFieldDefinition))
            {
                if (Reader.GetString(field.Name) != name || field.GetDefaultValue().IsNil) continue;
                var constant = Reader.GetConstant(field.GetDefaultValue());
                if (constant.TypeCode == ConstantTypeCode.Int32) return Reader.GetBlobReader(constant.Value).ReadInt32();
            }
            return null;
        }

        public string TypeName(TypeDefinitionHandle h) => Types.GetTypeFromDefinition(Reader, h, 0);
        public TypeDefinitionHandle[] FindTypes(string name) => Reader.TypeDefinitions.Where(h => TypeName(h) == name).ToArray();
        public IEnumerable<MethodDefinitionHandle> Methods(TypeDefinitionHandle type, string name) =>
            Reader.GetTypeDefinition(type).GetMethods().Where(m => Reader.GetString(Reader.GetMethodDefinition(m).Name) == name);
        public MethodSignature<string> Signature(MethodDefinitionHandle h) =>
            Reader.GetMethodDefinition(h).DecodeSignature(Types, null);
        public string[] ParameterNames(MethodDefinitionHandle h) => Reader.GetMethodDefinition(h).GetParameters()
            .Select(Reader.GetParameter).Where(p => p.SequenceNumber > 0).OrderBy(p => p.SequenceNumber)
            .Select(p => Reader.GetString(p.Name)).ToArray();

        public string Describe(MethodDefinitionHandle h)
        {
            var method = Reader.GetMethodDefinition(h);
            var signature = Signature(h);
            var names = ParameterNames(h);
            var parameters = signature.ParameterTypes.Select((type, i) => i < names.Length ? $"{type} {names[i]}" : type);
            var modifiers = (method.Attributes & MethodAttributes.Static) != 0 ? "static " : "";
            return $"{(method.Attributes & MethodAttributes.MemberAccessMask).ToString().ToLowerInvariant()} {modifiers}"
                   + $"{signature.ReturnType} {TypeName(method.GetDeclaringType())}.{Reader.GetString(method.Name)}({string.Join(", ", parameters)})";
        }

        public string? BaseTypeName(TypeDefinitionHandle h)
        {
            var baseType = Reader.GetTypeDefinition(h).BaseType;
            return baseType.IsNil ? null : EntityType(baseType);
        }

        private string EntityType(EntityHandle h) => h.Kind switch
        {
            HandleKind.TypeDefinition => TypeName((TypeDefinitionHandle)h),
            HandleKind.TypeReference => Types.GetTypeFromReference(Reader, (TypeReferenceHandle)h, 0),
            HandleKind.TypeSpecification => Types.GetTypeFromSpecification(Reader, null, (TypeSpecificationHandle)h, 0),
            _ => $"<{h.Kind}>",
        };

        public IEnumerable<string> Attributes(CustomAttributeHandleCollection handles)
        {
            foreach (var handle in handles)
            {
                var constructor = Reader.GetCustomAttribute(handle).Constructor;
                if (constructor.Kind == HandleKind.MemberReference)
                    yield return EntityType(Reader.GetMemberReference((MemberReferenceHandle)constructor).Parent);
                else if (constructor.Kind == HandleKind.MethodDefinition)
                    yield return TypeName(Reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType());
            }
        }

        public string? AssemblyAttributeString(string attributeType)
        {
            foreach (var handle in Reader.GetAssemblyDefinition().GetCustomAttributes())
            {
                var attribute = Reader.GetCustomAttribute(handle);
                var constructor = attribute.Constructor;
                var owner = constructor.Kind switch
                {
                    HandleKind.MemberReference => EntityType(Reader.GetMemberReference((MemberReferenceHandle)constructor).Parent),
                    HandleKind.MethodDefinition => TypeName(Reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType()),
                    _ => null,
                };
                if (owner != attributeType) continue;
                var blob = Reader.GetBlobReader(attribute.Value);
                if (blob.Length < 3 || blob.ReadUInt16() != 1) continue; // prolog
                return blob.ReadSerializedString();
            }
            return null;
        }

        public void Dispose() { _pe.Dispose(); _stream.Dispose(); }
    }

    private sealed class TypeNames : ISignatureTypeProvider<string, object?>
    {
        public string GetArrayType(string element, ArrayShape shape) => element + "[" + new string(',', shape.Rank - 1) + "]";
        public string GetByReferenceType(string element) => element + "&";
        public string GetFunctionPointerType(MethodSignature<string> signature) => "methodptr(" + string.Join(",", signature.ParameterTypes) + ")";
        public string GetGenericInstantiation(string generic, ImmutableArray<string> arguments) => generic + "<" + string.Join(",", arguments) + ">";
        public string GetGenericMethodParameter(object? context, int index) => "!!" + index;
        public string GetGenericTypeParameter(object? context, int index) => "!" + index;
        public string GetModifiedType(string modifier, string unmodified, bool required) => unmodified;
        public string GetPinnedType(string element) => element;
        public string GetPointerType(string element) => element + "*";
        public string GetPrimitiveType(PrimitiveTypeCode code) => "System." + (code switch
        {
            PrimitiveTypeCode.Void => "Void", PrimitiveTypeCode.Boolean => "Boolean", PrimitiveTypeCode.Char => "Char",
            PrimitiveTypeCode.SByte => "SByte", PrimitiveTypeCode.Byte => "Byte", PrimitiveTypeCode.Int16 => "Int16",
            PrimitiveTypeCode.UInt16 => "UInt16", PrimitiveTypeCode.Int32 => "Int32", PrimitiveTypeCode.UInt32 => "UInt32",
            PrimitiveTypeCode.Int64 => "Int64", PrimitiveTypeCode.UInt64 => "UInt64", PrimitiveTypeCode.Single => "Single",
            PrimitiveTypeCode.Double => "Double", PrimitiveTypeCode.String => "String", PrimitiveTypeCode.IntPtr => "IntPtr",
            PrimitiveTypeCode.UIntPtr => "UIntPtr", PrimitiveTypeCode.Object => "Object", PrimitiveTypeCode.TypedReference => "TypedReference",
            _ => code.ToString(),
        });
        public string GetSZArrayType(string element) => element + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            var parent = type.GetDeclaringType();
            var prefix = parent.IsNil ? reader.GetString(type.Namespace) : GetTypeFromDefinition(reader, parent, 0);
            return prefix.Length == 0 ? reader.GetString(type.Name) : prefix + (parent.IsNil ? "." : "+") + reader.GetString(type.Name);
        }
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            var nested = type.ResolutionScope.Kind == HandleKind.TypeReference;
            var prefix = nested ? GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0) : reader.GetString(type.Namespace);
            return prefix.Length == 0 ? reader.GetString(type.Name) : prefix + (nested ? "+" : ".") + reader.GetString(type.Name);
        }
        public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    }
}
