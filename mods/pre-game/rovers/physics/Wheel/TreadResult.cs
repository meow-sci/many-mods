using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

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

    /// <summary>Secant G of the tread's shear force against its shear state, N/m: F_shear = -G B.</summary>
    public float ShearStiffness;

    /// <summary>Arc of the tread in contact, m.</summary>
    public float ContactLength;

    /// <summary>Mean pressure over the loaded tread, Pa.</summary>
    public float MeanPressure;

    /// <summary>Soil sinkage at the deepest element plus what the wheel has dug, m.</summary>
    public float Sinkage;

    /// <summary>(tread speed - hub speed) / the larger of them, positive when the tread drives the way it rolls.</summary>
    public float Slip;

    public bool Touching;
}
