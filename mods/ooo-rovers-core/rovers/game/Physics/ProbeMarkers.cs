using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Small spheres the game draws at points a probe chose (sampled heights, the game's contact ground), so pictures show
/// whether the heights sit on the ground the player sees. Off until <c>rover.probe</c> asks; main thread only.
/// </summary>
internal static class ProbeMarkers
{
    private static Celestial? _body;
    private static double3[] _points = [];
    private static float4[] _colors = [];
    private static int _count;
    private static float _radius;

    public static int Count => _count;

    public static void Set(Celestial body, ReadOnlySpan<double3> pointsCcf, ReadOnlySpan<float4> colors, float radius)
    {
        if (_points.Length < pointsCcf.Length)
        {
            _points = new double3[pointsCcf.Length];
            _colors = new float4[pointsCcf.Length];
        }
        pointsCcf.CopyTo(_points);
        colors.CopyTo(_colors);
        _count = pointsCcf.Length;
        _radius = radius;
        _body = body;
    }

    public static void Clear()
    {
        _body = null;
        _count = 0;
    }

    /// <summary>Postfix on the frame's ImGui preparation: after the game reset its gizmos for the frame.</summary>
    public static void Draw()
    {
        if (_body is not { } body || _count == 0) return;
        try
        {
            Camera camera = Program.MainViewport.GetCamera();
            doubleQuat ccfToCce = body.GetCcf2Cce();
            double3 bodyEgo = camera.GetPositionEgo(body);
            for (int i = 0; i < _count; i++)
                Program.GizmosRenderer.DrawSphere(_points[i].Transform(ccfToCce) + bodyEgo, _radius, _colors[i]);
        }
        catch (Exception)
        {
            Clear(); // a test aid must never break the frame
        }
    }
}
