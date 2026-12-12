using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.PebblesLib;

/// <summary>
/// KSA 5707/5801 seams only the shipped KSA.dll can prove (metadata only; nothing is loaded or run):
/// the clutter pipelines binding the stock material buffer that Pebbles redirects (rev 5677) and the
/// static-object color pass null-pipeline skip that Sphinx mirrors (rev 5640). (The Part constructor
/// chain check moved to mods/spacecat-spiff with Iron Man.)
/// </summary>
internal static class Ksa5707Checks
{
    internal static void Run()
    {
        using var probe = KsaAssemblyProbe.TryOpen("KSA 5801 clutter/static-object metadata checks");
        if (probe == null) return;
        ClutterBindings(probe);
        StaticObjectColorPass(probe);
        Console.WriteLine("PASS: KSA 5801 clutter material bindings and static color pass (real KSA.dll)");
    }

    private static void ClutterBindings(KsaAssemblyProbe probe)
    {
        const string type = "KSA.ClutterEcotypeRenderData";
        string[] anchors = { "KSA.GroundClutterRenderer::get_MaterialBuffer", "KSA.GroundClutterRenderer::GetMaterialIndex" };
        var binding = anchors.SelectMany(anchor => probe.MethodsCalling(type, anchor)).Distinct().OrderBy(n => n).ToArray();
        Require(binding.SequenceEqual(ClutterMaterialBindings.Methods.OrderBy(n => n)),
            $"Pebbles redirects exactly the stock material-binding methods [{string.Join(", ", binding)}]");
        foreach (string method in ClutterMaterialBindings.Methods)
        {
            var overloads = probe.CallsOf(type, method);
            Require(overloads.Count == 1 && overloads[0].Count(anchors.Contains) == 1,
                $"{method} has one overload binding exactly one stock material buffer or index");
        }
    }

    private static void StaticObjectColorPass(KsaAssemblyProbe probe)
    {
        var overloads = probe.CallsOf("KSA.StaticObjectRenderer", "WriteCommandsColor");
        Require(overloads.Count == 1 && overloads[0].Count(call => call == "Brutal.VulkanApi.VkPipeline::IsNull") == 1,
            "the static color pass still skips a null pipeline, which Sphinx's postfix mirrors");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
    }
}
