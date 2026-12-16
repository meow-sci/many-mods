using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace MeowSci.PreGame.Complex.Core.Tests;

internal static class CullerTests
{
    /// <summary>A random site: pieces in zones, a moving piece, and prop groups with many places.</summary>
    private static SceneFile RandomScene(int seed)
    {
        var random = new Random(seed);
        var json = new StringBuilder("{\"schema\":1,\"pieces\":[");
        string[] zones = ["vab", "admin", "admin.interior", "pad", "grounds"];
        for (int i = 0; i < 300; i++)
        {
            string zone = zones[random.Next(zones.Length)];
            var centre = new Vector3(-500 + random.NextSingle() * 600, -300 + random.NextSingle() * 300, random.NextSingle() * 60);
            float radius = 1 + random.NextSingle() * 40;
            float distance = zone.EndsWith(".interior", StringComparison.Ordinal) ? 900 : 200 + random.NextSingle() * 3000;
            if (i > 0) json.Append(',');
            json.Append(CultureInfo.InvariantCulture, $"{{\"object\":\"P{i}\",\"zone\":\"{zone}\",\"pos\":[{centre.X},{centre.Y},{centre.Z}],\"yaw\":0,\"sphere\":{radius},\"distance\":{distance},\"shadow\":false");
            if (i == 7) json.Append(",\"moves\":\"platform\",\"pivot\":[0,0,0]");
            json.Append('}');
        }
        json.Append("],\"props\":[");
        for (int g = 0; g < 5; g++)
        {
            if (g > 0) json.Append(',');
            float distance = g % 2 == 0 ? 45 : 120;
            json.Append(CultureInfo.InvariantCulture, $"{{\"object\":\"Prop{g}\",\"zone\":\"admin\",\"distance\":{distance},\"sphere\":{0.3 + g * 0.4},\"places\":[");
            for (int i = 0; i < 500; i++)
            {
                if (i > 0) json.Append(',');
                json.Append(CultureInfo.InvariantCulture,
                    $"{-450 + random.NextSingle() * 300},{-200 + random.NextSingle() * 200},{random.NextSingle() * 20},{random.Next(360)},{0.5 + random.NextSingle()}");
            }
            json.Append("]}");
        }
        json.Append("]}");
        return SceneFile.Load(json.ToString());
    }

    private static bool Inside(ReadOnlySpan<Plane> planes, Vector3 centre, float radius)
    {
        foreach (var plane in planes)
            if (Plane.DotCoordinate(plane, centre) < -radius) return false;
        return true;
    }

    public static void Culling_keeps_what_brute_force_keeps()
    {
        var scene = RandomScene(1);
        var culler = new ZoneCuller(scene);
        var random = new Random(2);
        Span<Plane> planes = stackalloc Plane[6];
        int keptPieces = 0, keptPlaces = 0;
        for (int view = 0; view < 400; view++)
        {
            var camera = new Vector3(-600 + random.NextSingle() * 800, -400 + random.NextSingle() * 500, 1 + random.NextSingle() * (view % 4 == 0 ? 2000 : 50));
            var forward = Vector3.Normalize(new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() - 0.7f));
            SiteFrustum.FromCamera(camera, forward, Vector3.UnitZ, 0.5f + random.NextSingle(), 16f / 9, 0.1f, 80_000, planes);
            culler.Cull(camera, forward, planes);

            var pieces = new HashSet<int>(culler.Pieces.ToArray());
            for (int i = 0; i < scene.Pieces.Count; i++)
            {
                var piece = scene.Pieces[i];
                bool expected = Inside(planes, piece.SphereCentre, piece.SphereRadius)
                    && Vector3.Distance(camera, piece.SphereCentre) - piece.SphereRadius <= piece.Distance;
                Check.Equal(expected, pieces.Contains(i), $"view {view}, piece {i}");
                if (expected) keptPieces++;
            }

            var places = new HashSet<(int, int)>();
            foreach (int c in culler.Cells)
            {
                var cell = culler.AllCells[c];
                for (int k = cell.Start; k < cell.Start + cell.Count; k++) places.Add((cell.Group, culler.Places[k].Source));
            }
            for (int g = 0; g < scene.Props.Count; g++)
            {
                var group = scene.Props[g];
                for (int i = 0; i < group.Places.Length; i++)
                {
                    var place = group.Places[i];
                    float radius = group.Sphere * place.Scale;
                    bool expected = Inside(planes, place.Position, radius)
                        && Vector3.Distance(camera, place.Position) - radius <= group.Distance;
                    if (!expected) continue;
                    keptPlaces++;
                    Check.That(places.Contains((g, i)), $"view {view}: prop {g}/{i} kept by brute force but culled");
                }
            }
            Check.That(places.Count <= keptPlaces + 5000, "sanity");
        }
        Check.That(keptPieces > 1000 && keptPlaces > 1000, $"the views saw something: {keptPieces} pieces, {keptPlaces} props");
    }

    public static void Nothing_from_far_away()
    {
        var culler = new ZoneCuller(RandomScene(3));
        Span<Plane> planes = stackalloc Plane[6];
        var camera = new Vector3(-200, -100, 61_000);
        SiteFrustum.FromCamera(camera, -Vector3.UnitZ, Vector3.UnitY, 1, 1, 0.1f, 1e6f, planes);
        culler.Cull(camera, -Vector3.UnitZ, planes);
        Check.Equal(0, culler.Pieces.Length + culler.Cells.Length, "nothing drawn from over 60 km");
    }

    public static void Prop_cells_kept_until_the_camera_moves_or_turns()
    {
        var culler = new ZoneCuller(RandomScene(4));
        Span<Plane> planes = stackalloc Plane[6];
        var camera = new Vector3(-300, -100, 5);
        var forward = Vector3.UnitX;
        SiteFrustum.FromCamera(camera, forward, Vector3.UnitZ, 1, 1.5f, 0.1f, 1e5f, planes);
        culler.Cull(camera, forward, planes);
        Check.That(!culler.PropCellsReused, "first view is computed");
        Check.That(culler.Cells.Length > 0, "the view sees props");
        camera += new Vector3(1, 1, 0);
        SiteFrustum.FromCamera(camera, forward, Vector3.UnitZ, 1, 1.5f, 0.1f, 1e5f, planes);
        culler.Cull(camera, forward, planes);
        Check.That(culler.PropCellsReused, "1.4 m moved: kept");
        camera += new Vector3(1, 0, 0);
        SiteFrustum.FromCamera(camera, forward, Vector3.UnitZ, 1, 1.5f, 0.1f, 1e5f, planes);
        culler.Cull(camera, forward, planes);
        Check.That(!culler.PropCellsReused, "2.2 m from the last computed view: computed again");
        forward = Vector3.Normalize(new Vector3(1, 0.01f, 0));
        SiteFrustum.FromCamera(camera, forward, Vector3.UnitZ, 1, 1.5f, 0.1f, 1e5f, planes);
        culler.Cull(camera, forward, planes);
        Check.That(!culler.PropCellsReused, "turned: computed again");
    }

    public static void Moving_piece_follows_its_centre()
    {
        var scene = RandomScene(5);
        var culler = new ZoneCuller(scene);
        Span<Plane> planes = stackalloc Plane[6];
        var camera = new Vector3(5000, 5000, 10);
        SiteFrustum.FromCamera(camera, Vector3.UnitX, Vector3.UnitZ, 0.5f, 1, 0.1f, 1e5f, planes);
        culler.Cull(camera, Vector3.UnitX, planes);
        Check.That(culler.Pieces.IndexOf(7) < 0, "the moving piece is not in front of the camera");
        culler.MovePiece(7, camera + new Vector3(100, 0, 0));
        culler.Cull(camera, Vector3.UnitX, planes);
        Check.That(culler.Pieces.IndexOf(7) >= 0, "moved in front of the camera, it is kept");
    }

    public static void Culling_allocates_nothing()
    {
        var culler = new ZoneCuller(RandomScene(6));
        Span<Plane> planes = stackalloc Plane[6];
        var forward = Vector3.Normalize(new Vector3(-1, -0.3f, -0.1f));
        culler.Cull(new Vector3(-100, -50, 20), forward, planes);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            var camera = new Vector3(-100 - i * 3, -50, 20);
            SiteFrustum.FromCamera(camera, forward, Vector3.UnitZ, 1, 1.7f, 0.1f, 1e5f, planes);
            culler.Cull(camera, forward, planes);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check.Equal(0L, allocated, "bytes allocated by 200 culls");
    }
}
