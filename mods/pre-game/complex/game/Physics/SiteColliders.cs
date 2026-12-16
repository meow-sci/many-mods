using System;
using BepuPhysics.Collidables;
using Brutal.Numerics;
using KSA;
using MeowSci.PreGame.Complex.Core;
using MeowSci.PreGame.Complex.Drawing;

namespace MeowSci.PreGame.Complex.Physics;

/// <summary>
/// The site's colliders where they stand now, in the body-fixed frame (Ccf), for the physics workers
/// (docs/complex/integration.md, "Collision"). Built on the main thread from scene.json's <c>colliders</c>: one
/// collider-only static object per building or module, whose <see cref="StaticObject.CollisionShape"/> the game built
/// into one compound of boxes and convex hulls at load. The pose is the drawing's: asset +X up, +Y east and +Z north
/// turned by the collider's yaw, rows (up, east, north) as the game poses a launch pad's collider. Pieces that ride
/// the platform stand where <see cref="MovingPose"/> puts them for the platform's rail distance.
/// <para>
/// Workers read <see cref="Current"/>, a set that is never changed once published: a new place of the platform
/// publishes a new set (allocated on the main thread, only then), so a worker sees one whole set or the other.
/// </para>
/// </summary>
internal sealed class SiteColliders
{
    public readonly Celestial Body;
    public readonly int Count;
    public readonly TypedIndex[] Shape;
    public readonly double3[] PositionCcf;
    public readonly System.Numerics.Quaternion[] Orientation;
    public readonly double3[] CentreCcf;
    public readonly double[] Radius;
    public readonly string[] Names;
    /// <summary>Changes with every published set; a simulation re-poses its statics when it differs from the one it used.</summary>
    public readonly int Version;
    public readonly double PlatformDistance;

    private static int _versions;
    private static volatile SiteColliders? _current;

    /// <summary>The set the workers use, or null: no site, no scene, or collision switched off.</summary>
    public static SiteColliders? Current => _current;

    /// <summary>Collider objects of scene.json that the game has not loaded, or that have no collider; 0 when all are there.</summary>
    public static int Missing { get; private set; }

    public static string? FirstMissing { get; private set; }

    private SiteColliders(Celestial body, int count, double platformDistance)
    {
        Body = body;
        Count = count;
        Shape = new TypedIndex[count];
        PositionCcf = new double3[count];
        Orientation = new System.Numerics.Quaternion[count];
        CentreCcf = new double3[count];
        Radius = new double[count];
        Names = new string[count];
        PlatformDistance = platformDistance;
        Version = ++_versions;
    }

    /// <summary>Clears the set: the simulations take their statics out at their next contact pass.</summary>
    public static void Withdraw() => _current = null;

    /// <summary>
    /// Main thread, every frame: publishes a set when there is none for this site or the platform has moved, withdraws
    /// it when collision is off or there is no site. Cheap when nothing changed.
    /// </summary>
    public static void Refresh(LaunchComplexSystem system)
    {
        if (!ComplexOptions.Collide || system.Scene is not { } scene || system.Moving is not { } moving
            || !system.TryGetSite(out SiteFrame site))
        {
            _current = null;
            return;
        }
        double distance = system.Run?.Distance ?? 0;
        var current = _current;
        if (current != null && ReferenceEquals(current.Body, site.Body) && current.PlatformDistance == distance) return;
        _current = Build(scene, site, moving, distance);
    }

    private static SiteColliders Build(SceneFile scene, SiteFrame site, MovingPose moving, double distance)
    {
        var list = scene.Colliders;
        int missing = 0;
        string? first = null;
        var found = new StaticObject?[list.Count];
        int count = 0;
        for (int i = 0; i < list.Count; i++)
        {
            var so = StaticObject.Find(list[i].Object);
            if (so == null || !so.CollisionShape.Exists)
            {
                missing++;
                first ??= list[i].Object;
                continue;
            }
            found[i] = so;
            count++;
        }
        Missing = missing;
        FirstMissing = first;
        if (missing > 0) Console.WriteLine($"pre-game: launch-complex: {missing} collider objects of scene.json are not loaded, first {first}");

        var set = new SiteColliders(site.Body, count, distance);
        int k = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (found[i] is not { } so) continue;
            var c = list[i];
            double x = c.Position.X, y = c.Position.Y, z = c.Position.Z, yaw = c.Yaw;
            var centre = c.SphereCentre;
            if (c.Moves == "platform")
            {
                moving.Platform(distance, c.Position, c.Yaw, c.Pivot, out x, out y, out z, out yaw);
                centre = moving.PlatformPoint(distance, c.SphereCentre);
            }
            double cos = Math.Cos(yaw), sin = Math.Sin(yaw);
            double3 up = site.UpCcf;
            double3 east = site.EastCcf * cos + site.NorthCcf * sin;
            double3 north = site.NorthCcf * cos - site.EastCcf * sin;
            var rows = new double4x4(up.X, up.Y, up.Z, 0, east.X, east.Y, east.Z, 0, north.X, north.Y, north.Z, 0, 0, 0, 0, 1);
            set.Shape[k] = so.CollisionShape;
            set.PositionCcf[k] = site.ToCcf(new double3(x, y, z)) + up * so.GroundOffset;
            set.Orientation[k] = doubleQuat.CreateFromRotationMatrix(rows).ToBepu();
            set.CentreCcf[k] = site.ToCcf(new double3(centre.X, centre.Y, centre.Z));
            set.Radius[k] = c.SphereRadius;
            set.Names[k] = c.Object;
            k++;
        }
        return set;
    }
}
