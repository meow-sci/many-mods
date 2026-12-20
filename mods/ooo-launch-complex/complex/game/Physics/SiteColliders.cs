using System;
using System.Threading;
using BepuPhysics.Collidables;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;

/// <summary>
/// The site's colliders where they stand now, in the body-fixed frame (Ccf), for the physics workers
/// (docs/complex/integration.md, "Collision"). Built on the main thread from scene.json's <c>colliders</c>: one
/// collider-only static object per building or module, whose <see cref="StaticObject.CollisionShape"/> the game built
/// into one compound of boxes and convex hulls at load. The pose is the drawing's: asset +X up, +Y east and +Z north
/// turned by the collider's yaw, rows (up, east, north) as the game poses a launch pad's collider. Pieces that ride
/// the platform stand where <see cref="MovingPose"/> puts them for the platform's rail distance.
/// <para>
/// Workers read <see cref="Current"/>. Everything in a set is fixed once published except the poses of the colliders
/// that ride the platform: <see cref="MovePlatform"/> rewrites those in place, from the main thread while the vehicles'
/// worker states are prepared (Platform/PlatformCarrier.cs), when no physics worker runs, and bumps
/// <see cref="PlatformStamp"/> so each simulation re-poses them at its next contact pass. Rolling allocates nothing.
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
    /// <summary>Per collider: whether it rides the platform.</summary>
    public readonly bool[] MovesWithPlatform;
    private readonly SceneCollider[] _scene;
    private readonly double[] _groundOffset;
    private readonly SiteFrame _site;

    /// <summary>The rail distance the platform's colliders stand at; main thread.</summary>
    public double PlatformDistance { get; private set; }

    /// <summary>Changes whenever the platform's colliders move; read by the workers.</summary>
    public int PlatformStamp => Volatile.Read(ref _platformStamp);
    private int _platformStamp;

    private static int _versions;
    private static volatile SiteColliders? _current;

    /// <summary>The set the workers use, or null: no site, no scene, or collision switched off.</summary>
    public static SiteColliders? Current => _current;

    /// <summary>Collider objects of scene.json that the game has not loaded, or that have no collider; 0 when all are there.</summary>
    public static int Missing { get; private set; }

    public static string? FirstMissing { get; private set; }

    private SiteColliders(SiteFrame site, int count, double platformDistance)
    {
        _site = site;
        Body = site.Body;
        MovesWithPlatform = new bool[count];
        _scene = new SceneCollider[count];
        _groundOffset = new double[count];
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
        // The platform's own moves come from PlatformCarrier, between physics steps; only a new site builds a new set.
        if (current != null && ReferenceEquals(current.Body, site.Body)) return;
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
        if (missing > 0) Console.WriteLine($"ooo-launch-complex: launch-complex: {missing} collider objects of scene.json are not loaded, first {first}");

        var set = new SiteColliders(site, count, distance);
        int k = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (found[i] is not { } so) continue;
            set._scene[k] = list[i];
            set._groundOffset[k] = so.GroundOffset;
            set.MovesWithPlatform[k] = list[i].Moves == "platform";
            set.Shape[k] = so.CollisionShape;
            set.Radius[k] = list[i].SphereRadius;
            set.Names[k] = list[i].Object;
            set.Pose(k, moving, distance);
            k++;
        }
        return set;
    }

    /// <summary>
    /// Puts the platform's colliders at rail distance <paramref name="distance"/>, in place. Main thread, only while no
    /// physics worker runs (the vehicles' prepare stage); allocates nothing.
    /// </summary>
    public void MovePlatform(MovingPose moving, double distance)
    {
        if (distance == PlatformDistance) return;
        PlatformDistance = distance;
        for (int k = 0; k < Count; k++)
            if (MovesWithPlatform[k]) Pose(k, moving, distance);
        Interlocked.Increment(ref _platformStamp);
    }

    private void Pose(int k, MovingPose moving, double distance)
    {
        var c = _scene[k];
        var site = _site;
        double x = c.Position.X, y = c.Position.Y, z = c.Position.Z, yaw = c.Yaw;
        var centre = c.SphereCentre;
        if (MovesWithPlatform[k])
        {
            moving.Platform(distance, c.Position, c.Yaw, c.Pivot, out x, out y, out z, out yaw);
            centre = moving.PlatformPoint(distance, c.SphereCentre);
        }
        double cos = Math.Cos(yaw), sin = Math.Sin(yaw);
        double3 up = site.UpCcf;
        double3 east = site.EastCcf * cos + site.NorthCcf * sin;
        double3 north = site.NorthCcf * cos - site.EastCcf * sin;
        var rows = new double4x4(up.X, up.Y, up.Z, 0, east.X, east.Y, east.Z, 0, north.X, north.Y, north.Z, 0, 0, 0, 0, 1);
        PositionCcf[k] = site.ToCcf(new double3(x, y, z)) + up * _groundOffset[k];
        Orientation[k] = doubleQuat.CreateFromRotationMatrix(rows).ToBepu();
        CentreCcf[k] = site.ToCcf(new double3(centre.X, centre.Y, centre.Z));
    }
}
