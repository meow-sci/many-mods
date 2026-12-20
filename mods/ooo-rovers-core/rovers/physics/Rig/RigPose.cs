using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// Where the rig's moving pieces are for given joint coordinates and steering angles, as rigid moves of the built
/// (rest) shape, in the rover frame about the reference point (docs/rovers/integration.md, "Looks"). The same
/// kinematics the solver steps with, so posed parts sit where the physics has them. Made once per rig; nothing
/// allocates afterwards. Main thread (posing) or tests.
/// </summary>
public sealed class RigPose
{
    private readonly RoverRig _rig;
    private readonly Kinematics _kin;
    private readonly MassModel _masses;
    private readonly Quaternion[] _wheelRot;
    private readonly Vector3[] _wheelShift;

    public RigPose(RoverRig rig)
    {
        _rig = rig;
        _kin = new Kinematics(rig);
        _masses = MassModel.Split(rig, rig.TotalMass, rig.TotalInertia);
        _wheelRot = new Quaternion[rig.WheelCount];
        _wheelShift = new Vector3[rig.WheelCount];
        Update([], []);
    }

    /// <summary>Places every piece for coordinates <paramref name="q"/> (per rig coordinate) and steering angles (per wheel); missing values count as 0.</summary>
    public void Update(ReadOnlySpan<float> q, ReadOnlySpan<float> steer)
    {
        Span<float> qq = stackalloc float[Math.Max(_rig.CoordCount, 1)];
        Span<float> ss = stackalloc float[Math.Max(_rig.WheelCount, 1)];
        qq.Clear();
        ss.Clear();
        q[..Math.Min(q.Length, _rig.CoordCount)].CopyTo(qq);
        steer[..Math.Min(steer.Length, _rig.WheelCount)].CopyTo(ss);
        _kin.Update(_masses, qq, ss, Quaternion.Identity, Vector3.Zero);
        var wheels = _rig.Wheels;
        for (int i = 0; i < wheels.Length; i++)
        {
            Quaternion turned = _kin.UprightRot[i] * Quaternion.CreateFromAxisAngle(Vector3.UnitX, ss[i]);
            _wheelRot[i] = turned;
            _wheelShift[i] = _kin.SteerPoint[i] - Vector3.Transform(wheels[i].SteerPivot, turned);
        }
    }

    /// <summary>Joint <paramref name="j"/>'s link: a rest point p (rover frame) is now at Rotation p + Shift.</summary>
    public Quaternion JointRotation(int j) => _kin.FrameRot[j];

    public Vector3 JointShift(int j) => _kin.FrameShift[j];

    /// <summary>What carries wheel <paramref name="i"/> (its upright, motor and wheel, without spin): rest p is at Rotation p + Shift.</summary>
    public Quaternion WheelRotation(int i) => _wheelRot[i];

    public Vector3 WheelShift(int i) => _wheelShift[i];

    /// <summary>The hub of wheel <paramref name="i"/> as the solver places it.</summary>
    public Vector3 Hub(int i) => _kin.Hub[i];

    /// <summary>Joint <paramref name="j"/>'s axis at rest, rover frame.</summary>
    public Vector3 JointAxis(int j) => _rig.Joints[j].Axis;
}
