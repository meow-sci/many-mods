using System.Numerics;

namespace SkyFawkes.Gpu;

/// <summary>
/// How the gas of a craft that turned goes from its old box to its new one. The steps a frame can afford carry the gas
/// a cell or two, and the end of a spinning booster moves nearly as fast: left to the solver, the hot layer stays
/// behind while the hull turns out of it. In flight the gas passes the craft in a thousandth of a second, and the layer
/// lies on the hull at every moment. So the gas next to the hull is turned along with it, the gas further out stays with
/// the airflow, and the solver only has to work out the difference.
/// <para>Both boxes are aligned with the airflow of their moment, so what stays with the airflow keeps its cell, apart
/// from a change of the cells' size; what stays with the hull is turned about the craft's middle by <see cref="Turn"/>.</para>
/// </summary>
/// <param name="Turn">Vector part of the unit quaternion that takes directions in the new box's axes to those the same
/// piece of the craft had in the old box's.</param>
/// <param name="Scale">New cell size over the old.</param>
/// <param name="MiddleFrom">The craft's middle in the old box, in cells from its upstream end; across it is the box's own.</param>
/// <param name="MiddleTo">The same in the new box.</param>
public readonly record struct GasTurn(Vector3 Turn, float Scale, float MiddleFrom, float MiddleTo)
{
    /// <summary>A box is turned once a corner of the craft has moved this many cells through it. Less is less than the
    /// solid cells resolve, and every turn softens the gas a little.</summary>
    public const float LeastShift = 0.25f;

    public static GasTurn Between(in GasPlacement from, in GasPlacement to, Vector3 middle)
    {
        // M = from's axes transposed times to's; for a turn by t about n: M - transpose(M) holds 2 sin(t) n, its trace is 1 + 2 cos(t).
        Vector3 x = Seen(in from, to.AxisX), y = Seen(in from, to.AxisY), z = Seen(in from, to.Flow);
        var sine = new Vector3(y.Z - z.Y, z.X - x.Z, x.Y - y.X) * 0.5f;
        float trace = MathF.Max(x.X + y.Y + z.Z, -0.99f);
        return new GasTurn(sine / MathF.Sqrt(1f + trace), to.CellSize / from.CellSize, from.ToCells(middle).Z, to.ToCells(middle).Z);
    }

    /// <summary>The farthest a corner of the craft's box moved through the cells, in cells.</summary>
    public static float Shift(in GasPlacement from, in GasPlacement to, Vector3 middle, Vector3 half)
    {
        float most = 0f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = middle + half * new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1);
            most = MathF.Max(most, Vector3.DistanceSquared(from.ToCells(corner), to.ToCells(corner)));
        }

        return MathF.Sqrt(most);
    }

    /// <summary>Where the gas of a place in the new box (cells) lay in the old one. Sync with GasTurn.comp.</summary>
    /// <param name="share">1 for gas that turns with the hull, 0 for gas that stays with the airflow.</param>
    public Vector3 From(Vector3 to, int cells, float share)
    {
        Vector3 middle = new(0.5f * cells, 0.5f * cells, 0f);
        return middle + new Vector3(0f, 0f, MiddleFrom) + Scale * Rotate(to - middle - new Vector3(0f, 0f, MiddleTo), share);
    }

    public Vector3 Rotate(Vector3 v, float share)
    {
        Vector3 q = Turn * share;
        float w = MathF.Sqrt(MathF.Max(1f - q.LengthSquared(), 0f));
        return v + 2f * Vector3.Cross(q, Vector3.Cross(q, v) + w * v);
    }

    private static Vector3 Seen(in GasPlacement box, Vector3 direction) =>
        new(Vector3.Dot(direction, box.AxisX), Vector3.Dot(direction, box.AxisY), Vector3.Dot(direction, box.Flow));
}
