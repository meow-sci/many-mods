namespace MeowSci.SurfaceMarks;

internal static class Style
{
    internal const MarkOwner Owner = MarkOwner.Eva;
    internal const string Id = "one-small-step", Label = "OneSmallStep", Title = "One Small Step", Atlas = "Soles.png";
    internal static ReadOnlySpan<uint> Mask(int tile) => MeowSci.OneSmallStepLib.SoleMasks.Rows.Slice((tile-1)*12,12);
}
