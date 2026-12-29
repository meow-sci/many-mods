using Brutal.Numerics;

namespace Stargato;

internal static class Aperture
{
    // Test the two horizontal edges against each inward-facing plane. Only
    // reject when all four corners are outside the SAME plane. A gate may
    // cover the entire screen without any of its corners being on screen.
    internal static bool Outside(ReadOnlySpan<floatPlane> planes, double3 center, double3 right, double3 up)
    {
        foreach (var plane in planes)
        {
            var n = double3.Unpack(plane.Normal);
            double x = Math.Abs(double3.Dot(n, right));
            double y = double3.Dot(n, up);
            double furthest = Math.Max(y + x, -y + 1.2 * x);
            if (double3.Dot(n, center) + plane.D + furthest < -.01) return true;
        }
        return false;
    }
}

// The thresholds allow idle EVA camera jitter. A moving camera must return
// to full rate immediately and settle again before skipping another frame.
internal struct FeedMotion
{
    private double3 _eye, _look, _up;
    private float _fov, _aspect;
    private int _steady;

    internal bool Update(double3 eye, double3 look, double3 up, float fov, float aspect)
    {
        bool still = _fov == fov && _aspect == aspect &&
            (eye - _eye).LengthSquared() < 1e-6 &&
            (look - _look).LengthSquared() < 2.25e-8 &&
            (up - _up).LengthSquared() < 2.25e-8;
        (_eye, _look, _up, _fov, _aspect) = (eye, look, up, fov, aspect);
        _steady = still ? Math.Min(_steady + 1, 9) : 0;
        return _steady == 9;
    }
}
