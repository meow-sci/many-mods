using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>A sub-part as built: its key, and its pivot and turn in its part's frame (the template's transform).</summary>
internal readonly record struct SubPartRest(string Key, Vector3 Pivot, Quaternion Rotation);

/// <summary>How one sub-part follows the rig (docs/rovers/integration.md, "Looks").</summary>
internal enum PoseRole : byte
{
    /// <summary>Carried by a wheel's upright (steers and bounces with it).</summary>
    Carried,

    /// <summary>Carried and turning with the wheel about its axle.</summary>
    Spinning,

    /// <summary>A suspension link (rocker, bogie) turning with its joint.</summary>
    Link,

    /// <summary>A corner's arm, hinged on the bracket and turned so its ball end meets the upright.</summary>
    Arm,

    /// <summary>Fixed at its pivot, aimed at a point that moves (upper damper, coil, tie rod).</summary>
    AimFixed,

    /// <summary>Carried by the lower arm at its pivot, aimed at a fixed point (lower damper).</summary>
    AimFromArm,
}

/// <summary>One sub-part to pose and where it is now, in its part's frame.</summary>
internal struct PoseItem
{
    public int Part, Sub;
    public PoseRole Role;
    public int Wheel, Joint;

    /// <summary>Rest pivot in the rover frame; the aim target or the arm's ball end at rest, rover frame.</summary>
    public Vector3 Pivot, Target;

    /// <summary>For aims: the arm item whose move carries the pivot or the target (-1 none), or the wheel carrying the target.</summary>
    public int Via;
    public bool ViaWheel;

    public Vector3 PartPivot;
    public Quaternion RestRotation;

    // The part's frame in the rover frame: a part point x is at PartRotation (PartScale x) + PartShift.
    public Quaternion PartRotation;
    public Vector3 PartShift;
    public float PartScale;

    // This frame's rigid move in the rover frame (rest p to R p + t), and the result in the part's frame.
    public Quaternion R;
    public Vector3 T;
    public Vector3 Position;
    public Quaternion Rotation;
}

/// <summary>
/// Which sub-parts of a rover move and how (docs/rovers/integration.md, "Looks"), found by part family (wheel, motor,
/// suspension, from the rig's layout and the catalogue) and sub-part key only, never by part id: "Wheel" and "Inner" on
/// wheels and "Rotor" on motors spin; everything else on a wheel or motor is carried by the upright; on a suspension,
/// "Upright", "SteerFront" and "SteerRear" are carried by the nearest steered wheel, "Rocker" and "Bogie" follow the
/// joint whose pivot is nearest, "UpperArm" and "LowerArm" swing to meet the upright, "SpringUpper" and "Coil" aim
/// from their pivot at "SpringLower"'s, which rides on "LowerArm" and aims back, and "TieRod" aims at the catalogue's
/// tie rod end on the upright. Game free; built on the main thread when the rig is.
/// </summary>
internal sealed class PosePlan
{
    private readonly PoseItem[] _items;

    private PosePlan(PoseItem[] items) => _items = items;

    public Span<PoseItem> Items => _items;

    /// <summary>
    /// The plan for a rig. <paramref name="subParts"/> gives a part's sub-parts by part index (null for none);
    /// <paramref name="centreOfMass"/> is the one the rig was built about (vehicle frame).
    /// </summary>
    public static PosePlan Build(RoverRig rig, RigLayout layout, IReadOnlyList<PlacedPart> parts, Vector3 centreOfMass, PartCatalogue catalogue,
        Func<int, IReadOnlyList<SubPartRest>?> subParts)
    {
        var items = new List<PoseItem>();
        Quaternion toRover = Quaternion.Conjugate(layout.Frame);
        WheelMount[] wheels = rig.Wheels.ToArray();

        void Frame(ref PoseItem item, int part)
        {
            PlacedPart p = parts[part];
            item.PartRotation = Quaternion.Normalize(toRover * Quaternion.Normalize(p.Orientation));
            item.PartShift = Vector3.Transform(p.Position - centreOfMass, toRover);
            item.PartScale = p.Scale;
            item.Pivot = Vector3.Transform(item.PartPivot * item.PartScale, item.PartRotation) + item.PartShift;
        }

        PoseItem New(int part, int sub, SubPartRest rest, PoseRole role)
        {
            var item = new PoseItem { Part = part, Sub = sub, Role = role, Wheel = -1, Joint = -1, Via = -1, PartPivot = rest.Pivot, RestRotation = rest.Rotation };
            Frame(ref item, part);
            return item;
        }

        // Wheels and motors.
        for (int i = 0; i < wheels.Length && i < layout.WheelParts.Length; i++)
        {
            foreach (var (part, spinKeys) in new[] { (layout.WheelParts[i], new[] { "Wheel", "Inner" }), (layout.MotorParts[i], new[] { "Rotor" }) })
            {
                if (part < 0 || part >= parts.Count || subParts(part) is not { } list) continue;
                for (int s = 0; s < list.Count; s++)
                {
                    PoseItem item = New(part, s, list[s], Array.IndexOf(spinKeys, list[s].Key) >= 0 ? PoseRole.Spinning : PoseRole.Carried);
                    item.Wheel = i;
                    items.Add(item);
                }
            }
        }

        // Suspensions: every part that owns joints.
        foreach (int part in layout.JointParts.Distinct())
        {
            if (part < 0 || part >= parts.Count || subParts(part) is not { } list) continue;
            SuspensionSpec? spec = catalogue.Suspension(parts[part].PartId);
            var joints = new List<int>();
            for (int j = 0; j < layout.JointParts.Length; j++) if (layout.JointParts[j] == part) joints.Add(j);
            var steered = new List<int>();
            var carried = new List<int>();
            for (int i = 0; i < wheels.Length; i++)
            {
                if (!joints.Contains(wheels[i].Joint)) continue;
                carried.Add(i);
                if (Steering.Steers(wheels[i])) steered.Add(i);
            }
            int first = items.Count;
            int lowerArm = -1;
            for (int s = 0; s < list.Count; s++)
            {
                SubPartRest rest = list[s];
                PoseItem item = New(part, s, rest, PoseRole.Carried);
                switch (rest.Key)
                {
                    case "Upright" or "SteerFront" or "SteerRear":
                        item.Wheel = Nearest(steered.Count > 0 ? steered : carried, i => wheels[i].SteerPivot, item.Pivot);
                        if (item.Wheel < 0) continue;
                        break;
                    case "Rocker" or "Bogie":
                        item.Role = PoseRole.Link;
                        item.Joint = Nearest(joints, j => rig.Joints[j].Pivot, item.Pivot);
                        break;
                    case "UpperArm" or "LowerArm" when spec is { Kind: SuspensionKind.Corner } && carried.Count > 0:
                        item.Role = PoseRole.Arm;
                        item.Wheel = carried[0];
                        item.Joint = joints.Count > 0 ? joints[0] : -1;
                        // The arms lie parallel to the virtual arm, their ball ends level with the upright's pivot
                        // outboard (docs/rovers/parts.md, "Corner suspensions").
                        Vector3 dir = spec.Hub - spec.Pivot;
                        Vector3 ball = rest.Pivot + dir * ((spec.SteerPivot.Y - rest.Pivot.Y) / dir.Y);
                        item.Target = Vector3.Transform(ball * item.PartScale, item.PartRotation) + item.PartShift;
                        if (rest.Key == "LowerArm") lowerArm = items.Count;
                        break;
                    case "SpringUpper" or "Coil" or "SpringLower" or "TieRod" when spec is { Kind: SuspensionKind.Corner } && carried.Count > 0:
                        item.Role = rest.Key == "SpringLower" ? PoseRole.AimFromArm : PoseRole.AimFixed;
                        item.Wheel = carried[0];
                        if (rest.Key == "TieRod")
                        {
                            if (!float.IsFinite(spec.TieOuter.X)) continue;
                            item.Target = Vector3.Transform(spec.TieOuter * item.PartScale, item.PartRotation) + item.PartShift;
                            item.ViaWheel = true;
                        }
                        break;
                    default:
                        continue;   // fixed: drawn where it was built
                }
                items.Add(item);
            }
            // Springs: the upper end's pivot, the lower end's pivot on the lower arm.
            int upper = -1, lower = -1;
            for (int k = first; k < items.Count; k++)
            {
                string key = list[items[k].Sub].Key;
                if (key == "SpringUpper") upper = k;
                if (key == "SpringLower") lower = k;
            }
            for (int k = first; k < items.Count; k++)
            {
                string key = list[items[k].Sub].Key;
                PoseItem item = items[k];
                if (key is "SpringUpper" or "Coil")
                {
                    if (lower < 0 || lowerArm < 0) { item.Role = PoseRole.Carried; item.Wheel = -1; }
                    else { item.Target = items[lower].Pivot; item.Via = lowerArm; }
                }
                else if (key == "SpringLower")
                {
                    if (upper < 0 || lowerArm < 0) { item.Role = PoseRole.Carried; item.Wheel = -1; }
                    else { item.Target = items[upper].Pivot; item.Via = lowerArm; }
                }
                items[k] = item;
            }
        }
        return new PosePlan([.. items]);
    }

    /// <summary>Poses every item for the rig at <paramref name="pose"/> with the wheels turned by <paramref name="spin"/> (rad, per wheel). Allocates nothing.</summary>
    public void Pose(RigPose pose, RoverRig rig, ReadOnlySpan<float> spin)
    {
        var wheels = rig.Wheels;
        var items = _items;
        // Rigid moves first; arms before the aims that ride on them.
        for (int k = 0; k < items.Length; k++)
        {
            ref PoseItem it = ref items[k];
            switch (it.Role)
            {
                case PoseRole.Carried:
                    // A corner piece that found nothing to follow (Wheel -1) stays where it was built.
                    it.R = it.Wheel >= 0 ? pose.WheelRotation(it.Wheel) : Quaternion.Identity;
                    it.T = it.Wheel >= 0 ? pose.WheelShift(it.Wheel) : Vector3.Zero;
                    break;
                case PoseRole.Spinning:
                {
                    WheelMount w = wheels[it.Wheel];
                    float angle = it.Wheel < spin.Length ? spin[it.Wheel] : 0;
                    Quaternion s = Quaternion.CreateFromAxisAngle(Vector3.Normalize(w.Axle), angle);
                    Quaternion r = pose.WheelRotation(it.Wheel);
                    it.R = r * s;
                    it.T = Vector3.Transform(w.Hub - Vector3.Transform(w.Hub, s), r) + pose.WheelShift(it.Wheel);
                    break;
                }
                case PoseRole.Link:
                    it.R = pose.JointRotation(it.Joint);
                    it.T = pose.JointShift(it.Joint);
                    break;
                case PoseRole.Arm:
                {
                    // The upright's move without its steering: that of the steering pivot.
                    WheelMount w = wheels[it.Wheel];
                    Vector3 moved = Vector3.Transform(w.SteerPivot, pose.WheelRotation(it.Wheel)) + pose.WheelShift(it.Wheel) - w.SteerPivot;
                    Vector3 axis = it.Joint >= 0 ? Vector3.Normalize(pose.JointAxis(it.Joint)) : Vector3.Transform(Vector3.UnitZ, it.PartRotation);
                    Quaternion r = Swing(it.Target - it.Pivot, it.Target + moved - it.Pivot, axis);
                    it.R = r;
                    it.T = it.Pivot - Vector3.Transform(it.Pivot, r);
                    break;
                }
            }
        }
        for (int k = 0; k < items.Length; k++)
        {
            ref PoseItem it = ref items[k];
            if (it.Role == PoseRole.AimFixed)
            {
                Vector3 target = it.ViaWheel ? Vector3.Transform(it.Target, pose.WheelRotation(it.Wheel)) + pose.WheelShift(it.Wheel)
                    : it.Via >= 0 ? Vector3.Transform(it.Target, items[it.Via].R) + items[it.Via].T : it.Target;
                Quaternion r = Arc(it.Target - it.Pivot, target - it.Pivot);
                it.R = r;
                it.T = it.Pivot - Vector3.Transform(it.Pivot, r);
            }
            else if (it.Role == PoseRole.AimFromArm)
            {
                ref PoseItem arm = ref items[it.Via];
                Vector3 pivot = Vector3.Transform(it.Pivot, arm.R) + arm.T;
                Quaternion r = Arc(it.Target - it.Pivot, it.Target - pivot);
                it.R = r;
                it.T = pivot - Vector3.Transform(it.Pivot, r);
            }
        }
        // Into each part's own frame: x' = G^-1 (M (G x)), G x = Q (scale x) + s.
        for (int k = 0; k < items.Length; k++)
        {
            ref PoseItem it = ref items[k];
            Quaternion q = it.PartRotation, qi = Quaternion.Conjugate(q);
            Quaternion rp = Quaternion.Normalize(qi * it.R * q);
            Vector3 tp = Vector3.Transform(Vector3.Transform(it.PartShift, it.R) + it.T - it.PartShift, qi);
            it.Position = Vector3.Transform(it.PartPivot, rp) + tp / it.PartScale;
            it.Rotation = Quaternion.Normalize(rp * it.RestRotation);
        }
    }

    /// <summary>A point of a posed item's sub-part (its own frame, about its pivot) in the rover frame, for checks.</summary>
    public static Vector3 InRover(in PoseItem it, Vector3 local) =>
        Vector3.Transform((it.Position + Vector3.Transform(local, it.Rotation)) * it.PartScale, it.PartRotation) + it.PartShift;

    private static int Nearest(List<int> candidates, Func<int, Vector3> place, Vector3 to)
    {
        int best = -1;
        float distance = float.MaxValue;
        foreach (int c in candidates)
        {
            float d = Vector3.DistanceSquared(place(c), to);
            if (d < distance)
            {
                distance = d;
                best = c;
            }
        }
        return best;
    }

    /// <summary>The turn about <paramref name="axis"/> that takes <paramref name="from"/> to <paramref name="to"/>, both seen across the axis.</summary>
    private static Quaternion Swing(Vector3 from, Vector3 to, Vector3 axis)
    {
        Vector3 a = from - axis * Vector3.Dot(from, axis), b = to - axis * Vector3.Dot(to, axis);
        if (a.LengthSquared() < 1e-12f || b.LengthSquared() < 1e-12f) return Quaternion.Identity;
        float angle = MathF.Atan2(Vector3.Dot(Vector3.Cross(a, b), axis), Vector3.Dot(a, b));
        return Quaternion.CreateFromAxisAngle(axis, angle);
    }

    /// <summary>The shortest turn taking direction <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static Quaternion Arc(Vector3 from, Vector3 to)
    {
        if (from.LengthSquared() < 1e-12f || to.LengthSquared() < 1e-12f) return Quaternion.Identity;
        Vector3 a = Vector3.Normalize(from), b = Vector3.Normalize(to);
        float dot = Vector3.Dot(a, b);
        if (dot > 0.999999f) return Quaternion.Identity;
        Vector3 c = Vector3.Cross(a, b);
        if (c.LengthSquared() < 1e-12f)
        {
            // Opposite: any axis across.
            Vector3 across = MathF.Abs(a.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(a, across)), MathF.PI);
        }
        return Quaternion.Normalize(new Quaternion(c, 1 + dot));
    }
}
