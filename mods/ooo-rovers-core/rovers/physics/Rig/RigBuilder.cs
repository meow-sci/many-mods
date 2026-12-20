using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// Which part each piece of a built rig came from, and how the rover frame lies in the vehicle's, for the adapter
/// (posing sub-parts, handing the solver its orientation).
/// </summary>
public sealed class RigLayout
{
    /// <summary>Turns the rover frame (+X up, +Y right, +Z forward) into the vehicle's own frame.</summary>
    public Quaternion Frame { get; init; } = Quaternion.Identity;

    /// <summary>Index of the core that sets the frame and drives; -1 without one (nothing drives).</summary>
    public int Core { get; init; } = -1;

    /// <summary>Per rig wheel: its wheel part and its motor part (-1 for none).</summary>
    public int[] WheelParts { get; init; } = [];
    public int[] MotorParts { get; init; } = [];

    /// <summary>Per rig joint: the suspension part it belongs to.</summary>
    public int[] JointParts { get; init; } = [];
}

/// <summary>
/// Builds a rover's mechanism from its parts (docs/rovers/parts.md, "Rules"): chains of suspension, motor and wheel
/// hanging on any part, motors and wheels straight on a body included. The rover core sets the frame; without one the
/// first suspension's (or wheel's) axes are taken and nothing drives or steers. Never throws; what it cannot use is
/// left out with a warning. Used by the lab and by the game.
/// </summary>
public static class RigBuilder
{
    /// <summary>Ride frequency corner springs are set to, Hz, within their wheel rate range.</summary>
    public const float RideFrequency = 1.0f;

    /// <summary>Rocker-bogie pivot friction, N m per newton the side carries per metre of wheelbase: "small".</summary>
    private const float RockerFriction = 0.0015f;

    /// <summary>How far a partner's pivot may lie from the mirror of the other's, along and up, m.</summary>
    private const float PartnerReach = 0.25f;

    /// <summary>A hub further than this from the suspension's hub point it was matched to is warned about, m.</summary>
    private const float HubReach = 0.25f;

    public static RoverRig Build(PartCatalogue catalogue, IReadOnlyList<PlacedPart> parts, float totalMass, Matrix4x4 totalInertia,
        Vector3 centreOfMass, float gravity, List<string> warnings, int core = -1) =>
        Build(catalogue, parts, totalMass, totalInertia, centreOfMass, gravity, warnings, out _, core);

    public static RoverRig Build(PartCatalogue catalogue, IReadOnlyList<PlacedPart> parts, float totalMass, Matrix4x4 totalInertia,
        Vector3 centreOfMass, float gravity, List<string> warnings, out RigLayout layout, int core = -1)
    {
        int n = parts.Count;
        var neighbours = new List<int>[n];
        var at = new Dictionary<int, int>(n);
        for (int k = 0; k < n; k++)
        {
            neighbours[k] = [];
            at[parts[k].Index] = k;
        }
        for (int k = 0; k < n; k++)
        {
            if (!at.TryGetValue(parts[k].Parent, out int parent) || parent == k) continue;
            neighbours[k].Add(parent);
            neighbours[parent].Add(k);
        }

        // The frame: the chosen core, else the first one, else a suspension's or wheel's own axes.
        int chosen = -1, firstCore = -1, firstSuspension = -1, firstWheel = -1;
        for (int k = 0; k < n; k++)
        {
            string id = parts[k].PartId;
            if (string.IsNullOrEmpty(id)) continue;
            if (catalogue.IsCore(id) && firstCore < 0) firstCore = k;
            if (catalogue.Suspension(id) is not null && firstSuspension < 0) firstSuspension = k;
            if (catalogue.Wheel(id) is not null && firstWheel < 0) firstWheel = k;
        }
        if (core >= 0 && core < n && catalogue.IsCore(parts[core].PartId)) chosen = core;
        else
        {
            if (core >= 0) warnings.Add($"Part {core} is not a rover core; the first core is used.");
            chosen = firstCore;
        }
        bool drives = chosen >= 0;
        if (!drives) warnings.Add("No rover core: the wheels roll and carry, but nothing drives, steers or brakes.");
        int frameFrom = chosen >= 0 ? chosen : firstSuspension >= 0 ? firstSuspension : firstWheel;
        Quaternion frame = frameFrom >= 0 ? Unit(parts[frameFrom].Orientation) : Quaternion.Identity;
        Quaternion toRover = Quaternion.Conjugate(frame);
        Vector3 Place(Vector3 vehicle) => Vector3.Transform(vehicle - centreOfMass, toRover);
        Vector3 Turn(Vector3 vehicle) => Vector3.Transform(vehicle, toRover);
        Vector3 PartPoint(int k, Vector3 local) => Place(parts[k].Position + Vector3.Transform(local * parts[k].Scale, Unit(parts[k].Orientation)));
        Vector3 PartAxis(int k, Vector3 local) => Turn(Vector3.Transform(local, Unit(parts[k].Orientation)));

        // Chains: wheel, its motor (next to it in the tree), the suspension next to that (or to the wheel).
        var wheelParts = new List<int>();
        var motorOf = new List<int>();
        var suspensionOf = new List<int>();
        var usedMotor = new HashSet<int>();
        for (int k = 0; k < n; k++)
        {
            if (catalogue.Wheel(parts[k].PartId) is null) continue;
            int motor = Nearest(k, neighbours[k], m => catalogue.Motor(parts[m].PartId) is not null && !usedMotor.Contains(m), parts);
            if (motor >= 0) usedMotor.Add(motor);
            int from = motor >= 0 ? motor : k;
            int suspension = Nearest(from, neighbours[from], s => s != k && catalogue.Suspension(parts[s].PartId) is not null, parts);
            wheelParts.Add(k);
            motorOf.Add(motor);
            suspensionOf.Add(suspension);
        }

        // Where on its suspension each wheel hangs: the connector it hangs on, else the nearest hub point.
        var slot = new HubSlot[wheelParts.Count];
        var claimed = new HashSet<(int, HubSlot)>();
        for (int w = 0; w < wheelParts.Count; w++)
        {
            int s = suspensionOf[w];
            if (s < 0) continue;
            var spec = catalogue.Suspension(parts[s].PartId)!;
            int mount = motorOf[w] >= 0 ? motorOf[w] : wheelParts[w];
            HubSlot pick = SlotByConnector(spec, parts, mount, s);
            float gap = 0;
            if (pick == HubSlot.None)
            {
                float best = float.MaxValue;
                foreach (HubSlot candidate in Slots(spec))
                {
                    if (claimed.Contains((s, candidate))) continue;
                    float d = Vector3.Distance(PartPoint(s, HubPoint(spec, candidate)), Place(parts[mount].Position));
                    if (d < best)
                    {
                        best = d;
                        pick = candidate;
                    }
                }
                gap = best;
            }
            if (pick == HubSlot.None || !claimed.Add((s, pick)))
            {
                warnings.Add($"Wheel part {wheelParts[w]} finds no free hub on suspension part {s}; it is taken as fixed to the body.");
                suspensionOf[w] = -1;
                continue;
            }
            if (gap > HubReach) warnings.Add($"Wheel part {wheelParts[w]} hangs {gap:0.00} m from its suspension's hub.");
            slot[w] = pick;
        }

        // Hubs and axles in the rover frame, then the static share of the mass each wheel carries.
        int count = wheelParts.Count;
        var hubs = new Vector3[count];
        var axles = new Vector3[count];
        for (int w = 0; w < count; w++)
        {
            int k = wheelParts[w];
            hubs[w] = PartPoint(k, new Vector3(0, catalogue.WheelCentreY(parts[k].PartId), 0));
            axles[w] = PartAxis(k, Vector3.UnitY);
        }
        float[] share = StaticShares(hubs, totalMass);

        var joints = new List<JointSpec>();
        var jointParts = new List<int>();
        var coords = new List<CoordSpec>();
        var mounts = new List<WheelMount>();

        // Rocker-bogies: pair left and right, one differential coordinate per pair.
        var rockers = new List<int>();
        foreach (int s in suspensionOf)
            if (s >= 0 && catalogue.Suspension(parts[s].PartId)!.Kind == SuspensionKind.RockerBogie && !rockers.Contains(s)) rockers.Add(s);
        var rockerJoint = new Dictionary<int, (int Rocker, int Bogie)>();
        Vector3 middle = chosen >= 0 ? Place(parts[chosen].Position) : default;
        var partner = PairRockers(rockers, catalogue, parts, PartPoint, middle);
        foreach (int s in rockers)
        {
            if (rockerJoint.ContainsKey(s)) continue;
            int other = partner.GetValueOrDefault(s, -1);
            int beta = coords.Count;
            float sideLoad = 0, wheelbase = catalogue.Suspension(parts[s].PartId)!.Wheelbase * parts[s].Scale;
            for (int w = 0; w < count; w++) if (suspensionOf[w] == s || suspensionOf[w] == other) sideLoad += share[w] * MathF.Max(gravity, 0);
            if (other < 0) sideLoad *= 2;   // reckoned per side below
            float friction = RockerFriction * 0.5f * sideLoad * MathF.Max(wheelbase, 0.5f);
            var spec = catalogue.Suspension(parts[s].PartId)!;
            coords.Add(new CoordSpec(-spec.RockerLimit, spec.RockerLimit, 0, 0, 0, 0, friction, Locked: other < 0));
            if (other < 0) warnings.Add($"Rocker-bogie part {s} has no partner on the other side: its rocker is held level.");
            foreach (int side in other >= 0 ? new[] { s, other } : new[] { s })
            {
                var sp = catalogue.Suspension(parts[side].PartId)!;
                Vector3 axis = PartAxis(side, sp.PivotAxis);
                // The differential: one rocker turns nose up while the other turns nose down.
                float factor = side == s ? 1 : -1;
                joints.Add(new JointSpec(-1, PartPoint(side, sp.Pivot), axis, beta, factor, sp.MassRocker * parts[side].VolumeScale,
                    PartPoint(side, sp.MassCentreRocker)));
                jointParts.Add(side);
                int rocker = joints.Count - 1;
                int gamma = coords.Count;
                coords.Add(new CoordSpec(-sp.BogieLimit, sp.BogieLimit, 0, 0, 0, 0, friction, false));
                joints.Add(new JointSpec(rocker, PartPoint(side, sp.BogiePivot), axis, gamma, 1, sp.MassBogie * parts[side].VolumeScale,
                    PartPoint(side, sp.MassCentreBogie)));
                jointParts.Add(side);
                rockerJoint[side] = (rocker, joints.Count - 1);
            }
        }

        // Wheels in part order: corners get their joint and coordinate as their wheel comes.
        var wheelOut = new List<int>();
        var motorOut = new List<int>();
        // Identical scaled wheels share a spec (and thus a pressure table) within this rig.
        Dictionary<(WheelSpec, float), WheelSpec>? scaledWheels = null;
        for (int w = 0; w < count; w++)
        {
            int k = wheelParts[w], s = suspensionOf[w], m = motorOf[w];
            var wheel = catalogue.Wheel(parts[k].PartId)!;
            float scale = parts[k].Scale;
            if (scale != 1)
            {
                scaledWheels ??= new();
                var key = (wheel, scale);
                if (!scaledWheels.TryGetValue(key, out WheelSpec? scaled)) scaledWheels[key] = scaled = wheel.AtScale(scale);
                wheel = scaled;
            }
            MotorSpec? motor = m >= 0 ? catalogue.Motor(parts[m].PartId)?.AtScale(parts[m].Scale) : null;
            float motorMass = m >= 0 ? catalogue.MotorMass(parts[m].PartId) * parts[m].VolumeScale : 0;
            Vector3 hub = hubs[w], axle = axles[w];
            int joint = -1;
            bool camber = false;
            Vector3 steerPivot = hub;
            float steerLimit = 0, steerRate = 0;
            if (s >= 0)
            {
                var spec = catalogue.Suspension(parts[s].PartId)!;
                if (spec.Kind == SuspensionKind.Corner)
                {
                    steerPivot = PartPoint(s, spec.SteerPivot);
                    Vector3 pivot = PartPoint(s, spec.Pivot);
                    Vector3 axis = -PartAxis(s, spec.PivotAxis);
                    float lever = Vector3.Cross(axis, steerPivot - pivot).X;
                    float suspensionScale = parts[s].Scale;
                    float travelUp = spec.TravelUp * suspensionScale, travelDown = spec.TravelDown * suspensionScale;
                    if (lever < 0)
                    {
                        // Mounted upside down: what was drawn as bump is droop.
                        axis = -axis;
                        lever = -lever;
                        (travelUp, travelDown) = (travelDown, travelUp);
                    }
                    if (lever < 0.05f)
                    {
                        warnings.Add($"Suspension part {s} barely moves its wheel up and down ({lever:0.000} m per radian): it is held fixed.");
                        lever = 0;
                    }
                    float movingMass = spec.MassMoving * parts[s].VolumeScale;
                    coords.Add(CornerSpring(spec, share[w], wheel.Mass + motorMass, movingMass, suspensionScale, lever, travelUp, travelDown, gravity));
                    joints.Add(new JointSpec(-1, pivot, axis, lever > 0 ? coords.Count - 1 : -1, 1, movingMass,
                        PartPoint(s, spec.MassCentreMoving)));
                    jointParts.Add(s);
                    joint = joints.Count - 1;
                    camber = true;
                    steerLimit = spec.SteerMax;
                    steerRate = spec.SteerRate;
                }
                else
                {
                    var (rocker, bogie) = rockerJoint[s];
                    joint = slot[w] == HubSlot.Front ? rocker : bogie;
                    if (slot[w] != HubSlot.Middle)
                    {
                        steerPivot = PartPoint(s, slot[w] == HubSlot.Front ? spec.SteerPivotFront : spec.SteerPivotRear);
                        steerLimit = spec.SteerMax;
                        steerRate = spec.SteerRate;
                    }
                }
            }
            if (!drives)
            {
                motor = null;
                steerLimit = 0;
            }
            mounts.Add(new WheelMount(joint, hub, axle, camber, steerPivot, steerLimit, steerRate, wheel, motor, motorMass));
            wheelOut.Add(k);
            motorOut.Add(m);
        }

        // The craft's inertia about its centre, in the rover frame: R^T I R, with v_vehicle = v_rover M (row vectors).
        var turn = Matrix4x4.CreateFromQuaternion(frame);
        var inertia = turn * totalInertia * Matrix4x4.Transpose(turn);
        inertia.M44 = 1;
        inertia.M14 = inertia.M24 = inertia.M34 = inertia.M41 = inertia.M42 = inertia.M43 = 0;

        layout = new RigLayout
        {
            Frame = frame, Core = chosen, WheelParts = [.. wheelOut], MotorParts = [.. motorOut], JointParts = [.. jointParts],
        };
        return RoverRig.Create([.. joints], [.. coords], [.. mounts], totalMass, inertia, warnings);
    }

    /// <summary>
    /// Spring, preload and dampers of a corner so that, carrying its share of the craft at <paramref name="gravity"/>,
    /// the arm rests where it is drawn, with the ride frequency within the part's wheel rate range.
    /// </summary>
    private static CoordSpec CornerSpring(SuspensionSpec spec, float share, float unsprung, float movingMass, float scale,
        float lever, float travelUp, float travelDown,
        float gravity)
    {
        if (lever <= 0) return new CoordSpec(0, 0, 0, 0, 0, 0, 0, true);
        float sprung = MathF.Max(share - unsprung - movingMass, 0.1f * share);
        float omega = 2 * MathF.PI * RideFrequency;
        float rate = Math.Clamp(sprung * omega * omega, spec.WheelRateMin * scale, spec.WheelRateMax * scale);
        float k = rate * lever * lever;
        float preload = sprung * MathF.Max(gravity, 0) * lever;
        float critical = 2 * MathF.Sqrt(rate * sprung) * lever * lever;
        return new CoordSpec(-travelDown / lever, travelUp / lever, k, -preload / k, spec.DampingBump * critical,
            spec.DampingRebound * critical, 0, false);
    }

    /// <summary>
    /// The mass each wheel carries standing level, kg: a share linear across the footprint (as equal springs under a
    /// stiff body give), balancing about the centre of mass, never below zero.
    /// </summary>
    internal static float[] StaticShares(Vector3[] hubs, float mass)
    {
        int n = hubs.Length;
        var shares = new float[n];
        if (n == 0) return shares;
        double s1 = n, sy = 0, sz = 0, syy = 0, syz = 0, szz = 0;
        foreach (var h in hubs)
        {
            sy += h.Y;
            sz += h.Z;
            syy += h.Y * h.Y;
            syz += h.Y * h.Z;
            szz += h.Z * h.Z;
        }
        // Wheels in a line cannot balance about both axes: a little of each keeps the system solvable.
        syy += 1e-4 * n;
        szz += 1e-4 * n;
        // [n sy sz; sy syy syz; sz syz szz] [a b c] = [mass 0 0], by Cramer's rule.
        double det = s1 * (syy * szz - syz * syz) - sy * (sy * szz - syz * sz) + sz * (sy * syz - syy * sz);
        double a = mass * (syy * szz - syz * syz) / det;
        double b = -mass * (sy * szz - syz * sz) / det;
        double c = mass * (sy * syz - syy * sz) / det;
        float total = 0;
        for (int i = 0; i < n; i++)
        {
            shares[i] = (float)Math.Max(a + b * hubs[i].Y + c * hubs[i].Z, 0);
            if (!float.IsFinite(shares[i])) shares[i] = mass / n;
            total += shares[i];
        }
        for (int i = 0; i < n; i++) shares[i] = total > 0 ? shares[i] * mass / total : mass / n;
        return shares;
    }

    private enum HubSlot : byte { None, Hub, Front, Middle, Rear }

    private static IEnumerable<HubSlot> Slots(SuspensionSpec spec) =>
        spec.Kind == SuspensionKind.Corner ? [HubSlot.Hub] : [HubSlot.Front, HubSlot.Middle, HubSlot.Rear];

    private static Vector3 HubPoint(SuspensionSpec spec, HubSlot slot) => slot switch
    {
        HubSlot.Front => spec.HubFront,
        HubSlot.Middle => spec.HubMiddle,
        HubSlot.Rear => spec.HubRear,
        _ => spec.Hub,
    };

    private static HubSlot SlotByConnector(SuspensionSpec spec, IReadOnlyList<PlacedPart> parts, int mount, int suspension)
    {
        if (parts[mount].Parent != parts[suspension].Index) return HubSlot.None;
        string key = parts[mount].ParentConnector;
        if (spec.Kind == SuspensionKind.Corner) return key == spec.HubConnector ? HubSlot.Hub : HubSlot.None;
        return key switch
        {
            "HubFront" => HubSlot.Front,
            "HubMiddle" => HubSlot.Middle,
            "HubRear" => HubSlot.Rear,
            _ => HubSlot.None,
        };
    }

    /// <summary>
    /// Partners: a left and a right rocker-bogie of the same size whose pivots mirror each other best across the core's
    /// middle plane, within <see cref="PartnerReach"/> along and up (docs/rovers/parts.md, "Rocker-bogies").
    /// </summary>
    private static Dictionary<int, int> PairRockers(List<int> rockers, PartCatalogue catalogue, IReadOnlyList<PlacedPart> parts,
        Func<int, Vector3, Vector3> point, Vector3 middle)
    {
        var pairs = new List<(float Gap, int Left, int Right)>();
        foreach (int l in rockers)
        {
            var left = catalogue.Suspension(parts[l].PartId)!;
            if (!left.Left) continue;
            foreach (int r in rockers)
            {
                var right = catalogue.Suspension(parts[r].PartId)!;
                if (right.Left || right.Size != left.Size) continue;
                Vector3 a = point(l, left.Pivot) - middle, b = point(r, right.Pivot) - middle;
                float along = MathF.Abs(a.Z - b.Z), up = MathF.Abs(a.X - b.X);
                if (along > PartnerReach || up > PartnerReach) continue;
                pairs.Add((along + up + MathF.Abs(a.Y + b.Y), l, r));
            }
        }
        pairs.Sort((x, y) => x.Gap.CompareTo(y.Gap));
        var partner = new Dictionary<int, int>();
        foreach (var (_, l, r) in pairs)
        {
            if (partner.ContainsKey(l) || partner.ContainsKey(r)) continue;
            partner[l] = r;
            partner[r] = l;
        }
        return partner;
    }

    private static int Nearest(int from, List<int> candidates, Func<int, bool> accept, IReadOnlyList<PlacedPart> parts)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        foreach (int c in candidates)
        {
            if (!accept(c)) continue;
            float d = Vector3.DistanceSquared(parts[c].Position, parts[from].Position);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = c;
            }
        }
        return best;
    }

    private static Quaternion Unit(Quaternion q)
    {
        float length = q.Length();
        return length > 1e-6f && float.IsFinite(length) ? Quaternion.Normalize(q) : Quaternion.Identity;
    }
}
