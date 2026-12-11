using System;
using System.IO;
using System.Linq;
using MeowSci.HumbleArteestLib;

/// <summary>
/// Real KSA.dll metadata (and the Content tree beside it) for the seams the 6067 upgrade changed; no native
/// game, renderer or GPU runs. Each check pins the game shape the corresponding production fix depends on.
/// Running with <c>KSA_DLL_DIR</c> pointed at the 5949 DLL fails the first check (negative control).
/// </summary>
internal static class Ksa6067Checks
{
    internal static void Run()
    {
        using var probe = KsaAssemblyProbe.TryOpen("6067 render-filter, paint, gauge, clutter and comms checks");
        if (probe == null) return;

        // PartRenderFilter (6016): the three compose methods gained inReceivesReflectionProbe, so the exact
        // overload array lists five parameters; the prefix/postfix still bind inViewport by name.
        string[] compose = ["Brutal.Numerics.double4x4&", "System.Boolean", "System.Boolean", "KSA.IViewport", "System.Int32"];
        foreach (string method in new[] { "Compose", "ComposeDynamic", "ComposeGlass" })
        {
            Require(probe.ParameterTypes("KSA.PartTreeRenderData", method).Single().SequenceEqual(compose),
                $"PartTreeRenderData.{method}(ref readonly double4x4, bool, bool, IViewport, int)");
            Require(probe.ParameterNames("KSA.PartTreeRenderData", method).Single()
                    .SequenceEqual(["inMatrixVehicleAsmb2Ego", "inIsEditedVehicle", "inReceivesReflectionProbe", "inViewport", "inFrameIndex"]),
                $"PartTreeRenderData.{method} keeps the inViewport name the filter binds");
        }
        // Selection outlines (5955) index InstanceList; the filter remaps them after compaction.
        foreach (string type in new[] { "KSA.PartModel+ViewportData", "KSA.PartModelDynamic+ViewportData" })
            Require(probe.Fields(type).Any(f => f.Name == "SelectedInstances" && f.Type == "System.Collections.Generic.List`1[System.Int32]"),
                $"{type}.SelectedInstances is the List<int> PartRenderFilter remaps");

        // Vehicle Paint (6016/6042): bit 13 is the reflection-probe flag, paint starts above it, and the main
        // viewport takes part albedo from the deferred pre-pass shader (PrePassIndirectFrag).
        var bits = probe.Fields("KSA.PartTreeRenderData+StateBit");
        Require(bits.Any(f => f.Name == "RECEIVES_REFLECTION_PROBE" && f.Constant == 8192)
                && bits.All(f => f.Constant is { } bit && bit < (1 << VehiclePaint.PaintBitShift)),
            "RECEIVES_REFLECTION_PROBE is bit 13 and every native state bit stays below the paint shift");
        Require(probe.MethodsCalling("KSA.Program", "KSA.Rendering.PbrMaterialRenderer::Render").Count > 0,
            "the main viewport lights the g-buffer with PbrMaterialRenderer (deferred part shading)");
        string? content = ContentDir();
        if (content == null) Console.WriteLine("SKIP: 6067 shader-id checks (no KSA Content beside KSAFolder)");
        else
        {
            string assets = File.ReadAllText(Path.Combine(content, "Core", "DefaultAssets.xml"));
            Require(assets.Contains("Id=\"PrePassIndirectFrag\" Path=\"Shaders/Mesh/MeshNormalIndirect.frag\"", StringComparison.Ordinal)
                    && assets.Contains("Id=\"ModelNormalFrag\" Path=\"Shaders/Mesh/ModelNormal.frag\"", StringComparison.Ordinal),
                "the g-buffer pre-pass shaders Vehicle Paint and Free Fallin patch keep their ids and files");
            string normal = File.ReadAllText(Path.Combine(content, "Core", "Shaders", "Mesh", "MeshNormalIndirect.frag"));
            Require(normal.Contains("GBUFFER_ALBEDO_TARGET] = vec4(sampledColor", StringComparison.Ordinal),
                "MeshNormalIndirect.frag writes the painted sampledColor as g-buffer albedo");
            foreach (PaintBlendMode mode in Enum.GetValues<PaintBlendMode>())
            {
                VehiclePaint.BlendMode = mode;
                string? patched = VehiclePaintShaderSource.Inject(normal, out var error);
                Require(patched != null && patched.Contains($"inStateFlags >> {VehiclePaint.PaintBitShift}u"),
                    $"Vehicle Paint injects into MeshNormalIndirect.frag ({mode}): {error}");
            }
            VehiclePaint.BlendMode = PaintBlendMode.Multiply;
            string forward = File.ReadAllText(Path.Combine(content, "Core", "Shaders", "Mesh", "MeshIndirect.frag"));
            Require(forward.Contains("(1u << 13u)", StringComparison.Ordinal), "forward MeshIndirect.frag reads bit 13 as the probe flag");
        }

        // Iron Man vessel gauges (6067 gauge refactor): the EVA/Vehicle switch lives in the static
        // GaugeCanvas.IsVisibleInAll, shared by canvases and components.
        Require(probe.ParameterTypes("KSA.GaugeCanvas", "IsVisibleInAll").Single()
                .SequenceEqual(["System.Collections.Generic.List`1[KSA.GaugeVisibilityFlag]"]),
            "GaugeCanvas.IsVisibleInAll(List<GaugeVisibilityFlag>) exists once");
        Require(probe.CallsOf("KSA.GaugeCanvas", "IsContextVisible").Single().SequenceEqual(["KSA.GaugeCanvas::IsVisibleInAll"])
                && probe.CallsOf("KSA.GaugeComponent", "IsContextVisible").Single().Contains("KSA.GaugeCanvas::IsVisibleInAll"),
            "canvas and component context checks both delegate to IsVisibleInAll");

        // Pebbles (5973-5977, 6033): physical data borrows the per-planet sparse textures; shaders are cached.
        Require(probe.Constructors("KSA.ClutterEcotypePhysicalData").Single().Parameters.Last() == "KSA.ClutterSparseTextures",
            "ClutterEcotypePhysicalData's constructor ends with ClutterSparseTextures");
        Require(probe.Fields("KSA.GroundClutterRenderer").Any(f => f.Name == "PlanetSparseTextures"
                && f.Type == "System.Collections.Generic.Dictionary`2[KSA.KeyHash,KSA.ClutterSparseTextures]"),
            "GroundClutterRenderer.PlanetSparseTextures is keyed by body hash");
        var cached = probe.CallsOf("KSA.ClutterEcotypeRenderData", "SetCachedShader").Single();
        Require(cached.Contains("KSA.GroundClutterRenderer::TryGetShader") && cached.Contains("KSA.GroundClutterRenderer::AddShader")
                && cached.Contains("KSA.ShaderReference::CompileVariantWithCustomOptions"),
            "SetCachedShader compiles (and CompileColor runs) only on a ShaderKey cache miss");
        Require(probe.Constructors("KSA.GroundClutterRenderer+ShaderKey").Any(c => c.Parameters.SequenceEqual(
                ["System.String", "KSA.GroundClutterMaterialReference+PipelineFlags", "System.Boolean", "System.Boolean"])),
            "ShaderKey(string, PipelineFlags, bool, bool) is the key Pebbles substitutes");

        // Reflection probes (6016), camera windows (6021) and comms (6054).
        Require(probe.Fields("KSA.ViewportType").Any(f => f.Name == "ReflectionProbe"), "ViewportType.ReflectionProbe exists");
        Require(probe.ReturnTypes("KSA.Camera", "get_Following").Single() == "KSA.IFollowable",
            "probe face cameras expose the probed vehicle as Camera.Following");
        Require(probe.ParameterTypes("KSA.ViewportEx", "FitWithin").Single().SequenceEqual(["Brutal.Numerics.int2", "Brutal.Numerics.int2"]),
            "ViewportEx.FitWithin(int2, int2) clamps camera windows to the game window");
        Require(probe.ReturnTypes("KSA.Rendering.RenderTarget", "get_Samples").Single() == "Brutal.VulkanApi.VkSampleCountFlags"
                && probe.ReturnTypes("KSA.Rendering.RenderTarget", "get_DepthFormat").Single() == "Brutal.VulkanApi.VkFormat",
            "RenderTarget exposes the sample count and depth format thug-life's pipeline bakes");
        Require(probe.ReturnTypes("KSA.Vehicle", "get_Authority").Single() == "KSA.ControlAuthority"
                && probe.Fields("KSA.ControlAuthority").Select(f => f.Name).Where(n => n != "value__")
                    .SequenceEqual(["None", "UploadedBurnsOnly", "AttitudeOnly", "Full"]),
            "Vehicle.Authority reports the comms-limited AttitudeOnly/UploadedBurnsOnly states Blinky yields to");
        Require(probe.MethodsCalling("KSA.Vehicle", "KSA.Vehicle::HoldWithoutSignal").Count > 0,
            "a signal-less probe is held (engine shutdown posted) by Vehicle.HoldWithoutSignal");

        // Beverage Cooler (5991): meals pack 10x denser; the cooler caps them with HabitatTemplate.MaxMeals.
        Require(probe.Fields("KSA.HabitatTemplate").Any(f => f.Name == "MaxMeals" && f.Type == "System.Int32"),
            "HabitatTemplate.MaxMeals caps meal capacity");

        Console.WriteLine("PASS: 6067 compose signatures and selection lists, paint bits and deferred pre-pass, gauge contexts, clutter sparse textures and shader cache, probes/camera windows/comms authority and meal caps");
    }

    private static string? ContentDir()
    {
        string? root = Path.GetDirectoryName(KsaAssemblyProbe.KsaDllPath());
        if (string.IsNullOrWhiteSpace(root)) return null;
        foreach (string content in new[] { Path.Combine(root, "Content"), Path.Combine(root, "..", "Content") })
            if (File.Exists(Path.Combine(content, "Core", "DefaultAssets.xml"))) return Path.GetFullPath(content);
        return null;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
    }
}
