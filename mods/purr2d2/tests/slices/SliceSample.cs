using Purr2D2.Cutting;
using Purr2D2.Rendering;
using Purr2D2.Slicing;

/// <summary>A real exported fragment for the checks that load one into the game's own types.</summary>
internal static class SliceSample
{
    internal static readonly Dictionary<int, SliceMaterialData> Materials = new()
    { [0] = new("FixtureMetal", false), [1] = new("FixtureMetal", true), [2] = new("FixtureCopper", false), [3] = new("FixtureNativeLeaves", false, 0, ClutterSurfaceTint.Luminosity(.2f), true, true, true) };

    /// <summary>Four surfaces: copper, metal, glass and the cut face; with leaves five.</summary>
    internal static CpuFragmentAsset Fragment(bool wood = false, bool leaves = false)
    {
        var groups = Enumerable.Range(0, 3).Select(i => SliceShape.Box(new(i, 0, 0), new(i + 1, 1, 1)).Source(i)).ToArray();
        var card = new SliceShape().Triangle(new(0, 0, 2), new(1, 0, 2), new(1, 1, 2)).Source(3);
        return SliceGeometryWork.Calculate(new(groups, new(new(0, 1, 0), .4), Materials, 12)
            { CutKind = wood ? SliceCutKind.Wood : SliceCutKind.Metal, Foliage = leaves ? card : null }, default, _ => { }).Fragments[0];
    }
}
