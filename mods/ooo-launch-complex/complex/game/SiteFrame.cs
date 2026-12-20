using System;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// The site frame (docs/complex/design.md): metres, x east, y north, z up, origin on the paths' level under the pad's
/// centre, fixed to the body. Gives site points and directions in the body-fixed (Ccf), body-centred ecliptic (Cce),
/// ecliptic (Ecl) and camera (Ego) frames and back. East and north are the landmark's own axes
/// (<see cref="LocationReference.GetAxesCcf"/>), so the site lines up with how the game draws a static object there.
/// Over the site's half kilometre the plane stands at most 2 cm off the curved ground. Main thread for the Cce,
/// Ecl and Ego conversions (they read the body's current rotation); Ccf ones anywhere.
/// </summary>
internal sealed class SiteFrame
{
    private readonly double3 _origin, _east, _north, _up;

    private SiteFrame(Celestial body, double latitude, double longitude, double originHeight, double3 up, double3 east, double3 north)
    {
        Body = body;
        Latitude = latitude;
        Longitude = longitude;
        OriginHeight = originHeight;
        _up = up;
        _east = east;
        _north = north;
        _origin = up * (body.MeanRadius + originHeight);
    }

    public Celestial Body { get; }

    /// <summary>Degrees.</summary>
    public double Latitude { get; }

    public double Longitude { get; }

    /// <summary>The site's axes in the body-fixed frame (Ccf).</summary>
    public double3 EastCcf => _east;

    public double3 NorthCcf => _north;

    public double3 UpCcf => _up;

    /// <summary>Height of the site's z = 0 over the body's mean radius, metres.</summary>
    public double OriginHeight { get; }

    /// <summary>The frame at a landmark: z = 0 is <paramref name="terrainZ"/> above the ground there (the paths over the flattened terrain).</summary>
    public static SiteFrame AtLandmark(Celestial body, LocationReference landmark, double terrainZ)
    {
        landmark.GetAxesCcf(out double3 up, out double3 east, out double3 north);
        double ground = body.GetTerrainHeightFromDirCcf(up, true);
        return new SiteFrame(body, landmark.Latitude.ToDegrees(), landmark.Longitude.ToDegrees(), ground - terrainZ, up, east, north);
    }

    /// <summary>The frame at a latitude and longitude in degrees, with z = 0 at <paramref name="originHeight"/> over the mean radius.</summary>
    public static SiteFrame At(Celestial body, double latitude, double longitude, double originHeight)
    {
        double3 up = body.GetDirCcfFromLatLon(latitude, longitude);
        Axes(up, out double3 east, out double3 north);
        return new SiteFrame(body, latitude, longitude, originHeight, up, east, north);
    }

    /// <summary>East and north at a body-fixed up direction, as <see cref="LocationReference.GetAxesCcf"/> makes them.</summary>
    public static void Axes(double3 up, out double3 east, out double3 north)
    {
        double3 south = double3.Cross(double3.Cross(double3.UnitZ, up), up).NormalizeOrZero();
        east = double3.Cross(up, south);
        north = -south;
    }

    public double3 ToCcf(double3 site) => _origin + _east * site.X + _north * site.Y + _up * site.Z;

    public double3 DirectionToCcf(double3 site) => _east * site.X + _north * site.Y + _up * site.Z;

    public double3 FromCcf(double3 ccf)
    {
        double3 d = ccf - _origin;
        return new double3(double3.Dot(d, _east), double3.Dot(d, _north), double3.Dot(d, _up));
    }

    public double3 DirectionFromCcf(double3 ccf) => new(double3.Dot(ccf, _east), double3.Dot(ccf, _north), double3.Dot(ccf, _up));

    public double3 ToCce(double3 site) => ToCcf(site).Transform(Body.GetCcf2Cce());

    public double3 FromCce(double3 cce) => FromCcf(cce.Transform(Body.GetCce2Ccf()));

    public double3 ToEcl(double3 site) => Body.GetPositionEcl() + ToCce(site);

    public double3 FromEcl(double3 ecl) => FromCce(ecl - Body.GetPositionEcl());

    public double3 ToEgo(double3 site, Camera camera) => camera.GetPositionEgo(Body) + ToCce(site);

    public double3 FromEgo(double3 ego, Camera camera) => FromCce(ego - camera.GetPositionEgo(Body));

    /// <summary>A site point's latitude and longitude in degrees and its height over the mean radius.</summary>
    public void ToLatLon(double3 site, out double latitude, out double longitude, out double height)
    {
        double3 ccf = ToCcf(site);
        double length = ccf.Length();
        latitude = Math.Asin(Math.Clamp(ccf.Z / length, -1, 1)) * 180 / Math.PI;
        longitude = Math.Atan2(ccf.Y, ccf.X) * 180 / Math.PI;
        height = length - Body.MeanRadius;
    }

    /// <summary>The ground's height over the mean radius under a site point, as the game's terrain gives it.</summary>
    public double TerrainHeight(double x, double y) => Body.GetTerrainHeightFromDirCcf(ToCcf(new double3(x, y, 0)).Normalized(), true);
}
