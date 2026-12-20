using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// A rover as a small mechanism (docs/rovers/physics.md, "The vehicle as a small mechanism"): a chassis with six
/// unknowns, a tree of hinges driven by coordinates, and spinning wheels. Immutable; positions are in the rover frame
/// (+X up, +Y right, +Z forward) at rest, relative to the whole craft's centre of mass.
/// </summary>
public sealed class RoverRig
{
    public const int MaxJoints = 16, MaxCoords = 12, MaxWheels = 12, MaxDepth = 4;

    /// <summary>The sprung part never falls below this share of the total mass.</summary>
    public const float MinSprungShare = 0.15f;

    /// <summary>Own inertia of a link or wheel per kg, m2, for the size of its pieces (docs/rovers/parts.md).</summary>
    internal const float PieceSpread = 0.0005f;

    /// <summary>Inertia added to every coordinate, kg m2, so a hinge with no mass below it still has an equation.</summary>
    internal const float Armature = 1e-4f;

    private const float StopFrequency = 6f;     // Hz of the chassis on a stop at the end of its travel
    private const float StopDampingRatio = 0.6f;

    private readonly JointSpec[] _joints;
    private readonly CoordSpec[] _coords;
    private readonly WheelMount[] _wheels;

    public ReadOnlySpan<JointSpec> Joints => _joints;
    public ReadOnlySpan<CoordSpec> Coords => _coords;
    public ReadOnlySpan<WheelMount> Wheels => _wheels;
    public int JointCount => _joints.Length;
    public int CoordCount => _coords.Length;
    public int WheelCount => _wheels.Length;

    public float TotalMass { get; }
    public Matrix4x4 TotalInertia { get; }

    /// <summary>The sprung part had to be clamped to 15 % of the mass or given an inertia of its own.</summary>
    public bool MassClamped { get; }

    /// <summary>Size of the solver's unknown vector: 6 for the chassis, one per free coordinate, one per wheel.</summary>
    public int Unknowns { get; }

    /// <summary>Unknowns that are suspension coordinates, after the six of the chassis.</summary>
    public int FreeCoords { get; }

    /// <summary>Per coordinate: its index in the unknowns, or -1 when locked or unused.</summary>
    internal readonly int[] CoordUnknown;

    /// <summary>Per joint: its ancestors from the chassis down to itself.</summary>
    internal readonly int[] Chain;
    internal readonly int[] ChainLength;

    /// <summary>Per coordinate: end stop stiffness (N m/rad at the end of travel) and damping, from the load it carries.</summary>
    internal readonly float[] StopStiffness, StopDamping;

    /// <summary>Per wheel: mass that moves with it (wheel, motor, part of its link), kg, for contact damping.</summary>
    internal readonly float[] UnsprungMass;

    /// <summary>Per wheel: +1 or -1, the sign of a spin that drives the rover forward; 0 for an axle along the rover.</summary>
    internal readonly float[] ForwardSpin;

    internal readonly MassModel Masses;

    private RoverRig(JointSpec[] joints, CoordSpec[] coords, WheelMount[] wheels, float totalMass, Matrix4x4 totalInertia,
        List<string> warnings)
    {
        _joints = joints;
        _coords = coords;
        _wheels = wheels;
        TotalMass = totalMass;
        TotalInertia = totalInertia;

        // Only coordinates that move a joint get an unknown: one nothing hangs on would have no mass.
        CoordUnknown = new int[coords.Length];
        Array.Fill(CoordUnknown, -1);
        int free = 0;
        for (int c = 0; c < coords.Length; c++)
        {
            if (coords[c].Locked) continue;
            bool used = false;
            foreach (var j in joints) used |= j.Coord == c;
            if (used) CoordUnknown[c] = 6 + free++;
        }
        FreeCoords = free;
        Unknowns = 6 + free + wheels.Length;

        Chain = new int[Math.Max(joints.Length, 1) * MaxDepth];
        ChainLength = new int[joints.Length];
        for (int j = 0; j < joints.Length; j++)
        {
            int depth = 0;
            for (int k = j; k >= 0 && depth < MaxDepth; k = joints[k].Parent) depth++;
            ChainLength[j] = depth;
            int at = depth;
            for (int k = j; k >= 0 && at > 0; k = joints[k].Parent) Chain[j * MaxDepth + --at] = k;
        }

        Masses = MassModel.Split(this, totalMass, totalInertia);
        MassClamped = Masses.Clamped;
        if (Masses.Clamped)
            warnings.Add($"The parts that move weigh more than the craft allows ({totalMass:0.#} kg in all): the body was given " +
                $"{MinSprungShare:P0} of the mass and the moving parts were scaled to fit.");

        UnsprungMass = new float[wheels.Length];
        ForwardSpin = new float[wheels.Length];
        for (int i = 0; i < wheels.Length; i++)
        {
            var w = wheels[i];
            float link = 0;
            if (w.Joint >= 0)
            {
                int sharing = 0;
                foreach (var other in wheels) if (other.Joint == w.Joint) sharing++;
                link = joints[w.Joint].Mass / Math.Max(sharing, 1);
            }
            UnsprungMass[i] = (w.Wheel.Mass + w.MotorMass + link) * Masses.PartScale;
            // Forward rolling: the tread at the bottom moves back, so the spin about the axle points along up x forward.
            float across = Vector3.Dot(w.Axle, Vector3.Cross(Vector3.UnitX, Vector3.UnitZ));
            ForwardSpin[i] = across > 0.1f ? 1 : across < -0.1f ? -1 : 0;
            if (ForwardSpin[i] == 0 && w.Motor is not null)
                warnings.Add($"Wheel {i} has its axle along the rover: its motor cannot drive it forward.");
        }

        // End stops: the chassis share each coordinate carries, at its wheels' lever, rings at StopFrequency on them.
        StopStiffness = new float[coords.Length];
        StopDamping = new float[coords.Length];
        float perWheel = totalMass / Math.Max(wheels.Length, 1);
        for (int c = 0; c < coords.Length; c++)
        {
            float inertia = 0;
            for (int i = 0; i < wheels.Length; i++)
            {
                int j = wheels[i].Joint;
                if (j < 0) continue;
                for (int d = 0; d < ChainLength[j]; d++)
                {
                    var joint = joints[Chain[j * MaxDepth + d]];
                    if (joint.Coord != c) continue;
                    Vector3 arm = wheels[i].Hub - joint.Pivot;
                    arm -= Vector3.Dot(arm, joint.Axis) * joint.Axis;
                    inertia += perWheel * joint.Factor * joint.Factor * arm.LengthSquared();
                }
            }
            foreach (var joint in joints)
                if (joint.Coord == c)
                    inertia += joint.Mass * Vector3.DistanceSquared(joint.MassCentre, joint.Pivot);
            inertia = MathF.Max(inertia, Armature);
            float omega = 2 * MathF.PI * StopFrequency;
            StopStiffness[c] = coords[c].Spring + inertia * omega * omega;
            StopDamping[c] = 2 * StopDampingRatio * MathF.Sqrt(StopStiffness[c] * inertia);
        }
    }

    /// <summary>
    /// Checks and keeps the mechanism. Anything unusable (a parent after its child, a coordinate out of range, a zero
    /// axis, non-finite numbers, more than the limits) is dropped or fixed with a line in <paramref name="warnings"/>.
    /// </summary>
    public static RoverRig Create(JointSpec[] joints, CoordSpec[] coords, WheelMount[] wheels, float totalMass, Matrix4x4 totalInertia,
        List<string> warnings)
    {
        var cleanCoords = new List<CoordSpec>();
        for (int c = 0; c < coords.Length && c < MaxCoords; c++)
        {
            var s = coords[c];
            if (!Finite(s.Min, s.Max, s.Spring, s.FreeAngle) || !Finite(s.BumpDamping, s.ReboundDamping, s.Friction, 0) || s.Min > s.Max)
            {
                warnings.Add($"Coordinate {c} has unusable limits or rates and is locked.");
                s = new CoordSpec(0, 0, 0, 0, 0, 0, 0, true);
            }
            cleanCoords.Add(s with
            {
                Spring = MathF.Max(s.Spring, 0), BumpDamping = MathF.Max(s.BumpDamping, 0),
                ReboundDamping = MathF.Max(s.ReboundDamping, 0), Friction = MathF.Max(s.Friction, 0),
            });
        }
        if (coords.Length > MaxCoords) warnings.Add($"Only {MaxCoords} suspension coordinates are simulated; the rest are locked.");

        var cleanJoints = new List<JointSpec>();
        var jointMap = new int[joints.Length];
        for (int j = 0; j < joints.Length; j++)
        {
            var s = joints[j];
            jointMap[j] = -1;
            if (cleanJoints.Count >= MaxJoints)
            {
                warnings.Add($"Only {MaxJoints} suspension joints are simulated; joint {j} is held fixed.");
                continue;
            }
            int parent = s.Parent >= 0 && s.Parent < j ? jointMap[s.Parent] : -1;
            if (s.Parent >= j) warnings.Add($"Joint {j} names a parent that comes after it; it hangs on the chassis.");
            float axisLength = s.Axis.Length();
            int coord = s.Coord;
            if (coord >= cleanCoords.Count)
            {
                warnings.Add($"Joint {j} names a coordinate that does not exist; it is held fixed.");
                coord = -1;
            }
            if (!Finite(s.Pivot) || !Finite(s.MassCentre) || !float.IsFinite(s.Factor) || !float.IsFinite(s.Mass) || !(axisLength > 1e-6f))
            {
                warnings.Add($"Joint {j} has no usable axis or position; it is held fixed.");
                coord = -1;
                axisLength = 1;
                s = s with { Axis = Vector3.UnitZ, Pivot = Finite(s.Pivot) ? s.Pivot : default, Factor = 0 };
            }
            if (parent >= 0 && cleanJoints.Count > 0 && Depth(cleanJoints, parent) >= MaxDepth)
            {
                warnings.Add($"Joint {j} hangs deeper than {MaxDepth} joints; it hangs on the chassis.");
                parent = -1;
            }
            jointMap[j] = cleanJoints.Count;
            cleanJoints.Add(s with
            {
                Parent = parent, Axis = s.Axis / axisLength, Coord = coord, Mass = MathF.Max(s.Mass, 0),
                MassCentre = Finite(s.MassCentre) ? s.MassCentre : s.Pivot,
            });
        }

        var cleanWheels = new List<WheelMount>();
        for (int i = 0; i < wheels.Length; i++)
        {
            var w = wheels[i];
            if (cleanWheels.Count >= MaxWheels)
            {
                warnings.Add($"Only {MaxWheels} wheels are simulated; wheel {i} is left out.");
                continue;
            }
            float axleLength = w.Axle.Length();
            var spec = w.Wheel;
            if (spec is null || !Finite(w.Hub) || !(axleLength > 1e-6f) || !(spec.Radius > 0) || !(spec.Width > 0) || !(spec.Mass > 0))
            {
                warnings.Add($"Wheel {i} has no usable size, hub or axle and is left out.");
                continue;
            }
            if (!(spec.SpinInertia > 0))
            {
                warnings.Add($"Wheel {i} has no spin inertia; it is taken as 0.7 m R^2.");
                spec = spec with { SpinInertia = 0.7f * spec.Mass * spec.Radius * spec.Radius };
            }
            int joint = w.Joint >= 0 && w.Joint < joints.Length ? jointMap[w.Joint] : -1;
            if (w.Joint >= joints.Length) warnings.Add($"Wheel {i} names a joint that does not exist; it sits on the chassis.");
            cleanWheels.Add(w with
            {
                Joint = joint, Axle = w.Axle / axleLength, Wheel = spec, SteerPivot = Finite(w.SteerPivot) ? w.SteerPivot : w.Hub,
                SteerLimit = float.IsFinite(w.SteerLimit) ? MathF.Max(w.SteerLimit, 0) : 0,
                SteerRate = float.IsFinite(w.SteerRate) ? MathF.Max(w.SteerRate, 0) : 0,
                MotorMass = float.IsFinite(w.MotorMass) ? MathF.Max(w.MotorMass, 0) : 0,
            });
        }
        if (cleanWheels.Count == 0) warnings.Add("The rover has no wheels.");

        if (!(totalMass > 0) || !float.IsFinite(totalMass))
        {
            float parts = 0;
            foreach (var j in cleanJoints) parts += j.Mass;
            foreach (var w in cleanWheels) parts += w.Wheel.Mass + w.MotorMass;
            warnings.Add("The craft has no usable mass; the parts' own mass is used.");
            totalMass = MathF.Max(2 * parts, 1);
        }
        if (!Finite(totalInertia))
        {
            warnings.Add("The craft has no usable inertia; one is made from its mass.");
            totalInertia = Matrix4x4.Identity * totalMass;
        }

        return new RoverRig([.. cleanJoints], [.. cleanCoords], [.. cleanWheels], totalMass, totalInertia, warnings);
    }

    private static int Depth(List<JointSpec> joints, int j)
    {
        int depth = 0;
        for (int k = j; k >= 0; k = joints[k].Parent) depth++;
        return depth;
    }

    private static bool Finite(float a, float b, float c, float d) => float.IsFinite(a + b + c + d);
    private static bool Finite(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);

    private static bool Finite(in Matrix4x4 m) =>
        float.IsFinite(m.M11 + m.M12 + m.M13 + m.M21 + m.M22 + m.M23 + m.M31 + m.M32 + m.M33);
}

/// <summary>
/// The sprung chassis: the craft's mass and inertia minus every link, wheel and motor at its rest place
/// (docs/rovers/physics.md, "Mass matrix").
/// </summary>
internal readonly struct MassModel
{
    public readonly float ChassisMass;
    public readonly Vector3 ChassisCentre;
    public readonly Sym3 ChassisInertia;   // about ChassisCentre, rover frame

    /// <summary>Links, wheels and motors are scaled by this (below 1 only when clamped).</summary>
    public readonly float PartScale;

    public readonly bool Clamped;

    private MassModel(float mass, Vector3 centre, Sym3 inertia, float scale, bool clamped)
    {
        ChassisMass = mass;
        ChassisCentre = centre;
        ChassisInertia = inertia;
        PartScale = scale;
        Clamped = clamped;
    }

    /// <summary>Own inertia of a wheel with its motor, rover frame at rest: polar about the axle, half of it across.</summary>
    public static Sym3 WheelInertia(in WheelMount w, Vector3 axle) =>
        Sym3.Axial(axle, w.Wheel.SpinInertia, 0.5f * w.Wheel.SpinInertia) + Sym3.Iso(RoverRig.PieceSpread * (w.Wheel.Mass + w.MotorMass));

    public static MassModel Split(RoverRig rig, float totalMass, in Matrix4x4 totalInertia)
    {
        float parts = 0;
        Vector3 moment = default;
        Sym3 inertia = default;
        foreach (var j in rig.Joints)
        {
            parts += j.Mass;
            moment += j.Mass * j.MassCentre;
            inertia += Sym3.PointMass(j.Mass, j.MassCentre) + Sym3.Iso(RoverRig.PieceSpread * j.Mass);
        }
        foreach (var w in rig.Wheels)
        {
            float m = w.Wheel.Mass + w.MotorMass;
            parts += m;
            moment += m * w.Hub;
            inertia += Sym3.PointMass(m, w.Hub) + WheelInertia(w, w.Axle);
        }

        bool clamped = false;
        float scale = 1;
        float chassis = totalMass - parts;
        if (chassis < RoverRig.MinSprungShare * totalMass)
        {
            chassis = RoverRig.MinSprungShare * totalMass;
            scale = parts > 0 ? (totalMass - chassis) / parts : 1;
            clamped = true;
        }
        moment *= scale;
        inertia *= scale;
        // The whole craft's centre is the origin, so the chassis balances the parts.
        Vector3 centre = -moment / chassis;
        Sym3 own = Sym3.FromMatrix(totalInertia) - inertia - Sym3.PointMass(chassis, centre);
        float floor = 1e-4f * Sym3.FromMatrix(totalInertia).Trace * chassis / totalMass;
        if (!own.IsFinite || !own.AllAbove(floor))
        {
            // The craft's inertia cannot hold the parts where they are: give the body its share of the whole.
            own = Sym3.FromMatrix(totalInertia) * (chassis / totalMass);
            if (!own.AllAbove(0)) own = Sym3.Iso(MathF.Max(1e-3f, own.Trace / 3));
            clamped = true;
        }
        return new MassModel(chassis, centre, own, scale, clamped);
    }
}
