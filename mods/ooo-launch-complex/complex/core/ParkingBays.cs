using System;
using System.Collections.Generic;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>One marked cart bay: its row, place in the row, centre and the heading a parked cart faces (radians).</summary>
public readonly record struct ParkingBay(string Row, int Index, SitePoint Centre, double Heading, bool StartsWithCart);

/// <summary>
/// The cart bays of <c>layout.json</c> <c>parking</c>, laid out as <c>art/complex/plan.py</c> draws them: a row starts at
/// <c>from</c>, its bays follow each other along <c>along</c>, each <c>bay[0]</c> wide and <c>bay[1]</c> deep toward
/// <c>heading</c>; the first <c>carts</c> of a row hold a cart at the start.
/// </summary>
public sealed class ParkingBays
{
    private readonly ParkingBay[] _bays;

    public ParkingBays(SiteLayout layout)
    {
        var parking = layout.Parking;
        var bays = new List<ParkingBay>();
        foreach (var row in parking.Rows)
        {
            double along = row.Along * Math.PI / 180, heading = row.Heading * Math.PI / 180;
            for (int i = 0; i < row.Bays; i++)
            {
                double offset = parking.BayWidth * (i + 0.5);
                var centre = new SitePoint(
                    row.From.X + Math.Cos(along) * offset + Math.Cos(heading) * parking.BayLength / 2,
                    row.From.Y + Math.Sin(along) * offset + Math.Sin(heading) * parking.BayLength / 2);
                bays.Add(new ParkingBay(row.Id, i, centre, heading, i < row.Carts));
            }
        }
        _bays = bays.ToArray();
    }

    public int Count => _bays.Length;

    public IReadOnlyList<ParkingBay> All => _bays;

    /// <summary>The bay whose centre is nearest to (x, y), or -1 when there are none.</summary>
    public int Nearest(double x, double y, out double distance)
    {
        int best = -1;
        double bestSquared = double.PositiveInfinity;
        for (int i = 0; i < _bays.Length; i++)
        {
            double dx = _bays[i].Centre.X - x, dy = _bays[i].Centre.Y - y, squared = dx * dx + dy * dy;
            if (squared < bestSquared)
            {
                bestSquared = squared;
                best = i;
            }
        }
        distance = Math.Sqrt(bestSquared);
        return best;
    }
}
