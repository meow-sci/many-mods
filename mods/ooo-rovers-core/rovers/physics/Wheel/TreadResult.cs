using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>What the soil does to one wheel at one instant (see <see cref="TreadContact"/>).</summary>
public struct TreadResult
{
    /// <summary>Total force of the soil on the wheel, N.</summary>
    public Vector3 Force;

    /// <summary>Torque of that force about the hub, N m.</summary>
    public Vector3 TorqueAtHub;

    /// <summary>Centre of pressure on the tread.</summary>
    public Vector3 Centre;

    /// <summary>Unit direction of the pressure resultant, away from the soil.</summary>
    public Vector3 Normal;

    /// <summary>Size of the pressure resultant, N.</summary>
    public float NormalForce;

    /// <summary>d NormalForce / d (hub moved against <see cref="Normal"/>), N/m.</summary>
    public float NormalStiffness;

    /// <summary>
    /// How the shear force grows with slip, (along the tread, along the axle): N per metre of slip. With
    /// <see cref="ShearDamping"/> an implicit step of length h sees d(shear force) / d(slip velocity) =
    /// -(ShearStiffness h + ShearDamping), the force opposing the slip.
    /// </summary>
    public System.Numerics.Vector2 ShearStiffness;

    /// <summary>Damping of the shear against slip velocity, N s/m, (along, across); fades with speed.</summary>
    public System.Numerics.Vector2 ShearDamping;

    /// <summary>Arc of the tread in contact, m.</summary>
    public float ContactLength;

    /// <summary>Mean pressure over the loaded tread, Pa.</summary>
    public float MeanPressure;

    /// <summary>Soil sinkage at the deepest element plus what the wheel has dug, m.</summary>
    public float Sinkage;

    /// <summary>(tread speed - hub speed) / the larger of them, positive when the tread drives the way it rolls.</summary>
    public float Slip;

    /// <summary>Signed tread and hub speeds along the tread, and contact slip along the axle, m/s.</summary>
    public float TreadSpeed, AlongSpeed, SideSlipSpeed;

    public bool Touching;
}
