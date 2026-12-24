using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>
/// The drum's inside as ground for a camera that looks at something in it: a height for every place on the floor, as terrain has. A
/// camera under it is lifted straight up, here towards the axis, and looks the same way as before, which is all the game does.
/// </summary>
/// <remarks>Ground are the floor, the tubes on it and the lips. Whatever does not lie on the floor from side to side is ignored: hub,
/// spokes, columns, a spine. Beyond the drum's ends there is no ground.</remarks>
internal sealed class CameraGround
{
    /// <summary>The ground rises to a lip over this length in front of it, or the camera would hop as it slides on to it.</summary>
    public const double LipRampM = 6.0;

    private readonly DrumDims _dims;
    private readonly ProfileRect[] _lips;

    public CameraGround(DrumDims dims)
    {
        _dims = dims;
        double half = dims.LengthM / 2.0, floor = dims.FloorRadiusM;
        _lips = dims.Profile.Where(p => p.MinR > 0.0 && p.MinR < floor && p.MaxR >= floor && (p.MinX <= -half || p.MaxX >= half)).ToArray();
    }

    /// <summary>The rings that stand on the floor at the drum's ends, however many it has.</summary>
    public IReadOnlyList<ProfileRect> Lips => _lips;

    /// <summary>Whether a camera that looks at something here has the drum's floor under it.</summary>
    public bool IsInside(Vec3 focus)
        => Math.Abs(focus.X) < _dims.LengthM / 2.0 && DrumFrame.ToCylindrical(focus).Radius < _dims.FloorRadiusM;

    /// <summary>The ground's distance from the axis at a place on the floor.</summary>
    /// <remarks>Without the edges between the flat plates, a few centimetres lower: the camera would tremble as it slides over them.</remarks>
    public double RadiusAt(double x, double angle)
    {
        double rise = _dims.Counterweights.GroundRise(x, angle, _dims.FloorRadiusM);
        foreach (ProfileRect lip in _lips)
        {
            double before = Math.Max(Math.Max(lip.MinX - x, x - lip.MaxX), 0.0);
            rise = Math.Max(rise, (_dims.FloorRadiusM - lip.MinR) * Math.Max(1.0 - before / LipRampM, 0.0));
        }
        return _dims.FloorRadiusM - rise;
    }

    /// <summary>Where the camera goes instead, in the drum's frame.</summary>
    /// <param name="clearance">How far over the ground it stays.</param>
    /// <returns>Whether it had to move.</returns>
    public bool Hold(Vec3 camera, double clearance, out Vec3 held)
    {
        held = camera;
        Cylindrical at = DrumFrame.ToCylindrical(camera);
        if (Math.Abs(at.X) > _dims.LengthM / 2.0) return false;
        double lowest = RadiusAt(at.X, at.Angle) - clearance;
        if (at.Radius <= lowest) return false;
        held = DrumFrame.FromCylindrical(at with { Radius = lowest });
        return true;
    }
}
