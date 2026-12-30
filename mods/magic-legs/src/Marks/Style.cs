namespace MeowSci.SurfaceMarks;

internal static class Style
{
    internal const MarkOwner Owner = MarkOwner.Vehicle;
    internal const string Id = "magic-legs", Label = "MagicLegs.Marks", Title = "Magic Legs Marks", Atlas = "Contacts.png";
    internal static ReadOnlySpan<uint> Mask(int tile) => VehicleMasks.Rows.Slice((tile-ContactTrail.Pad)*12,12);
}
