// Host-contract check for Blasto. Reads PE metadata and IL only; never loads or executes either assembly.
// Run from the repository root after a Release build:
//   dotnet run --file mods/blasto/tools/inspect_host.cs -- <KSA.dll> artifacts/stage/blasto/Blasto.dll
// Compilation cannot see these: Harmony targets resolved by name, argument names Harmony binds by name,
// private fields reached through AccessTools, and the call/field shape Blasto's transpiler and pipeline swap rely on.
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

return HostInspection.Run(args);

static class HostInspection
{
    private static int _failures;

    private sealed record Expected(string Type, string Name, string Result, bool Static, params string[] Parameters)
    {
        public string Key => $"{Type}.{Name}({string.Join(",", Parameters)}):{Result}";
    }

    public static int Run(string[] arguments)
    {
        if (arguments.Length != 2)
        {
            Console.Error.WriteLine("Usage: dotnet run --file mods/blasto/tools/inspect_host.cs -- <path/to/KSA.dll> <path/to/Blasto.dll>");
            return 2;
        }
        try
        {
            using var host = new Image(arguments[0]);
            using var mod = new Image(arguments[1]);
            Console.WriteLine($"Host: {host.Path} ({host.AssemblyName} {host.AssemblyVersion})");
            Console.WriteLine($"Mod:  {mod.Path} ({mod.AssemblyName} {mod.AssemblyVersion})");
            Check(host.AssemblyName == "KSA", "Host input is KSA.dll", "Pass the game's KSA.dll first.");
            Check(mod.AssemblyName == "Blasto", "Mod input is Blasto.dll", "Pass the built Blasto.dll second.");

            // Every Harmony target Blasto resolves by name (Mod, BlastSimulation, BlastPersistence, TerrainBlastRenderer).
            Expected[] targets =
            [
                new("KSA.Program", "DrawProgramMenusHook", "System.Void", false),
                new("KSA.Program", "OnDrawUiConsole", "System.Void", false, "System.Double"),
                new("KSA.Program", "Dispose", "System.Void", false),
                new("KSA.GameSettings", "OnKeyAll", "System.Boolean", true, "RenderCore.Input.GlfwKeyEvent"),
                new("KSA.Universe", "ApplyVehicleSolvers", "System.Void", true),
                new("KSA.VehicleUpdateState", "UpdateModules", "System.Void", false, "KSA.SimStep"),
                new("KSA.GameSave", "Populate", "System.Void", false),
                new("KSA.UncompressedSave", "Write", "System.Boolean", false),
                new("KSA.UncompressedSave", "ApplyLoaded", "System.Void", false),
                new("KSA.Universe", "DeserializeSave", "System.Void", true, "KSA.UniverseData"),
                new("KSA.Universe", "CreateSystem", "System.Void", true, "System.String"),
                new("KSA.PlanetRenderer", "BuildRenderPipeline", "System.Void", false),
                // KSA 5967+: forward, depth pre-pass and shadow pre-pass stage sets.
                new("KSA.PlanetRenderer", "CreateRenderPipelines", "System.Void", false,
                    "Brutal.VulkanApi.Abstractions.ShaderStages", "Brutal.VulkanApi.Abstractions.ShaderStages",
                    "Brutal.VulkanApi.Abstractions.ShaderStages", "System.Boolean"),
                new("KSA.PlanetRenderer", "Render", "System.Void", false,
                    "Brutal.VulkanApi.CommandBuffer", "KSA.IViewport", "System.Int32"),
                new("KSA.PlanetRenderer", "Dispose", "System.Void", false),
            ];
            var handles = targets.ToDictionary(t => t.Type + "." + t.Name, t => CheckMethod(host, t));

            // Harmony binds these hook arguments by name.
            CheckParameterNames(host, "KSA.VehicleUpdateState", "UpdateModules", "step");
            CheckParameterNames(host, "KSA.Universe", "DeserializeSave", "universeData");
            CheckParameterNames(host, "KSA.Universe", "CreateSystem", "id");
            CheckParameterNames(host, "KSA.PlanetRenderer", "Render", "commandBuffer", "inViewport", "frameIndex");

            // Private fields read and swapped through AccessTools.FieldRefAccess (TerrainAccess).
            (string Name, string Type)[] fields =
            [
                ("_renderer", "Core.Renderer"),
                ("_renderPipelineLayout", "Brutal.VulkanApi.VkPipelineLayout"),
                ("_renderShaderStages", "Brutal.VulkanApi.Abstractions.ShaderStages"),
                ("_tessellationRenderShaderStages", "Brutal.VulkanApi.Abstractions.ShaderStages"),
                ("_prePassShaderStages", "Brutal.VulkanApi.Abstractions.ShaderStages"),
                ("_tessellationPrePassShaderStages", "Brutal.VulkanApi.Abstractions.ShaderStages"),
                ("_shadowPrePassShaderStages", "Brutal.VulkanApi.Abstractions.ShaderStages"),
                ("_tessellationShadowPrePassShaderStages", "Brutal.VulkanApi.Abstractions.ShaderStages"),
                ("_renderDescriptorSetLayout", "Brutal.VulkanApi.Abstractions.DescriptorSetLayoutEx"),
                ("_planetViewportData", "KSA.Rendering.Planet.PlanetViewportData[]"),
                ("_solid", "Brutal.VulkanApi.VkPipeline"), ("_wire", "Brutal.VulkanApi.VkPipeline"),
                ("_solidEqual", "Brutal.VulkanApi.VkPipeline"), ("_prePass", "Brutal.VulkanApi.VkPipeline"),
                ("_solidTess", "Brutal.VulkanApi.VkPipeline"), ("_wireTess", "Brutal.VulkanApi.VkPipeline"),
                ("_solidTessEqual", "Brutal.VulkanApi.VkPipeline"), ("_prePassTess", "Brutal.VulkanApi.VkPipeline"),
                ("_shadowPrePass", "Brutal.VulkanApi.VkPipeline"), ("_shadowPrePassTess", "Brutal.VulkanApi.VkPipeline"),
            ];
            foreach (var (name, type) in fields) CheckField(host, "KSA.PlanetRenderer", name, type);

            const string bind = "Brutal.VulkanApi.VkDeviceExtensions.BindDescriptorSets";
            const string pipelines = "KSA.PlanetRenderer.CreateRenderPipelines";
            if (Handle(handles, "KSA.PlanetRenderer.Render") is { } render)
            {
                var body = host.Body(render);
                Check(body.Calls.Count(c => c.StartsWith(bind + "(", StringComparison.Ordinal)) == 1,
                    "PlanetRenderer.Render makes exactly one descriptor-set bind (transpiler anchor)",
                    "ReplaceForwardBinding expects one BindDescriptorSets call; review the forward pass.");
                Check(body.Calls.Where(c => c.StartsWith(bind + "(", StringComparison.Ordinal)).All(c => ParameterCount(c) == 6),
                    "PlanetRenderer.Render descriptor bind keeps the six-parameter shape", "BindForward's signature must match the bind call.");
                string[] forward = ["_solid", "_wire", "_solidEqual", "_solidTess", "_wireTess", "_solidTessEqual", "_renderPipelineLayout"];
                var missing = forward.Where(f => !body.FieldLoads.Contains("KSA.PlanetRenderer." + f)).ToArray();
                Check(missing.Length == 0, "PlanetRenderer.Render selects among the six forward pipelines Blasto swaps",
                    "Render no longer reads: " + string.Join(", ", missing) + ". Review TerrainPipelines.WithForward.");
                var prePass = new[] { "_prePass", "_prePassTess", "_shadowPrePass", "_shadowPrePassTess" }.Where(f => body.FieldLoads.Contains("KSA.PlanetRenderer." + f)).ToArray();
                Check(prePass.Length == 0, "PlanetRenderer.Render does not draw with the depth or shadow pre-pass pipelines",
                    "Render reads " + string.Join(", ", prePass) + "; Blasto leaves pre-pass pipelines native.");
            }
            if (Handle(handles, "KSA.PlanetRenderer.CreateRenderPipelines") is { } create)
            {
                // TerrainPipelines snapshots, adopts and restores exactly these fields around the private build. A new
                // pipeline field written here would be overwritten by a private handle and leak the native one (6067
                // added the shadow pre-pass pair this way).
                string[] owned = ["_solid", "_wire", "_solidEqual", "_prePass", "_solidTess", "_wireTess", "_solidTessEqual",
                    "_prePassTess", "_shadowPrePass", "_shadowPrePassTess"];
                var stores = host.Body(create).FieldStores.Where(f => f.StartsWith("KSA.PlanetRenderer.", StringComparison.Ordinal))
                    .Select(f => f["KSA.PlanetRenderer.".Length..]).ToHashSet();
                Check(stores.SetEquals(owned), "PlanetRenderer.CreateRenderPipelines writes exactly the ten pipeline fields TerrainPipelines owns",
                    "Found stores to: " + string.Join(", ", stores.Order()) + ". Update TerrainPipelines.FieldNames and BuildPrivate.");
                Check(host.Body(create).FieldLoads.Contains("KSA.PlanetRenderer._renderPipelineLayout"),
                    "PlanetRenderer.CreateRenderPipelines builds with _renderPipelineLayout (private layout swap)",
                    "BuildPrivate swaps _renderPipelineLayout before calling it; find the new layout source.");
            }
            if (Handle(handles, "KSA.PlanetRenderer.BuildRenderPipeline") is { } build)
                Check(host.Body(build).Calls.Count(c => c.StartsWith(pipelines + "(", StringComparison.Ordinal)) == 2,
                    "BuildRenderPipeline builds the plain and tessellated pipeline sets through CreateRenderPipelines",
                    "BuildPrivate mirrors those two calls; review the native pipeline build.");
            if (Handle(handles, "KSA.UncompressedSave.ApplyLoaded") is { } apply)
                Check(host.Body(apply).Calls.Any(c => c.StartsWith("KSA.Universe.DeserializeSave(", StringComparison.Ordinal)),
                    "UncompressedSave.ApplyLoaded deserializes the save (sidecar restore scope)",
                    "BlastPersistence scopes sidecar loading to ApplyLoaded; find the new deserialize entry.");
            foreach (var (type, method) in new[] { ("KSA.Universe", "LoadSystem"), ("KSA.Program", "SwapSystem") })
            {
                var callers = host.Methods(type, method).ToArray();
                Check(callers.Length == 1 && host.Body(callers[0]).Calls.Any(c => c.StartsWith("KSA.Universe.CreateSystem(", StringComparison.Ordinal)),
                    $"{type}.{method} creates the system through Universe.CreateSystem (scene reset hook)",
                    "BlastPersistence clears the scene in a CreateSystem prefix; review system loading.");
            }

            Check(mod.Reader.AssemblyReferences.Any(h => mod.Reader.GetString(mod.Reader.GetAssemblyReference(h).Name) == "KSA"),
                "Blasto references KSA", "Unexpected mod build.");
            Console.WriteLine(_failures == 0
                ? "PASS: KSA host-contract checks passed. Runtime Harmony patching, Vulkan pipelines and visuals still need in-game testing."
                : $"FAIL: {_failures} host-contract check(s) failed.");
            return _failures == 0 ? 0 : 1;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"FAIL: Could not inspect the input PE files: {error.Message}");
            return 1;
        }
    }

    private static MethodDefinitionHandle? Handle(Dictionary<string, MethodDefinitionHandle> handles, string key) =>
        handles.TryGetValue(key, out var handle) && !handle.IsNil ? handle : null;

    private static int ParameterCount(string key)
    {
        int open = key.IndexOf('('), close = key.LastIndexOf(')');
        string inner = key[(open + 1)..close];
        if (inner.Length == 0) return 0;
        int depth = 0, count = 1;
        foreach (char c in inner)
        {
            if (c == '<') depth++; else if (c == '>') depth--; else if (c == ',' && depth == 0) count++;
        }
        return count;
    }

    private static void Check(bool condition, string description, string failure)
    {
        if (condition) Console.WriteLine("PASS: " + description);
        else { _failures++; Console.Error.WriteLine("FAIL: " + description + ". " + failure); }
    }

    private static MethodDefinitionHandle CheckMethod(Image image, Expected expected)
    {
        var candidates = image.Methods(expected.Type, expected.Name).ToArray();
        var matches = candidates.Where(h => image.MethodKey(h) == expected.Key).ToArray();
        bool ok = matches.Length == 1 &&
            (image.Reader.GetMethodDefinition(matches[0]).Attributes & MethodAttributes.Static) != 0 == expected.Static;
        Check(ok, expected.Key, matches.Length == 1 ? "static/instance changed" :
            "Found: " + string.Join("; ", candidates.Select(image.MethodKey).DefaultIfEmpty("no method with that name")));
        return ok ? matches[0] : default;
    }

    private static void CheckParameterNames(Image image, string type, string name, params string[] expected)
    {
        var methods = image.Methods(type, name).ToArray();
        if (methods.Length != 1) return; // The signature check reports a changed or ambiguous target.
        var names = image.Reader.GetMethodDefinition(methods[0]).GetParameters()
            .Select(image.Reader.GetParameter).Where(p => p.SequenceNumber > 0)
            .OrderBy(p => p.SequenceNumber).Select(p => image.Reader.GetString(p.Name)).ToArray();
        Check(names.SequenceEqual(expected), $"{type}.{name} Harmony argument names ({string.Join(", ", expected)})",
            $"Found ({string.Join(", ", names)}). Update the named hook arguments.");
    }

    private static void CheckField(Image image, string typeName, string fieldName, string fieldType)
    {
        var type = image.FindType(typeName);
        var fields = type.IsNil ? [] : image.Reader.GetTypeDefinition(type).GetFields()
            .Where(h => image.Reader.GetString(image.Reader.GetFieldDefinition(h).Name) == fieldName).ToArray();
        string found = fields.Length == 1 ? image.Reader.GetFieldDefinition(fields[0]).DecodeSignature(image.Types, null) : "missing";
        Check(found == fieldType && (image.Reader.GetFieldDefinition(fields[0]).Attributes & FieldAttributes.Static) == 0,
            $"Instance field {typeName}.{fieldName} : {fieldType}", $"Found {found}.");
    }

    private sealed record MethodBody(List<string> Calls, HashSet<string> FieldLoads, HashSet<string> FieldStores);

    private sealed class Image : IDisposable
    {
        private readonly FileStream _stream;
        private static readonly Dictionary<ushort, OpCode> Opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!)
            .ToDictionary(o => unchecked((ushort)o.Value));
        public string Path { get; }
        public PEReader Pe { get; }
        public MetadataReader Reader { get; }
        public TypeNames Types { get; } = new();
        public string AssemblyName => Reader.GetString(Reader.GetAssemblyDefinition().Name);
        public Version AssemblyVersion => Reader.GetAssemblyDefinition().Version;

        public Image(string path)
        {
            Path = System.IO.Path.GetFullPath(path);
            _stream = File.OpenRead(Path);
            Pe = new PEReader(_stream);
            if (!Pe.HasMetadata) throw new BadImageFormatException($"{Path} has no CLI metadata");
            Reader = Pe.GetMetadataReader();
        }

        public string TypeName(TypeDefinitionHandle h) => Types.GetTypeFromDefinition(Reader, h, 0);
        public TypeDefinitionHandle FindType(string name) => Reader.TypeDefinitions.FirstOrDefault(h => TypeName(h) == name);
        public IEnumerable<MethodDefinitionHandle> Methods(string type, string method)
        {
            var h = FindType(type);
            return h.IsNil ? [] : Reader.GetTypeDefinition(h).GetMethods()
                .Where(m => Reader.GetString(Reader.GetMethodDefinition(m).Name) == method);
        }
        public string MethodKey(MethodDefinitionHandle h)
        {
            var method = Reader.GetMethodDefinition(h);
            return Key(TypeName(method.GetDeclaringType()), Reader.GetString(method.Name), method.DecodeSignature(Types, null));
        }
        private static string Key(string type, string name, MethodSignature<string> sig) =>
            $"{type}.{name}({string.Join(",", sig.ParameterTypes)}):{sig.ReturnType}";
        private string EntityType(EntityHandle h) => h.Kind switch
        {
            HandleKind.TypeDefinition => TypeName((TypeDefinitionHandle)h),
            HandleKind.TypeReference => Types.GetTypeFromReference(Reader, (TypeReferenceHandle)h, 0),
            HandleKind.TypeSpecification => Types.GetTypeFromSpecification(Reader, null, (TypeSpecificationHandle)h, 0),
            _ => $"<{h.Kind}>",
        };
        private string MethodKey(EntityHandle h) => h.Kind switch
        {
            HandleKind.MethodDefinition => MethodKey((MethodDefinitionHandle)h),
            HandleKind.MemberReference => MemberKey((MemberReferenceHandle)h),
            HandleKind.MethodSpecification => MethodKey(Reader.GetMethodSpecification((MethodSpecificationHandle)h).Method),
            _ => $"<{h.Kind}>",
        };
        private string MemberKey(MemberReferenceHandle h)
        {
            var member = Reader.GetMemberReference(h);
            // Strip generic instantiation from the declaring type so keys read Type.Method(...).
            string parent = EntityType(member.Parent);
            int generic = parent.IndexOf('<');
            return Key(generic < 0 ? parent : parent[..generic], Reader.GetString(member.Name), member.DecodeMethodSignature(Types, null));
        }
        private string FieldKey(EntityHandle h)
        {
            if (h.Kind == HandleKind.FieldDefinition)
            {
                var field = Reader.GetFieldDefinition((FieldDefinitionHandle)h);
                return TypeName(field.GetDeclaringType()) + "." + Reader.GetString(field.Name);
            }
            if (h.Kind == HandleKind.MemberReference)
            {
                var member = Reader.GetMemberReference((MemberReferenceHandle)h);
                return EntityType(member.Parent) + "." + Reader.GetString(member.Name);
            }
            return $"<{h.Kind}>";
        }

        public MethodBody Body(MethodDefinitionHandle h)
        {
            var method = Reader.GetMethodDefinition(h);
            if (method.RelativeVirtualAddress == 0) throw new BadImageFormatException($"{MethodKey(h)} has no IL body");
            var il = Pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes() ?? throw new BadImageFormatException("empty IL");
            var body = new MethodBody([], [], []);
            for (var position = 0; position < il.Length;)
            {
                var offset = position;
                ushort code = il[position++];
                if (code == 0xFE) code = (ushort)(0xFE00 | il[position++]);
                if (!Opcodes.TryGetValue(code, out var opcode)) throw new BadImageFormatException($"Unknown IL opcode at IL_{offset:X4}");
                if (opcode == OpCodes.Call || opcode == OpCodes.Callvirt || opcode == OpCodes.Newobj)
                    body.Calls.Add(MethodKey(MetadataTokens.EntityHandle(BitConverter.ToInt32(il, position))));
                else if (opcode == OpCodes.Ldfld || opcode == OpCodes.Ldflda)
                    body.FieldLoads.Add(FieldKey(MetadataTokens.EntityHandle(BitConverter.ToInt32(il, position))));
                else if (opcode == OpCodes.Stfld)
                    body.FieldStores.Add(FieldKey(MetadataTokens.EntityHandle(BitConverter.ToInt32(il, position))));
                var size = opcode.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => checked(4 + 4 * BitConverter.ToInt32(il, position)),
                    _ => 4,
                };
                position = checked(position + size);
            }
            return body;
        }
        public void Dispose() { Pe.Dispose(); _stream.Dispose(); }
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
