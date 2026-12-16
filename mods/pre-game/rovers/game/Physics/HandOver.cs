using System.Numerics;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The arithmetic between the game's body and the solver (docs/rovers/integration.md, "One step" 1, 2 and 6), kept free
/// of game types so it is checked headless. Allocation free.
/// </summary>
internal static class HandOver
{
    /// <summary>The rover frame into the physics frame: the rover frame into the vehicle's (<paramref name="frame"/>), then the body's pose.</summary>
    public static Quaternion RoverToPhysics(Quaternion bodyOrientation, Quaternion frame) =>
        Quaternion.Normalize(Quaternion.Concatenate(frame, bodyOrientation));

    /// <summary>A symmetric 3 x 3 in a 4 x 4 (the rest identity), as the rig builder takes inertia.</summary>
    public static Matrix4x4 Symmetric(float xx, float yx, float yy, float zx, float zy, float zz) =>
        new(xx, yx, zx, 0, yx, yy, zy, 0, zx, zy, zz, 0, 0, 0, 0, 1);

    /// <summary>Inertia from the inverse the body carries; false when it has none (a kinematic body).</summary>
    public static bool InertiaFromInverse(in Matrix4x4 inverse, out Matrix4x4 inertia)
    {
        if (!Matrix4x4.Invert(inverse, out inertia)) return false;
        inertia.M14 = inertia.M24 = inertia.M34 = inertia.M41 = inertia.M42 = inertia.M43 = 0;
        inertia.M44 = 1;
        return float.IsFinite(inertia.M11 + inertia.M22 + inertia.M33 + inertia.M12 + inertia.M13 + inertia.M23);
    }

    /// <summary>Inertia in the vehicle's axes turned into the rover frame's, as <c>RigBuilder</c> turns it: T I T^T.</summary>
    public static Matrix4x4 ToRoverAxes(in Matrix4x4 inertiaVehicle, Quaternion frame)
    {
        var turn = Matrix4x4.CreateFromQuaternion(frame);
        var inertia = turn * inertiaVehicle * Matrix4x4.Transpose(turn);
        inertia.M14 = inertia.M24 = inertia.M34 = inertia.M41 = inertia.M42 = inertia.M43 = 0;
        inertia.M44 = 1;
        return inertia;
    }

    /// <summary>
    /// What the game's velocity callback adds per second, as <c>PoseIntegratorCallbacks.IntegrateVelocity</c> builds it:
    /// the body force over the mass and the field acceleration, and the body torque through the inverse inertia, both
    /// turned into the physics frame.
    /// </summary>
    public static void Accelerations(Vector3 forceBody, Vector3 torqueBody, Vector3 accelerationPhys, float inverseMass,
        in Matrix4x4 inverseInertiaBody, Quaternion bodyToPhys, out Vector3 linear, out Vector3 angular)
    {
        linear = Vector3.Transform(forceBody * inverseMass, bodyToPhys) + accelerationPhys;
        angular = Vector3.Transform(Vector3.Transform(torqueBody, inverseInertiaBody), bodyToPhys);
    }

    /// <summary>An angular impulse given about <paramref name="point"/>, moved to act about <paramref name="centre"/>.</summary>
    public static Vector3 AboutCentre(Vector3 angularAboutPoint, Vector3 point, Vector3 centre, Vector3 impulse) =>
        angularAboutPoint + Vector3.Cross(point - centre, impulse);

    /// <summary>
    /// The kinetic energy a rover hitting a fixed boulder reports, as <c>ConstraintSim.ComputeImpactKineticEnergy</c>
    /// reckons it for a vehicle: half the craft's mass times the square of the closing speed of the contact point along
    /// the normal. The normal is taken from the impulse the rover gave the boulder. False when nothing closed in.
    /// </summary>
    public static bool HitEnergy(Vector3 impulseOnObstacle, Vector3 contactOffset, Vector3 velocity, Vector3 angularVelocity, float mass,
        out float energy, out Vector3 separationVelocity)
    {
        energy = 0;
        separationVelocity = default;
        float length = impulseOnObstacle.Length();
        if (!(length > 0) || !(mass > 0)) return false;
        Vector3 into = impulseOnObstacle / length;
        Vector3 pointVelocity = velocity + Vector3.Cross(angularVelocity, contactOffset);
        float closing = Vector3.Dot(pointVelocity, into);
        if (!(closing > 0)) return false;
        energy = 0.5f * mass * closing * closing;
        separationVelocity = into * closing;
        return float.IsFinite(energy);
    }

    /// <summary>
    /// Which old wheel and coordinate each of a new rig's continues (docs/rovers/physics.md, "Hand-over (parts lost)"), for
    /// <c>RoverSolver.TakeOver</c>: a wheel by its wheel part, a coordinate by the first of its joints, that is by the joint's
    /// suspension part and its place among that part's joints. Parts are known by the game's instance id
    /// (<paramref name="oldIds"/>, <paramref name="nextIds"/>, per index of the scan), so a part lost in between leaves -1.
    /// </summary>
    public static void Map(RigLayout old, RoverRig oldRig, ReadOnlySpan<uint> oldIds, RigLayout next, RoverRig nextRig,
        ReadOnlySpan<uint> nextIds, Span<int> wheelFrom, Span<int> coordFrom)
    {
        for (int i = 0; i < wheelFrom.Length; i++)
        {
            wheelFrom[i] = -1;
            if (i >= next.WheelParts.Length) continue;
            uint id = nextIds[next.WheelParts[i]];
            for (int o = 0; o < old.WheelParts.Length && o < oldRig.WheelCount; o++)
                if (oldIds[old.WheelParts[o]] == id) { wheelFrom[i] = o; break; }
        }
        for (int c = 0; c < coordFrom.Length; c++)
        {
            coordFrom[c] = -1;
            for (int j = 0; j < nextRig.JointCount && j < next.JointParts.Length; j++)
            {
                if (nextRig.Joints[j].Coord != c) continue;
                uint part = nextIds[next.JointParts[j]];
                int place = PlaceInPart(next.JointParts, j);
                for (int o = 0; o < oldRig.JointCount && o < old.JointParts.Length; o++)
                    if (oldIds[old.JointParts[o]] == part && PlaceInPart(old.JointParts, o) == place)
                    {
                        coordFrom[c] = oldRig.Joints[o].Coord;
                        break;
                    }
                break;
            }
        }
    }

    private static int PlaceInPart(int[] jointParts, int j)
    {
        int place = 0;
        for (int k = 0; k < j; k++)
            if (jointParts[k] == jointParts[j]) place++;
        return place;
    }
}
