using HarmonyLib;
using KSA;
using KSA.Aero;
using Purr2D2.Rendering;

namespace Purr2D2.Slicing;

/// <summary>
/// KSA builds a panel mesh for every vehicle and follows the air over it in every physics step, one vehicle after the
/// other. For a cut spacecraft's pieces this cost more than everything else in the step. Pieces get no panel mesh, and
/// the game then uses its own drag formula, with their drag area, air density and spin damping.
/// </summary>
internal static class PieceAerodynamics
{
    private static PartTree? _source;
    // Replaced, never changed: the physics reads it on its own threads.
    private static PartTree[] _rebuilding = [];
    private static AccessTools.FieldRef<PartTree, AerodynamicsBuilder>? _builder;

    internal static void Install(Harmony harmony)
    {
        SpinDamping.Install(harmony); // First: without it, the simple drag tears thin pieces apart.
        harmony.Patch(Method("RefreshAerodynamics"), prefix: new HarmonyMethod(typeof(PieceAerodynamics), nameof(Needed)));
        _builder = AccessTools.FieldRefAccess<PartTree, AerodynamicsBuilder>("_aerodynamicsBuilder");
        harmony.Patch(Method(nameof(PartTree.AwaitAerodynamics)), prefix: new HarmonyMethod(typeof(PieceAerodynamics), nameof(Await)));

        static System.Reflection.MethodInfo Method(string name) => AccessTools.DeclaredMethod(typeof(PartTree), name, [])
            ?? throw new MissingMethodException("KSA's PartTree." + name + " is unavailable.");
    }

    /// <summary>
    /// What is left of a cut vessel needs a new panel mesh. The physics, and with it the frame, would wait for it. For
    /// the few frames until it is there, the vessel has the simple drag instead.
    /// </summary>
    internal static void DoNotWait(IEnumerable<Vehicle> vessels)
    { if (_builder != null) Volatile.Write(ref _rebuilding, vessels.Select(v => v.Parts).ToArray()); }

    /// <summary>Between two physics jobs. The meshes are started in the frame of the cut, after this.</summary>
    internal static void Pump()
    {
        if (_rebuilding.Length != 0 && Array.TrueForAll(_rebuilding, t => t.IsDisposed || !_builder!(t).IsBuilding)) Volatile.Write(ref _rebuilding, []);
    }

    private static bool Await(PartTree __instance, ref Aerodynamics? __result)
    {
        var rebuilding = Volatile.Read(ref _rebuilding);
        if (rebuilding.Length == 0 || Array.IndexOf(rebuilding, __instance) < 0 || !_builder!(__instance).IsBuilding) return true;
        __result = null;
        return false;
    }

    /// <summary>An isolated part is replaced within a few frames. The physics would wait for a mesh that is never used.</summary>
    internal static void Hold(PartTree source) => _source = source;

    internal static void Release(PartTree source)
    {
        if (_source == source) _source = null;
        if (!source.IsDisposed) source.MarkDerivedDirty(DerivedData.AeroMesh);
    }

    private static bool Needed(PartTree __instance)
    {
        if (__instance != _source && !IsPiece(__instance.Root?.Template?.Id)) return true;
        // The isolated part can be left in the original vessel's tree, with the whole vessel's mesh.
        __instance.ExchangeAerodynamics(null!);
        return false;
    }

    internal static bool IsPiece(string? template) => template != null
        && (template.StartsWith(FragmentAssetWriter.Prefix, StringComparison.Ordinal)
            || template.StartsWith(AuthoredDebrisAssets.Prefix, StringComparison.Ordinal));
}
