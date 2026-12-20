using System.Numerics;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("OutOfOptions.Rovers.Physics.Tests")]

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// Where every part of the rover is at one moment, and how each moves with the unknowns
/// <c>y = [v, w, qd, s]</c> (docs/rovers/physics.md, "The vehicle as a small mechanism"). Positions are in the solver's
/// frame; the chassis reference point is at <see cref="Origin"/>. Made once per solver; nothing allocates afterwards.
/// </summary>
internal sealed class Kinematics
{
    public const int MaxColumns = RoverRig.MaxDepth + 1;   // joints above a body, and a wheel's spin

    private readonly RoverRig _rig;
    private readonly int _joints, _wheels, _bodies;

    // Joint frames: a rest point p is at FrameRot p + FrameShift.
    public readonly Quaternion[] FrameRot;
    public readonly Vector3[] FrameShift, Axis, Pivot;
    public readonly int[] JointUnknown;
    public readonly float[] JointFactor;

    // Wheels: hub, axle, the steering pivot as carried (S'), the upright's turn.
    public readonly Vector3[] Hub, Axle, SteerPoint;
    public readonly Quaternion[] UprightRot;

    // Bodies: 0 the chassis, 1 + j the link of joint j, 1 + joints + i wheel i (with its motor).
    public readonly float[] Mass;
    public readonly Vector3[] Centre;
    public readonly Sym3[] Inertia;
    public readonly int[] ColumnCount;
    public readonly int[] ColumnIndex;
    public readonly Vector3[] ColumnLinear, ColumnAngular;

    // Velocities (after ComputeVelocities): joint frames and bodies.
    public readonly Vector3[] FrameOmega, PivotVelocity, BodyVelocity, BodyOmega;

    public Quaternion Orientation;
    public Vector3 Origin;
    public float TotalMass;

    public Kinematics(RoverRig rig)
    {
        _rig = rig;
        _joints = rig.JointCount;
        _wheels = rig.WheelCount;
        _bodies = 1 + _joints + _wheels;
        FrameRot = new Quaternion[_joints];
        FrameShift = new Vector3[_joints];
        Axis = new Vector3[_joints];
        Pivot = new Vector3[_joints];
        JointUnknown = new int[_joints];
        JointFactor = new float[_joints];
        for (int j = 0; j < _joints; j++)
        {
            var spec = rig.Joints[j];
            JointUnknown[j] = spec.Coord >= 0 ? rig.CoordUnknown[spec.Coord] : -1;
            JointFactor[j] = spec.Factor;
        }
        Hub = new Vector3[_wheels];
        Axle = new Vector3[_wheels];
        SteerPoint = new Vector3[_wheels];
        UprightRot = new Quaternion[_wheels];
        Mass = new float[_bodies];
        Centre = new Vector3[_bodies];
        Inertia = new Sym3[_bodies];
        ColumnCount = new int[_bodies];
        ColumnIndex = new int[_bodies * MaxColumns];
        ColumnLinear = new Vector3[_bodies * MaxColumns];
        ColumnAngular = new Vector3[_bodies * MaxColumns];
        FrameOmega = new Vector3[_joints];
        PivotVelocity = new Vector3[_joints];
        BodyVelocity = new Vector3[_bodies];
        BodyOmega = new Vector3[_bodies];
    }

    public int WheelBody(int wheel) => 1 + _joints + wheel;
    public int BodyCount => _bodies;

    /// <summary>Places every frame, wheel and body for the coordinates, steering angles and chassis pose given.</summary>
    public void Update(in MassModel masses, ReadOnlySpan<float> q, ReadOnlySpan<float> steer, Quaternion orientation, Vector3 origin)
    {
        Orientation = orientation;
        Origin = origin;
        var joints = _rig.Joints;
        for (int j = 0; j < _joints; j++)
        {
            var spec = joints[j];
            int parent = spec.Parent;
            Quaternion parentRot = parent >= 0 ? FrameRot[parent] : orientation;
            Vector3 parentShift = parent >= 0 ? FrameShift[parent] : origin;
            float angle = spec.Coord >= 0 && JointUnknown[j] >= 0 ? spec.Factor * q[spec.Coord] : 0;
            var turn = Quaternion.CreateFromAxisAngle(spec.Axis, angle);
            FrameRot[j] = parentRot * turn;
            Pivot[j] = Vector3.Transform(spec.Pivot, parentRot) + parentShift;
            Axis[j] = Vector3.Transform(spec.Axis, parentRot);
            FrameShift[j] = Pivot[j] - Vector3.Transform(spec.Pivot, FrameRot[j]);
        }

        float scale = masses.PartScale;
        float total = masses.ChassisMass;
        Mass[0] = masses.ChassisMass;
        Centre[0] = Vector3.Transform(masses.ChassisCentre, orientation) + origin;
        Inertia[0] = masses.ChassisInertia.Rotate(orientation);
        ColumnCount[0] = 0;

        for (int j = 0; j < _joints; j++)
        {
            var spec = joints[j];
            int b = 1 + j;
            Mass[b] = spec.Mass * scale;
            total += Mass[b];
            Centre[b] = Vector3.Transform(spec.MassCentre, FrameRot[j]) + FrameShift[j];
            Inertia[b] = Sym3.Iso(RoverRig.PieceSpread * Mass[b]);
            int n = 0;
            AddChainColumns(b, j, Centre[b], -1, default, ref n);
            ColumnCount[b] = n;
        }

        var wheels = _rig.Wheels;
        for (int i = 0; i < _wheels; i++)
        {
            var w = wheels[i];
            int j = w.Joint;
            Quaternion mountRot = j >= 0 ? FrameRot[j] : orientation;
            Vector3 mountShift = j >= 0 ? FrameShift[j] : origin;
            Quaternion upright = w.KeepsCamber && j >= 0
                ? (joints[j].Parent >= 0 ? FrameRot[joints[j].Parent] : orientation)
                : mountRot;
            Vector3 steerPoint = Vector3.Transform(w.SteerPivot, mountRot) + mountShift;
            var steerTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, steer[i]);
            Quaternion turned = upright * steerTurn;
            UprightRot[i] = upright;
            SteerPoint[i] = steerPoint;
            Hub[i] = steerPoint + Vector3.Transform(w.Hub - w.SteerPivot, turned);
            Axle[i] = Vector3.Transform(w.Axle, turned);

            int b = WheelBody(i);
            float m = (w.Wheel.Mass + w.MotorMass) * scale;
            Mass[b] = m;
            total += m;
            Centre[b] = Hub[i];
            Inertia[b] = MassModel.WheelInertia(w, Axle[i]) * scale;
            int n = 0;
            if (j >= 0) AddChainColumns(b, j, Hub[i], w.KeepsCamber ? j : -1, steerPoint, ref n);
            int at = b * MaxColumns + n;
            ColumnIndex[at] = 6 + _rig.FreeCoords + i;
            ColumnLinear[at] = default;
            ColumnAngular[at] = Axle[i];
            ColumnCount[b] = n + 1;
        }
        TotalMass = total;
    }

    /// <summary>
    /// Columns of a body carried by joint <paramref name="joint"/>: each joint above it moves its centre by
    /// a x (c - P) and turns it about a. A wheel that keeps its camber is only carried by its own joint
    /// <paramref name="translateOnly"/>: that one moves it as it moves the steering pivot, without turning it.
    /// </summary>
    private void AddChainColumns(int body, int joint, Vector3 centre, int translateOnly, Vector3 steerPoint, ref int n)
    {
        int length = _rig.ChainLength[joint];
        for (int d = 0; d < length; d++)
        {
            int k = _rig.Chain[joint * RoverRig.MaxDepth + d];
            int unknown = JointUnknown[k];
            if (unknown < 0) continue;
            float f = JointFactor[k];
            Vector3 a = f * Axis[k];
            Vector3 lin, ang;
            if (k == translateOnly)
            {
                lin = Vector3.Cross(a, steerPoint - Pivot[k]);
                ang = default;
            }
            else
            {
                lin = Vector3.Cross(a, centre - Pivot[k]);
                ang = a;
            }
            int base0 = body * MaxColumns;
            int found = -1;
            for (int c = 0; c < n; c++) if (ColumnIndex[base0 + c] == unknown) found = c;
            if (found >= 0)
            {
                ColumnLinear[base0 + found] += lin;
                ColumnAngular[base0 + found] += ang;
                continue;
            }
            ColumnIndex[base0 + n] = unknown;
            ColumnLinear[base0 + n] = lin;
            ColumnAngular[base0 + n] = ang;
            n++;
        }
    }

    /// <summary>The mass matrix M (n x n, row-major): sum over bodies of J^T diag(m, I) J, plus the coordinates' armature.</summary>
    public void BuildMass(Span<double> m, int n)
    {
        m.Slice(0, n * n).Clear();
        double total = 0;
        Vector3 moment = default;
        Sym3 spin = default;
        for (int b = 0; b < _bodies; b++)
        {
            float mass = Mass[b];
            if (!(mass > 0) && ColumnCount[b] == 0) continue;
            Vector3 r = Centre[b] - Origin;
            Sym3 inertia = Inertia[b];
            total += mass;
            moment += mass * r;
            spin += inertia + Sym3.PointMass(mass, r);
            int count = ColumnCount[b], base0 = b * MaxColumns;
            for (int c = 0; c < count; c++)
            {
                int ia = ColumnIndex[base0 + c];
                Vector3 la = ColumnLinear[base0 + c], aa = ColumnAngular[base0 + c];
                Vector3 vRow = mass * la;
                Vector3 wRow = Vector3.Cross(r, vRow) + inertia.Mul(aa);
                AddSym(m, n, 0, ia, vRow.X);
                AddSym(m, n, 1, ia, vRow.Y);
                AddSym(m, n, 2, ia, vRow.Z);
                AddSym(m, n, 3, ia, wRow.X);
                AddSym(m, n, 4, ia, wRow.Y);
                AddSym(m, n, 5, ia, wRow.Z);
                Vector3 ia3 = inertia.Mul(aa);
                for (int e = c; e < count; e++)
                {
                    int ib = ColumnIndex[base0 + e];
                    double value = mass * Vector3.Dot(la, ColumnLinear[base0 + e]) + Vector3.Dot(ia3, ColumnAngular[base0 + e]);
                    if (ia == ib) m[ia * n + ia] += value;
                    else
                    {
                        m[ia * n + ib] += value;
                        m[ib * n + ia] += value;
                    }
                }
            }
        }
        m[0] = m[n + 1] = m[2 * n + 2] = total;
        // v against w: column w_l moves the centre of mass by e_l x moment.
        SetSym(m, n, 0, 4, moment.Z);
        SetSym(m, n, 0, 5, -moment.Y);
        SetSym(m, n, 1, 3, -moment.Z);
        SetSym(m, n, 1, 5, moment.X);
        SetSym(m, n, 2, 3, moment.Y);
        SetSym(m, n, 2, 4, -moment.X);
        m[3 * n + 3] = spin.XX;
        m[4 * n + 4] = spin.YY;
        m[5 * n + 5] = spin.ZZ;
        SetSym(m, n, 3, 4, spin.XY);
        SetSym(m, n, 3, 5, spin.XZ);
        SetSym(m, n, 4, 5, spin.YZ);
        for (int u = 6; u < 6 + _rig.FreeCoords; u++) m[u * n + u] += RoverRig.Armature;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddSym(Span<double> m, int n, int row, int col, double value)
    {
        m[row * n + col] += value;
        m[col * n + row] += value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SetSym(Span<double> m, int n, int row, int col, double value)
    {
        m[row * n + col] = value;
        m[col * n + row] = value;
    }

    /// <summary>
    /// A row g of a wheel's point Jacobian: g y = d . (velocity of the wheel's point p) + e . (its angular velocity).
    /// Used both for stiffness rows and, with d = force and e = torque, for generalised forces. Returns the entries.
    /// </summary>
    public int WheelRow(int wheel, Vector3 point, Vector3 d, Vector3 e, Span<int> index, Span<float> value)
    {
        Vector3 rel = point - Origin;
        Vector3 wRow = Vector3.Cross(rel, d) + e;
        index[0] = 0; value[0] = d.X;
        index[1] = 1; value[1] = d.Y;
        index[2] = 2; value[2] = d.Z;
        index[3] = 3; value[3] = wRow.X;
        index[4] = 4; value[4] = wRow.Y;
        index[5] = 5; value[5] = wRow.Z;
        int b = WheelBody(wheel), base0 = b * MaxColumns, count = ColumnCount[b];
        Vector3 armCross = Vector3.Cross(point - Hub[wheel], d) + e;
        for (int c = 0; c < count; c++)
        {
            index[6 + c] = ColumnIndex[base0 + c];
            value[6 + c] = Vector3.Dot(d, ColumnLinear[base0 + c]) + Vector3.Dot(ColumnAngular[base0 + c], armCross);
        }
        return 6 + count;
    }

    /// <summary>Velocities of every joint frame and body for the unknowns y.</summary>
    public void ComputeVelocities(ReadOnlySpan<double> y)
    {
        var v = new Vector3((float)y[0], (float)y[1], (float)y[2]);
        var w = new Vector3((float)y[3], (float)y[4], (float)y[5]);
        BodyVelocity[0] = v + Vector3.Cross(w, Centre[0] - Origin);
        BodyOmega[0] = w;
        var joints = _rig.Joints;
        for (int j = 0; j < _joints; j++)
        {
            int parent = joints[j].Parent;
            Vector3 parentOmega = parent >= 0 ? FrameOmega[parent] : w;
            PivotVelocity[j] = parent >= 0
                ? PivotVelocity[parent] + Vector3.Cross(FrameOmega[parent], Pivot[j] - Pivot[parent])
                : v + Vector3.Cross(w, Pivot[j] - Origin);
            float rate = JointUnknown[j] >= 0 ? (float)y[JointUnknown[j]] : 0;
            FrameOmega[j] = parentOmega + (JointFactor[j] * rate) * Axis[j];
            BodyVelocity[1 + j] = PivotVelocity[j] + Vector3.Cross(FrameOmega[j], Centre[1 + j] - Pivot[j]);
            BodyOmega[1 + j] = FrameOmega[j];
        }
        var wheels = _rig.Wheels;
        for (int i = 0; i < _wheels; i++)
        {
            int b = WheelBody(i);
            UprightMotion(i, v, w, out Vector3 hubVelocity, out Vector3 uprightOmega);
            BodyVelocity[b] = hubVelocity;
            BodyOmega[b] = uprightOmega + (float)y[6 + _rig.FreeCoords + i] * Axle[i];
        }
    }

    /// <summary>Velocity of a wheel's hub and angular velocity of its upright (without the spin).</summary>
    private void UprightMotion(int i, Vector3 v, Vector3 w, out Vector3 hubVelocity, out Vector3 uprightOmega)
    {
        var mount = _rig.Wheels[i];
        int j = mount.Joint;
        if (j < 0)
        {
            hubVelocity = v + Vector3.Cross(w, Hub[i] - Origin);
            uprightOmega = w;
            return;
        }
        if (mount.KeepsCamber)
        {
            int parent = _rig.Joints[j].Parent;
            uprightOmega = parent >= 0 ? FrameOmega[parent] : w;
            Vector3 steerVelocity = PivotVelocity[j] + Vector3.Cross(FrameOmega[j], SteerPoint[i] - Pivot[j]);
            hubVelocity = steerVelocity + Vector3.Cross(uprightOmega, Hub[i] - SteerPoint[i]);
            return;
        }
        uprightOmega = FrameOmega[j];
        hubVelocity = PivotVelocity[j] + Vector3.Cross(FrameOmega[j], Hub[i] - Pivot[j]);
    }

    /// <summary>
    /// The Lagrangian's dT/dq at fixed velocities, added to the coordinate rows of <paramref name="force"/>: the
    /// centrifugal and gyroscopic pull on the hinges. For a hinge k carrying a rigid subtree it is
    /// f (Omega x a) . L_P - f a . (V_P x P), Omega and V_P the motion of k's parent frame at its pivot. Needs
    /// <see cref="ComputeVelocities"/> first.
    /// </summary>
    public void AddHingeBias(Span<double> force)
    {
        var joints = _rig.Joints;
        for (int b = 1; b < _bodies; b++)
        {
            int joint, wheel = -1;
            if (b <= _joints) joint = b - 1;
            else
            {
                wheel = b - 1 - _joints;
                joint = _rig.Wheels[wheel].Joint;
            }
            if (joint < 0) continue;
            float m = Mass[b];
            Vector3 vb = BodyVelocity[b], r = Centre[b];
            Vector3 h = Inertia[b].Mul(BodyOmega[b]);
            Vector3 p = m * vb;
            int length = _rig.ChainLength[joint];
            for (int d = 0; d < length; d++)
            {
                int k = _rig.Chain[joint * RoverRig.MaxDepth + d];
                int unknown = JointUnknown[k];
                if (unknown < 0) continue;
                int parent = joints[k].Parent;
                Vector3 omega = parent >= 0 ? FrameOmega[parent] : BodyOmega[0];
                Vector3 a = Axis[k], vp = PivotVelocity[k], pk = Pivot[k];
                Vector3 oa = Vector3.Cross(omega, a);
                float value;
                if (wheel >= 0 && k == joint && _rig.Wheels[wheel].KeepsCamber)
                {
                    Vector3 s = SteerPoint[wheel];
                    value = -Vector3.Dot(a, Vector3.Cross(vp, p)) - Vector3.Dot(p, Vector3.Cross(a, Vector3.Cross(omega, r - s)))
                        + Vector3.Dot(oa, Vector3.Cross(s - pk, p));
                }
                else
                {
                    value = -Vector3.Dot(a, Vector3.Cross(vp, p)) + Vector3.Dot(oa, Vector3.Cross(r - pk, p) + h);
                }
                force[unknown] += JointFactor[k] * value;
            }
        }
    }

    /// <summary>Kinetic energy for the velocities last computed.</summary>
    public double KineticEnergy()
    {
        double sum = 0;
        for (int b = 0; b < _bodies; b++)
            sum += 0.5 * Mass[b] * BodyVelocity[b].LengthSquared() + 0.5 * Vector3.Dot(BodyOmega[b], Inertia[b].Mul(BodyOmega[b]));
        return sum;
    }

    /// <summary>Linear momentum and angular momentum about <paramref name="about"/> for the velocities last computed.</summary>
    public void Momentum(Vector3 about, out Vector3 linear, out Vector3 angular)
    {
        linear = angular = default;
        for (int b = 0; b < _bodies; b++)
        {
            Vector3 p = Mass[b] * BodyVelocity[b];
            linear += p;
            angular += Vector3.Cross(Centre[b] - about, p) + Inertia[b].Mul(BodyOmega[b]);
        }
    }

    /// <summary>Centre of mass of all bodies.</summary>
    public Vector3 CentreOfMass()
    {
        Vector3 sum = default;
        float total = 0;
        for (int b = 0; b < _bodies; b++)
        {
            sum += Mass[b] * Centre[b];
            total += Mass[b];
        }
        return sum / total;
    }
}
