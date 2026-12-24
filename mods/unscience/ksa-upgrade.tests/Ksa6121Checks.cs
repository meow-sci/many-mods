using System;
using System.Linq;

/// <summary>
/// Real KSA.dll metadata for the seams the 6121 upgrade changed; no native game, renderer or GPU runs.
/// Each check pins the game shape the corresponding production fix depends on. Running with
/// <c>KSA_DLL_DIR</c> pointed at the 6067 DLL fails the first check (negative control).
/// </summary>
internal static class Ksa6121Checks
{
    internal static void Run()
    {
        using var probe = KsaAssemblyProbe.TryOpen("6121 comms authority and clutter impostor checks");
        if (probe == null) return;

        // Blinky (6109): both comms-limited states became NoSignal.
        Require(probe.Fields("KSA.ControlAuthority").Select(f => f.Name).Where(n => n != "value__")
                .SequenceEqual(["None", "NoSignal", "Full"]),
            "Vehicle.Authority reports the NoSignal state Blinky yields to (AttitudeOnly/UploadedBurnsOnly until 6121)");

        // Pebbles (6076-6093): the material selects the impostor pipelines, so rebuilt materials must carry Impostor.
        Require(probe.Fields("KSA.GroundClutterMaterialReference").Any(f => f.Name == "Impostor" && f.Type == "KSA.ClutterImpostorReference"),
            "GroundClutterMaterialReference.Impostor is the field Pebbles copies from the stock material");
        Require(probe.CallsOf("KSA.ClutterEcotypeRenderData", "CreatePipelinesFromMaterials").Single()
                .Contains("KSA.GroundClutterMaterialReference::get_IsImpostor"),
            "clutter pipelines are chosen by GroundClutterMaterialReference.IsImpostor");
        // Pebbles accepts 1-8 LODs and 32 variants: 8 * variants must fit the 256-wide prefix sum.
        Require(probe.Fields("KSA.GroundClutterRenderer").Any(f => f.Name == "LOD_COUNT" && f.Constant == 8),
            "GroundClutterRenderer.LOD_COUNT is 8, the LOD and variant limits RecipeValidation mirrors");

        Console.WriteLine("PASS: 6121 comms authority, clutter impostor materials and LOD count");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
    }
}
