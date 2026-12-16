using System.Runtime.CompilerServices;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// Pressure under one tread element against its overlap with the undisturbed ground, for one wheel on one soil.
/// The overlap d is shared by soil sinkage z and tread give t, with Bekker pressure in the soil equal to the
/// carcass pressure (docs/rovers/physics.md, "Pressure against depth"). Built once, immutable, thread safe.
/// </summary>
public sealed class PressureTable
{
    private const int Count = 64;

    // One cubic per interval, as Hermite through exact values and slopes, kept as polynomial coefficients in
    // t = (d - Start) * InvLength so a lookup is a square root, one load and two Horner sums.
    private readonly struct Segment(float start, float invLength, float c0, float c1, float c2, float c3)
    {
        public readonly float Start = start, InvLength = invLength, C0 = c0, C1 = c1, C2 = c2, C3 = c3;
    }

    private readonly Segment[] _segments = new Segment[Count - 1];
    private readonly float _endPressure, _endSlope;
    private readonly float _maxOverlap, _invMaxOverlap;
    private readonly float _carcassRate, _stopTravel, _stopRate, _stopPressure;
    private readonly float _rebound;

    // Derived soil and wheel numbers TreadContact needs every call, kept here so it does no trigonometry.
    internal readonly float TanPhi, Cohesion, ShearLength, DigRate;
    internal readonly float PassiveFactor, CohesiveFactor;  // 0.5 rho N_phi and 2 c sqrt(N_phi), times g or depth later
    internal readonly float GrouserSpacing, GrouserHeight, ShearRadius;
    /// <summary>Overlap at which the tread reaches its inner stop: the pressure curve has a kink there.</summary>
    internal readonly float StopOverlap;

    public PressureTable(WheelSpec wheel, SoilDef soil)
    {
        double width = wheel.Width;
        double lRef = 0.5 * wheel.Radius;
        double soilModulus = soil.Kc / width + soil.Kphi;
        double n = soil.N;
        double carcassRate = wheel.RadialStiffness / (width * lRef);
        bool hasStop = wheel.StopTravel > 0;
        double stopTravel = hasStop ? wheel.StopTravel : double.PositiveInfinity;
        double stopRate = hasStop ? Math.Max(wheel.StopStiffness, wheel.RadialStiffness) / (width * lRef) : carcassRate;

        _carcassRate = (float)carcassRate;
        _stopTravel = (float)stopTravel;
        _stopRate = (float)stopRate;
        _stopPressure = hasStop ? (float)(carcassRate * stopTravel) : float.PositiveInfinity;
        _rebound = soil.Rebound;
        _maxOverlap = 0.6f * wheel.Radius;
        _invMaxOverlap = 1f / _maxOverlap;

        double Carcass(double t) => t <= stopTravel ? carcassRate * t : carcassRate * stopTravel + stopRate * (t - stopTravel);
        double CarcassSlope(double t) => t < stopTravel ? carcassRate : stopRate;

        var overlaps = new double[Count];
        var pressures = new double[Count];
        var slopes = new double[Count];
        for (int i = 0; i < Count; i++)
        {
            double u = (double)i / (Count - 1);
            double d = _maxOverlap * u * u;  // squared spacing: fine where the curve bends most
            // Soil pressure rises and carcass pressure falls with z, so the root in [0, d] is unique.
            double lo = 0, hi = d;
            for (int it = 0; it < 200 && hi - lo > 1e-15; it++)
            {
                double z = 0.5 * (lo + hi);
                if (soilModulus * Math.Pow(z, n) > Carcass(d - z)) hi = z; else lo = z;
            }
            double zs = 0.5 * (lo + hi);
            double p = soilModulus * Math.Pow(zs, n);
            // Soil and carcass are springs in series: dp/dd = 1 / (1/k_soil + 1/k_carcass).
            double kSoil = zs > 0 ? n * soilModulus * Math.Pow(zs, n - 1) : n < 1 ? double.PositiveInfinity : n == 1 ? soilModulus : 0;
            double kCarcass = CarcassSlope(d - zs);
            double slope = double.IsPositiveInfinity(kSoil) ? kCarcass : kSoil * kCarcass / (kSoil + kCarcass);
            overlaps[i] = d;
            pressures[i] = p;
            slopes[i] = slope;
        }
        for (int i = 0; i < Count - 1; i++)
        {
            double h = overlaps[i + 1] - overlaps[i];
            double p0 = pressures[i], p1 = pressures[i + 1], m0 = slopes[i] * h, m1 = slopes[i + 1] * h;
            _segments[i] = new Segment((float)overlaps[i], (float)(1 / h), (float)p0, (float)m0,
                (float)(-3 * p0 + 3 * p1 - 2 * m0 - m1), (float)(2 * p0 - 2 * p1 + m0 + m1));
        }
        _endPressure = (float)pressures[Count - 1];
        _endSlope = (float)slopes[Count - 1];

        StopOverlap = hasStop ? (float)(stopTravel + Math.Pow(carcassRate * stopTravel / soilModulus, 1 / n)) : float.PositiveInfinity;
        TanPhi = MathF.Tan(soil.Phi);
        Cohesion = soil.Cohesion;
        ShearLength = soil.ShearLength;
        DigRate = soil.DigRate;
        float nPhi = MathF.Tan(MathF.PI / 4 + soil.Phi / 2);
        nPhi *= nPhi;
        PassiveFactor = 0.5f * soil.Density * nPhi;
        CohesiveFactor = 2f * soil.Cohesion * MathF.Sqrt(nPhi);
        GrouserSpacing = wheel.Grousers > 0 ? 2f * MathF.PI * wheel.Radius / wheel.Grousers : float.PositiveInfinity;
        GrouserHeight = wheel.Grousers > 0 ? wheel.GrouserHeight : 0f;
        ShearRadius = wheel.Radius + 0.5f * GrouserHeight;
    }

    /// <summary>Pressure (Pa) on the loading curve at this overlap (m), and its derivative (Pa/m).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Pressure(float overlap, out float slope)
    {
        if (!(overlap > 0)) { slope = 0; return 0; }
        if (overlap >= _maxOverlap)
        {
            slope = _endSlope;
            return _endPressure + slope * (overlap - _maxOverlap);
        }
        int i = (int)(MathF.Sqrt(overlap * _invMaxOverlap) * (Count - 1));
        if (i > Count - 2) i = Count - 2;
        // The slope returned is the true derivative of the value returned.
        ref readonly Segment seg = ref _segments[i];
        float t = (overlap - seg.Start) * seg.InvLength;
        slope = (seg.C1 + t * (2 * seg.C2 + 3 * t * seg.C3)) * seg.InvLength;
        return seg.C0 + t * (seg.C1 + t * (seg.C2 + t * seg.C3));
    }

    /// <summary>How much of the overlap is soil sinkage rather than tread give.</summary>
    public float SoilShare(float overlap)
    {
        float p = Pressure(overlap, out _);
        return MathF.Max(0, overlap - CarcassDeflection(p));
    }

    /// <summary>
    /// Pressure of an element that was pressed to <paramref name="deepest"/> and has come back to <paramref name="overlap"/>:
    /// only the tread and a little of the soil spring back. The slope is at fixed <paramref name="deepest"/>.
    /// </summary>
    public float Unload(float overlap, float deepest, out float slope)
    {
        if (overlap >= deepest) return Pressure(overlap, out slope);
        return UnloadPressure(UnloadFrom(deepest), overlap, 0, out slope);
    }

    /// <summary>
    /// Where unloading from a deepest overlap starts: the tread's deflection there and the overlap over which the
    /// pressure falls to zero, with their derivatives against the deepest overlap, for elements whose deepest point
    /// moves with the contact (the trailing side of a rolling wheel), so the wheel's stiffness stays the true derivative.
    /// </summary>
    internal readonly struct UnloadCurve(float top, float treadTop, float reach, float treadSlope, float reachSlope)
    {
        public readonly float Top = top, TreadTop = treadTop, Reach = reach, TreadSlope = treadSlope, ReachSlope = reachSlope;
        // Divided once here rather than at every point the curve is read at.
        public readonly float InvReach = reach > 0 ? 1 / reach : 0;
        public float TreadPerReach => TreadTop * InvReach;
    }

    internal UnloadCurve UnloadFrom(float deepest)
    {
        float pressure = Pressure(deepest, out float pressureSlope);
        float tread = CarcassDeflection(pressure);
        float reach = tread + _rebound * MathF.Max(0, deepest - tread);
        // reach = t + Rebound (D - t); d reach / dD = t' (1 - Rebound) + Rebound, t' = p'(D) / carcass rate there.
        float treadSlope = pressureSlope / (pressure < _stopPressure ? _carcassRate : _stopRate);
        return new UnloadCurve(deepest, tread, reach, treadSlope, treadSlope * (1 - _rebound) + _rebound);
    }

    /// <summary>
    /// Pressure on the unloading curve at an overlap. Over the reach the tread gives back its deflection along its own
    /// spring, so below the inner stop the curve is the straight line of docs/rovers/physics.md and above it the stop's
    /// stiffer part unloads first: never above the loading curve, so the trailing side gives back no more than it took.
    /// The slope is for the top moving with the overlap by <paramref name="topMoves"/> (0 fixed, 1 moving along).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float UnloadPressure(in UnloadCurve curve, float overlap, float topMoves, out float slope)
    {
        float back = (curve.Top - overlap) * curve.InvReach;   // share of the reach come back from the top
        float share = curve.Reach > 0 ? 1 - back : 0;
        if (!(share > 0)) { slope = 0; return 0; }
        float tread = curve.TreadTop * share;
        float rate = tread < _stopTravel ? _carcassRate : _stopRate;
        // d/d(overlap) at a fixed top, plus d/d(top) for the share of the top that moves along.
        slope = rate * (curve.TreadPerReach + topMoves * (curve.TreadSlope * share
            - curve.TreadPerReach + curve.TreadPerReach * back * curve.ReachSlope));
        return tread <= _stopTravel ? _carcassRate * tread : _stopPressure + _stopRate * (tread - _stopTravel);
    }

    /// <summary>Overlap at which the unloading tread leaves its inner stop, where the curve has a kink; NaN if it never touched it.</summary>
    internal float UnloadStopAt(in UnloadCurve curve) =>
        curve.TreadTop > _stopTravel ? curve.Top - curve.Reach * (1 - _stopTravel / curve.TreadTop) : float.NaN;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float CarcassDeflection(float pressure) =>
        pressure <= _stopPressure ? pressure / _carcassRate : _stopTravel + (pressure - _stopPressure) / _stopRate;
}
