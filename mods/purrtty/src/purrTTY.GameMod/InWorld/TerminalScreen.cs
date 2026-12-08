using KSA;
using purrTTY.GameMod.InWorld.Settings;

namespace purrTTY.GameMod.InWorld;

/// <summary>
///     The screen contract between purrTTY's part assets and its in-world terminals. A part
///     shows a terminal by placing the <see cref="SubPartTemplateId"/> sub-part (the Flat
///     Terminal does, under the key <c>Screen</c>; any mod may). That sub-part's frame is the
///     panel's frame (x right, y up, z out of the glass, origin at the panel centre) and its
///     placement <c>Scale</c> X/Y is the panel's width/height in metres, so a terminal bound to
///     it needs no offset or rotation. Its +Y is the screen's top: on the Flat Terminal parts the
///     edge with the red marker, whichever way the part is turned. See
///     parts/flat-terminal/FlatTerminal.xml and docs/how-to.md.
/// </summary>
public static class TerminalScreen
{
    /// <summary>The <c>SubPart</c> template id of a purrTTY screen.</summary>
    public const string SubPartTemplateId = "purrTTY_Screen_SubPart";

    /// <summary>True when <paramref name="part"/> is a placed purrTTY screen sub-part.</summary>
    public static bool IsScreen(Part? part) =>
        part != null && string.Equals(part.Template?.Id, SubPartTemplateId, StringComparison.Ordinal);

    /// <summary>
    ///     The screen of <paramref name="part"/>: the part itself when it is one, else its first
    ///     direct sub-part that is one, else null.
    /// </summary>
    public static Part? Find(Part? part)
    {
        if (part == null)
        {
            return null;
        }

        if (IsScreen(part))
        {
            return part;
        }

        foreach (Part sub in part.SubParts)
        {
            if (IsScreen(sub))
            {
                return sub;
            }
        }

        return null;
    }

    /// <summary>A purrTTY screen on a vehicle: the top-level part, its index among parts with its id, and the screen.</summary>
    public readonly record struct Placement(Part Part, int PartIndex, Part Screen);

    /// <summary>Every purrTTY screen on <paramref name="vehicle"/>, in part order (empty for null).</summary>
    public static List<Placement> FindAll(Vehicle? vehicle)
    {
        var result = new List<Placement>();
        if (vehicle == null)
        {
            return result;
        }

        foreach (Part part in vehicle.Parts.Parts)
        {
            if (Find(part) is { } screen)
            {
                result.Add(new Placement(part, VehicleLookup.IndexOf(vehicle, part), screen));
            }
        }

        return result;
    }

    /// <summary>
    ///     Binds <paramref name="record"/> to <paramref name="screen"/>: anchors it to that
    ///     sub-part with no offset or rotation, sized to the screen's placement scale (including
    ///     any scale of the part it sits on).
    /// </summary>
    public static void Fit(InWorldTerminalRecord record, Part screen)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(screen);

        record.TargetSubPartId = screen.Id;
        record.PartOffsetX = record.PartOffsetY = record.PartOffsetZ = 0f;
        record.PartRotationX = record.PartRotationY = record.PartRotationZ = 0f;
        var scale = screen.ScaleTotal;
        record.PartWidthMeters = (float)scale.X;
        record.PartHeightMeters = (float)scale.Y;
    }
}
