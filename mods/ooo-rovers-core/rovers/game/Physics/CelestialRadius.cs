using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The game's own terrain function, <c>Celestial.GetTerrainHeightFromDirCcf</c> at full accuracy: the one its terrain
/// mesh, its 2 m contact grid and vehicle placement are built from. Pure, so safe on a worker.
/// </summary>
internal readonly struct CelestialRadius(Celestial body) : ITerrainRadius
{
    public double RadiusAt(Vec3d unitDirection) =>
        body.MeanRadius + body.GetTerrainHeightFromDirCcf(new double3(unitDirection.X, unitDirection.Y, unitDirection.Z));
}
