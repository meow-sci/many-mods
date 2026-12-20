using System.Runtime.CompilerServices;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// Pressure under one tread element against its overlap with the undisturbed ground, for one wheel on one soil.
/// The overlap d is shared by soil sinkage z and tread give t, with Bekker pressure in the soil equal to the
/// carcass pressure (docs/rovers/physics.md, "Pressure against depth"). Built once, immutable, thread safe.
/// </summary>
public sealed class PressureTable
{
    // Points over the first 0.6 wheel radii, squared spacing; past them a tail of even spacing reaches into the dense
    // layer, so the driving range reads exactly the table it always had.
    private const int Count = 64;

    // One cubic per interval, as Hermite through exact values and slopes, kept as polynomial coefficients in
    // t = (d - Start) * InvLength so a lookup is a square root, one load and two Horner sums.
    private readonly struct Segment(float start, float invLength, float c0, float c1, float c2, float c3)
    {
        public readonly float Start = start, InvLength = invLength, C0 = c0, C1 = c1, C2 = c2, C3 = c3;
    }

    private readonly Segment[] _segments;
    private readonly float _endPressure, _endSlope;
    private readonly float _headEnd, _invHeadEnd, _invTailStep, _maxOverlap;
    private readonly float _carcassRate, _stopTravel, _stopRate, _stopPressure;
    private readonly WheelGive.RimCurve _rim;   // the tread stiffening toward its rim, in pressure (WheelGive)
    private readonly float _rimOnset, _onsetPressure;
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
        _rim = WheelGive.Curve(wheel, width * lRef);
        _rimOnset = (float)_rim.Onset;
        _onsetPressure = (float)_rim.AtOnset;
        _rebound = soil.Rebound;
        _headEnd = 0.6f * wheel.Radius;
        _invHeadEnd = 1f / _headEnd;
        // The tail reaches past where the dense layer and the tread's rim have both gone rigid, so beyond it nothing
        // gives; its spacing is the head's last one, or a quarter of the rim's hardening width if finer.
        _maxOverlap = MathF.Max(_headEnd, soil.DenseDepth > 0 ? 3 * soil.DenseDepth : 0) + (float)(_rim.Rim + 0.5 * (_rim.Rim - _rim.Onset));
        double headLast = _headEnd * (1 - Math.Pow((Count - 2.0) / (Count - 1), 2));
        double tailStep = Math.Min(headLast, 0.25 * _rim.Width);
        int tail = _maxOverlap > _headEnd ? (int)Math.Ceiling((_maxOverlap - _headEnd) / tailStep) : 0;
        _invTailStep = tail > 0 ? (float)(tail / ((double)_maxOverlap - _headEnd)) : 0;
        int points = Count + tail;
        _segments = new Segment[points - 1];

        // Bekker's k z^n down to the dense depth D; below it the soil packs ever harder, times exp(((z - D) / (D / 2))^2),
        // smooth (equal slope) at D: 55 times Bekker at 2 D, thousands at 2.5 D, so a hard landing stops in the soil.
        double dense = soil.DenseDepth > 0 ? soil.DenseDepth : double.PositiveInfinity;
        double SoilPressure(double z) => soilModulus * Math.Pow(z, n) * Densify(z);
        double Densify(double z)
        {
            if (!(z > dense)) return 1;
            double x = (z - dense) / (0.5 * dense);
            return Math.Exp(Math.Min(x * x, 600));
        }
        double SoilSlope(double z)
        {
            double bekker = z > 0 ? n * soilModulus * Math.Pow(z, n - 1) : n < 1 ? double.PositiveInfinity : n == 1 ? soilModulus : 0;
            if (!(z > dense) || double.IsPositiveInfinity(bekker)) return bekker;
            double x = (z - dense) / (0.5 * dense);
            double f = Densify(z);
            return bekker * f + soilModulus * Math.Pow(z, n) * f * 2 * x / (0.5 * dense);
        }

        // The tread's give, stiffening toward its rim as WheelGive does (in pressure: force over width and L_ref).
        var rimCurve = _rim;
        double Carcass(double t) => t > rimCurve.Onset ? rimCurve.ValueD(t)
            : t <= stopTravel ? carcassRate * t : carcassRate * stopTravel + stopRate * (t - stopTravel);
        double CarcassSlope(double t)
        {
            if (!(t > rimCurve.Onset)) return t < stopTravel ? carcassRate : stopRate;
            if (t >= rimCurve.Rim) return rimCurve.Rate * WheelGive.RimStiffening;
            double u = (t - rimCurve.Onset) / rimCurve.Width;
            return rimCurve.Rate * Math.Exp(u * u);
        }

        var overlaps = new double[points];
        var pressures = new double[points];
        var slopes = new double[points];
        for (int i = 0; i < points; i++)
        {
            double u = (double)i / (Count - 1);
            // Squared spacing in the head: fine where the curve bends most.
            double d = i < Count ? _headEnd * u * u : _headEnd + (_maxOverlap - (double)_headEnd) * (i - Count + 1) / tail;
            // Soil pressure rises and carcass pressure falls with z, so the root in [0, d] is unique.
            double lo = 0, hi = d;
            for (int it = 0; it < 200 && hi - lo > 1e-15; it++)
            {
                double z = 0.5 * (lo + hi);
                if (SoilPressure(z) > Carcass(d - z)) hi = z; else lo = z;
            }
            double zs = 0.5 * (lo + hi);
            double p = SoilPressure(zs);
            // Soil and carcass are springs in series: dp/dd = 1 / (1/k_soil + 1/k_carcass).
            double kSoil = SoilSlope(zs);
            double kCarcass = CarcassSlope(d - zs);
            double slope = double.IsPositiveInfinity(kSoil) ? kCarcass : kSoil * kCarcass / (kSoil + kCarcass);
            overlaps[i] = d;
            pressures[i] = p;
            slopes[i] = slope;
        }
        for (int i = 0; i < points - 1; i++)
        {
            double h = overlaps[i + 1] - overlaps[i];
            double p0 = pressures[i], p1 = pressures[i + 1], m0 = slopes[i] * h, m1 = slopes[i + 1] * h;
            _segments[i] = new Segment((float)overlaps[i], (float)(1 / h), (float)p0, (float)m0,
                (float)(-3 * p0 + 3 * p1 - 2 * m0 - m1), (float)(2 * p0 - 2 * p1 + m0 + m1));
        }
        _endPressure = (float)pressures[points - 1];
        _endSlope = (float)slopes[points - 1];

        StopOverlap = float.PositiveInfinity;
        if (hasStop)
        {
            // Sinkage at which the soil carries the stop's pressure; in the dense layer it has no closed form.
            double stopPressure = carcassRate * stopTravel, lo = 0, hi = Math.Pow(stopPressure / soilModulus, 1 / n);
            if (hi > dense)
            {
                for (int it = 0; it < 200 && hi - lo > 1e-15; it++)
                {
                    double z = 0.5 * (lo + hi);
                    if (SoilPressure(z) > stopPressure) hi = z; else lo = z;
                }
                hi = 0.5 * (lo + hi);
            }
            StopOverlap = (float)(stopTravel + hi);
        }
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
        int i;
        if (overlap >= _headEnd)
        {
            if (overlap >= _maxOverlap)
            {
                slope = _endSlope;
                return _endPressure + slope * (overlap - _maxOverlap);
            }
            i = Math.Min(Count - 1 + (int)((overlap - _headEnd) * _invTailStep), _segments.Length - 1);
        }
        else
        {
            i = (int)(MathF.Sqrt(overlap * _invHeadEnd) * (Count - 1));
            if (i > Count - 2) i = Count - 2;
        }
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
        CarcassPressure(tread, out float carcassSlope);
        float treadSlope = pressureSlope / carcassSlope;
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
        float pressure = CarcassPressure(tread, out float rate);
        // d/d(overlap) at a fixed top, plus d/d(top) for the share of the top that moves along.
        slope = rate * (curve.TreadPerReach + topMoves * (curve.TreadSlope * share
            - curve.TreadPerReach + curve.TreadPerReach * back * curve.ReachSlope));
        return pressure;
    }

    /// <summary>Overlap at which the unloading tread leaves its inner stop, where the curve has a kink; NaN if it never touched it.</summary>
    internal float UnloadStopAt(in UnloadCurve curve) =>
        curve.TreadTop > _stopTravel ? curve.Top - curve.Reach * (1 - _stopTravel / curve.TreadTop) : float.NaN;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float PlainCarcass(float tread, out float rate)
    {
        rate = tread < _stopTravel ? _carcassRate : _stopRate;
        return tread <= _stopTravel ? _carcassRate * tread : _stopPressure + _stopRate * (tread - _stopTravel);
    }

    /// <summary>The tread's pressure at a give, hardened toward the rim, and its derivative.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float CarcassPressure(float tread, out float rate)
    {
        if (tread > _rimOnset) return RimPressure(tread, out rate);
        return PlainCarcass(tread, out rate);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private float RimPressure(float tread, out float rate) => _rim.Value(tread, out rate);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float CarcassDeflection(float pressure)
    {
        if (!(pressure > _onsetPressure))
            return pressure <= _stopPressure ? pressure / _carcassRate : _stopTravel + (pressure - _stopPressure) / _stopRate;
        return HardenedDeflection(pressure);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private float HardenedDeflection(float pressure) => _rim.Inverse(pressure);
}
