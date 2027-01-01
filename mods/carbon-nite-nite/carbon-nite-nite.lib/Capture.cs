using Brutal.Numerics;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Cryotube
{
    public const double Reach = 15;
    private const double HalfHeight = .85, HalfWidth = .55, Flare = .65;
    private static readonly double3 Glass = new(0, 0, -1);
    private static readonly string TooFar = $"Beyond {Reach:F0} m";
    // Thaw runs backwards. Release to native EVA at Contact, then stow the
    // arm by ReachStart while the door is still fully open.
    internal const double ReachStart = .125, Contact = .20, Docked = .32;
    private static readonly double3 Grip = new(0, 0, -.435);
    private static readonly doubleQuat Upright = doubleQuat.CreateFromRotationMatrix(
        new double4x4(0,0,-1,0, 0,-1,0,0, -1,0,0,0, 0,0,0,1));
    public string? Selection { get; set; }
    // Only live, pre-contact grabs reserve a suit. Release the reference on
    // boarding, cancellation or disposal, even when the vessel is destroyed.
    private static readonly Dictionary<KittenEva, Cryotube> Claims = new(ReferenceEqualityComparer.Instance);
    private KittenEva? target;

    private void ReleaseTarget()
    {
        if (target == null) return;
        Claims.Remove(target);
        target = null;
    }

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
        foreach (var door in Parent.SubtreeModules.Get<EVADoor>())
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
            return "Outside capture cone";
        return null;
    }

    public string? Check(KittenEva? eva, out double distance, double? displayedCharge = null) =>
        Inspect(eva, out distance, out _, out _, out _) ??
        (FreezeJoules == 0 || (displayedCharge ?? AvailableJoules) >= FreezeJoules ? null : "Low battery");

    private string? Inspect(KittenEva? eva, out double distance, out double3 point,
        out doubleQuat orientation, out EVADoor? hatch)
    {
        distance = double.NaN;
        point = default;
        orientation = default;
        hatch = null;
        if (eva == null || eva.IsDisposed || Universe.CurrentSystem?.All.Get<KittenEva>(eva.Hash) != eva)
            return "Select an EVA kitten";
        if (Parent.Tree?.OwningVehicle is not { IsDisposed: false } host ||
            Seat.AssignedKittenHash != KeyHash.Zero || (Busy && target != eva)) return "Chamber unavailable.";
        if (Claims.TryGetValue(eva, out var other) && other != this)
            return "Claimed by another tube";
        if (Universe.KittenRoster.Find(eva.Hash) is not { Kia: false } kitten) return "No live crew record";
        if (kitten.HasLethalDose) return "Lethal radiation dose";
        if (Universe.Rules.LifeSupport && kitten.Condition.IsIncapacitated(Universe.GetElapsedTime()))
            return "Kitten incapacitated";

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
        return hatch == null ? "Hatch misaligned" : null;
    }

    public bool Capture(KittenEva eva)
    {
        if (Busy || Inspect(eva, out _, out contactPoint, out _, out _) != null || !TrySpend(FreezeJoules)) return false;
        Claims.Add(eva, this);
        target = eva;
        Selection = eva.Id;
        Start(eva.Hash, waking: false);
        return true;
    }

    private bool Track(double seconds)
    {
        var eva = target!;
        if (Inspect(eva, out _, out contactPoint, out contactPose, out var door) != null) return false;
        double previous = progress;
        progress = Math.Min(Contact, progress + seconds / duration);
        if (previous == 0 && progress > 0) PlayCue("CNN_Hinge");
        if (previous < ReachStart && progress >= ReachStart) PlayCue("CNN_Swish");
        if (progress < Contact) return true;

        // The EVA stays under stock physics until the tip closes. From here on
        // one seated crew member owns the animated suit and the saved state.
        if (eva.BoardVehicle(Parent.Tree!.OwningVehicle!, door!) != CrewSeatResult.Seated) return false;
        ReleaseTarget();
        Seal();
        PlayCue("CNN_Love");
        PlayCue("CNN_Reel");
        return true;
    }

    private double3 exitWaist;

    private double3 ExitWaist(EVADoor door)
    {
        // Match EVADoor.ComputeFreeFloatSpawnPositionAsmb for the stock
        // backpack (0.930 m radius, COM 0.419 m above its origin). These
        // dimensions affect only the last frame of the visual stand-in.
        var suitCenter = new double3(0, 0, -.419);
        var offset = door.Parent.PositionVehicleAsmb - Parent.PositionVehicleAsmb;
        var center = offset + offset.NormalizeOrZero() * (.930 + .25) + suitCenter;
        return center.Transform(Parent.Asmb2VehicleAsmb.Inverse()) / Parent.ScaleTotal
            + (Grip - suitCenter).Transform(Upright);
    }

    private double3 Waist(double t, out doubleQuat rotation)
    {
        var rest = new double3(-.554, 0, -.57 + .15 * Ease(t, VacuumStart, .80)) + Grip.Transform(Upright);
        rotation = Upright;
        if (!Busy || t >= Docked) return rest;
        if (Waking) return exitWaist + (rest - exitWaist) * Ease(t, Contact, Docked);
        var outside = rest - double3.UnitZ * .87;

        // Guide oblique arrivals to the centre before crossing the rim.
        var align = Ease(t, Contact, .286);
        rotation = doubleQuat.Slerp(contactPose, Upright, align);
        var approach = contactPoint + (outside - contactPoint) * align;
        return approach + (rest - approach) * Ease(t, .266, Docked);
    }
}
