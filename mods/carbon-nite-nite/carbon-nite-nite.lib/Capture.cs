using Brutal.Numerics;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Cryotube
{
    public const double Reach = 15;
    private const double HalfHeight = .85, HalfWidth = .55, Flare = .65;
    private static readonly double3 Glass = new(0, 0, -1);
    private static readonly string TooFar = $"Move within {Reach:F0} m of the glass.";
    internal const double ReachStart = .125, Contact = .20, Docked = .32;
    private static readonly double3 Grip = new(0, 0, -.435);
    private static readonly doubleQuat Upright = doubleQuat.CreateFromRotationMatrix(
        new double4x4(0,0,-1,0, 0,-1,0,0, -1,0,0,0, 0,0,0,1));
    public string? Selection { get; set; }
    private KittenEva? target;
    private double3 contactPoint;
    private doubleQuat contactPose;

    public static List<KittenEva> Candidates(List<KittenEva>? buffer = null)
    {
        var result = buffer ?? [];
        result.Clear();
        if (Universe.CurrentSystem is { } system)
            foreach (var eva in system.All.OfType<KittenEva>())
                if (!eva.IsDisposed) result.Add(eva);
        return result;
    }

    private EVADoor? Hatch()
    {
        var tree = Parent.Tree!;
        tree.EnsureDerived(DerivedData.EvaSeats);
        foreach (var door in tree.EVADoors.Modules)
            if (door.Parent.FullPart == Parent && door.AlignedSeat == Seat) return door;
        return null;
    }

    // The glass is one metre forward of the part origin. Measure in its frame,
    // with a flared opening to allow approaches slightly off the centreline.
    internal static string? Approach(double3 offset, out double distance)
    {
        distance = offset.Length();
        if (!double.IsFinite(distance) || distance > Reach) return TooFar;
        var front = -offset.Z;
        if (front <= 0 || Math.Abs(offset.X) > HalfHeight + Flare * front || Math.Abs(offset.Y) > HalfWidth + Flare * front)
            return "Move in front of the glass.";
        return null;
    }

    public string? Check(KittenEva? eva, out double distance) =>
        Inspect(eva, out distance, out _, out _, out _) ??
        (FreezeJoules == 0 || AvailableJoules >= FreezeJoules ? null : "Insufficient battery charge.");

    private string? Inspect(KittenEva? eva, out double distance, out double3 point,
        out doubleQuat orientation, out EVADoor? hatch)
    {
        distance = double.NaN;
        point = default;
        orientation = default;
        hatch = null;
        if (eva == null || eva.IsDisposed || Universe.CurrentSystem?.All.Get<KittenEva>(KeyHash.Make(eva.Id)) != eva)
            return "Select a kitten on EVA.";
        if (Parent.Tree?.OwningVehicle is not { IsDisposed: false } host ||
            Seat.AssignedKittenHash != KeyHash.Zero || (Busy && target != eva)) return "Chamber unavailable.";
        foreach (var other in Moving)
            if (other != this && other.target == eva) return "Another chamber is retrieving this kitten.";
        if (Universe.KittenRoster.Find(KeyHash.Make(eva.Id)) is not { Kia: false, HasLethalDose: false } kitten ||
            (Universe.Rules.LifeSupport && kitten.Condition.IsIncapacitated(Universe.GetElapsedTime())))
            return "Kitten unavailable.";

        var inverse = (host.Body2Cce * Parent.Asmb2VehicleAsmb).Inverse();
        var offset = eva.GetPositionEcl() - host.GetPositionEcl()
            + (Grip - eva.CenterOfMassAsmb).Transform(eva.Body2Cce)
            - (Parent.PositionVehicleAsmb - host.CenterOfMassAsmb).Transform(host.Body2Cce);
        var metres = offset.Transform(inverse);
        orientation = inverse * eva.Body2Cce;
        point = metres / Parent.ScaleTotal;
        var reason = Approach(metres - Glass * Parent.ScaleTotal, out distance);
        if (reason != null) return reason;
        hatch = Hatch();
        return hatch == null ? "No hatch aligned with this berth." : null;
    }

    public bool Capture(KittenEva eva)
    {
        if (Busy || Inspect(eva, out _, out _, out _, out _) != null || !TrySpend(FreezeJoules)) return false;
        target = eva;
        Selection = eva.Id;
        Start(KeyHash.Make(eva.Id), waking: false);
        return true;
    }

    private bool Track(double seconds)
    {
        var eva = target!;
        if (Inspect(eva, out _, out contactPoint, out contactPose, out var door) != null) return false;
        progress = Math.Min(Contact, progress + seconds / duration);
        if (progress < Contact) return true;

        // The EVA stays under stock physics until the tip closes. From here on
        // one seated crew member owns the animated suit and the saved state.
        if (eva.BoardVehicle(Parent.Tree!.OwningVehicle!, door!) != CrewSeatResult.Seated) return false;
        target = null;
        Seal();
        return true;
    }

    private double3 Waist(double t, out doubleQuat rotation)
    {
        var rest = new double3(-.554, 0, -.57 + .15 * Ease(t, .72, .80)) + Grip.Transform(Upright);
        rotation = Upright;
        if (!Busy || t >= Docked) return rest;
        var outside = rest - double3.UnitZ * .87;
        if (Waking) return outside + (rest - outside) * Ease(t, .14, Docked);

        // Guide oblique arrivals to the centre before crossing the rim.
        var align = Ease(t, Contact, .286);
        rotation = doubleQuat.Slerp(contactPose, Upright, align);
        var approach = contactPoint + (outside - contactPoint) * align;
        return approach + (rest - approach) * Ease(t, .266, Docked);
    }
}
