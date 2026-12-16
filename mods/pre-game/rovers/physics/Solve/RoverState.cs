using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>Grip of one wheel on one rock contact: the tangential force it holds, kept like the soil's shear.</summary>
public struct GripState
{
    /// <summary>The obstacle's id.</summary>
    public int Id;

    /// <summary>Where the contact was, in the obstacle's own axes about its position, m: the next step's nearest contact takes it on.</summary>
    public Vector3 LocalPoint;

    /// <summary>Tangential force the rock holds against the wheel's slip, N, in the solver's frame.</summary>
    public Vector3 Held;

    /// <summary>Its elastic stiffness, N/m, which follows the normal force.</summary>
    public float Stiffness;

    public bool Used;
}

/// <summary>
/// What a rover remembers between steps (docs/rovers/physics.md, "State that persists"): suspension coordinates and
/// rates, wheel spin and angle, steering angles, the soil's shear states, grip on rocks, brakes and the rut field.
/// </summary>
public sealed class RoverState
{
    public const int GripSlots = 8;   // a wheel where four floor tiles meet can touch eight pieces

    public readonly float[] Q, Qd;
    public readonly float[] Spin, SpinAngle, Steer;
    public readonly ShearState[] Shear;
    public readonly GripState[] Grip;

    /// <summary>Each wheel's contact search memory (where to start looking); cleared, never copied, on a failed step.</summary>
    public readonly WheelContactMemory[] Contact;

    /// <summary>Wheel angle the brake holds to, rad; it slips along when the torque passes the brake's limit.</summary>
    public readonly float[] BrakeAnchor;

    public readonly RutField Ruts = new();

    /// <summary>Steps in a row that gave non-finite numbers and were undone.</summary>
    public int FailedInRow;

    private readonly RoverRig _rig;

    public RoverState(RoverRig rig)
    {
        _rig = rig;
        Q = new float[rig.CoordCount];
        Qd = new float[rig.CoordCount];
        Spin = new float[rig.WheelCount];
        SpinAngle = new float[rig.WheelCount];
        Steer = new float[rig.WheelCount];
        Shear = new ShearState[rig.WheelCount];
        Grip = new GripState[rig.WheelCount * GripSlots];
        Contact = new WheelContactMemory[rig.WheelCount];
        for (int i = 0; i < Contact.Length; i++) Contact[i] = new WheelContactMemory();
        BrakeAnchor = new float[rig.WheelCount];
        Reset();
    }

    /// <summary>Back to the drawn pose (inside the limits), at rest, on unpressed soil.</summary>
    public void Reset()
    {
        var coords = _rig.Coords;
        for (int c = 0; c < Q.Length; c++) Q[c] = coords[c].Locked ? 0 : Math.Clamp(0, coords[c].Min, coords[c].Max);
        Array.Clear(Qd);
        Array.Clear(Spin);
        Array.Clear(SpinAngle);
        Array.Clear(Steer);
        Array.Clear(Shear);
        Array.Clear(Grip);
        Array.Clear(BrakeAnchor);
        Ruts.Clear();
        foreach (var memory in Contact) memory.Clear();
        FailedInRow = 0;
    }

    /// <summary>Copies everything but the rut field (which only ever records finite depths).</summary>
    internal void CopyTo(RoverState other)
    {
        Q.CopyTo(other.Q, 0);
        Qd.CopyTo(other.Qd, 0);
        Spin.CopyTo(other.Spin, 0);
        SpinAngle.CopyTo(other.SpinAngle, 0);
        Steer.CopyTo(other.Steer, 0);
        Shear.CopyTo(other.Shear, 0);
        Grip.CopyTo(other.Grip, 0);
        BrakeAnchor.CopyTo(other.BrakeAnchor, 0);
        other.FailedInRow = FailedInRow;
    }
}
