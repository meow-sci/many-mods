using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

public enum SuspensionKind : byte { Corner, RockerBogie }

/// <summary>
/// A suspension part as rover-parts.json gives it (docs/rovers/parts.md, "Suspensions"): positions and axes in the part's
/// own axes (+X up, +Y outboard, +Z forward; a left-hand part's are written out mirrored), SI units, radians. Fields
/// of the other kind are zero.
/// </summary>
public sealed record SuspensionSpec(string Id, SuspensionKind Kind)
{
    // Both kinds.
    public Vector3 Pivot { get; init; }
    public Vector3 PivotAxis { get; init; }
    public float SteerMax { get; init; }
    public float SteerRate { get; init; }

    // Corner: one virtual arm about PivotAxis through Pivot; the upright steers about X through SteerPivot.
    public Vector3 Hub { get; init; }
    public string HubConnector { get; init; } = "";
    public Vector3 SteerPivot { get; init; }
    public float TravelUp { get; init; }
    public float TravelDown { get; init; }
    public float WheelRateMin { get; init; }
    public float WheelRateMax { get; init; }
    public float DampingBump { get; init; }
    public float DampingRebound { get; init; }
    public float MassMoving { get; init; }
    public Vector3 MassCentreMoving { get; init; }

    /// <summary>For looks only: where the tie rod meets the upright, at rest; NaN when not given (the rod then stays put).</summary>
    public Vector3 TieOuter { get; init; } = new(float.NaN);

    // Rocker-bogie: a rocker on Pivot carrying the front wheel and the bogie, the bogie the middle and rear ones.
    public string Size { get; init; } = "";
    public bool Left { get; init; }
    public Vector3 BogiePivot { get; init; }
    public Vector3 HubFront { get; init; }
    public Vector3 HubMiddle { get; init; }
    public Vector3 HubRear { get; init; }
    public Vector3 SteerPivotFront { get; init; }
    public Vector3 SteerPivotRear { get; init; }
    public float RockerLimit { get; init; }
    public float BogieLimit { get; init; }
    public float MassRocker { get; init; }
    public float MassBogie { get; init; }
    public Vector3 MassCentreRocker { get; init; }
    public Vector3 MassCentreBogie { get; init; }
    public float Wheelbase { get; init; }
}
